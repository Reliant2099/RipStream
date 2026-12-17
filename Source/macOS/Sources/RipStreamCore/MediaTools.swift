import Foundation

public enum MediaSource: Sendable {
    case file(URL)
    case link(SocialLink)
}

public enum OutputKind: String, Sendable, CaseIterable {
    case mp4, mp3, bestVideo, bestAudio

    var audioOnly: Bool { self == .mp3 || self == .bestAudio }
}

public struct ExportOptions: Sendable {
    public let kind: OutputKind
    public let quality: Int
    public let start: Double
    public let end: Double?

    /// Quality is the maximum short edge in pixels or the MP3 bitrate in kbps.
    /// Zero keeps the source resolution or selects 320 kbps for MP3.
    public init(kind: OutputKind, quality: Int = 0, start: Double = 0, end: Double? = nil) {
        self.kind = kind
        self.quality = quality
        self.start = start
        self.end = end
    }

    func validate() throws {
        guard start.isFinite, start >= 0, start <= Double(Int32.max) else { throw MediaToolFailure.trim }
        if let end, !end.isFinite || end <= start || end > Double(Int32.max) { throw MediaToolFailure.trim }
        switch kind {
        case .mp3:
            guard [0, 128, 192, 256, 320].contains(quality) else { throw MediaToolFailure.quality }
        case .mp4:
            guard [0, 720, 1080, 2160].contains(quality) else { throw MediaToolFailure.quality }
        case .bestVideo, .bestAudio:
            guard start == 0, end == nil else { throw MediaToolFailure.trim }
        }
    }
}

enum MediaToolFailure: LocalizedError, Equatable {
    case missingTools, source, folder, quality, trim, noAudio, noVideo, conversion, verification
    case noSpace, rateLimited, network, signIn, denied, unavailable, tooLarge, protected, upcoming

    var errorDescription: String? {
        switch self {
        case .missingTools: return "Install or update the required media tools, then try again."
        case .source: return "Choose a readable, self-contained video or audio file."
        case .folder: return "Choose a writable local destination folder."
        case .quality: return "Choose a supported quality."
        case .trim: return "Start must be inside the recording. Leave End blank or enter a later time."
        case .noAudio: return "This recording has no audio track. Try MP4 for silent video."
        case .noVideo: return "This recording has no video track. Try MP3 for audio."
        case .conversion: return "Couldn’t convert the recording. Check clip times and FFmpeg codec support."
        case .verification: return "The result failed verification. Check the recording or try a different format."
        case .noSpace: return "Free some disk space or choose another folder."
        case .rateLimited: return "This site is limiting requests. Try again later."
        case .network: return "Couldn’t reach the site. Check your connection and try again."
        case .signIn: return "This site requires sign-in. Use an account with access or choose a public video."
        case .denied: return "The site couldn’t grant access. Check the account and sign in again."
        case .unavailable: return "No recording available. Check the link, access and yt-dlp version."
        case .protected: return "This recording is protected. Choose a different video or convert your local original."
        case .upcoming: return "This recording isn’t ready. Try again after it’s published."
        case .tooLarge: return "Too much data to preview. Try a smaller collection."
        }
    }
}

public struct MediaTools: Sendable {
    let downloader: URL?
    let ffmpeg: URL?
    let ffprobe: URL?
    let deno: URL?

    public var canDownload: Bool { canConvert && downloader != nil }
    public var canConvert: Bool { ffmpeg != nil && ffprobe != nil }
    public var hasDeno: Bool { deno != nil }
    public var missing: [String] {
        var names: [String] = []
        if downloader == nil { names.append("yt-dlp") }
        if ffmpeg == nil { names.append("ffmpeg") }
        if ffprobe == nil { names.append("ffprobe") }
        return names
    }

    /// Finder launches have a minimal PATH. Never search the current directory,
    /// the output folder or locations supplied by a downloaded configuration.
    public static func discover() -> MediaTools {
        discover(in: ToolInstaller.root)
    }

    static func discover(in root: URL, system: Bool = true) -> MediaTools {
        let directories = [
            ToolInstaller.directory(in: root)
        ] + (system ? [
            Bundle.main.bundleURL.appendingPathComponent("Contents/Helpers"),
            URL(fileURLWithPath: "/opt/homebrew/bin"),
            URL(fileURLWithPath: "/usr/local/bin")
        ] : [])
        func find(_ name: String) -> URL? {
            directories.map { $0.appendingPathComponent(name) }.first {
                FileManager.default.isExecutableFile(atPath: $0.path) &&
                    (try? $0.resolvingSymlinksInPath().resourceValues(forKeys: [.isRegularFileKey]))?.isRegularFile == true
            }
        }
        return MediaTools(downloader: find("yt-dlp"), ffmpeg: find("ffmpeg"),
                          ffprobe: find("ffprobe"), deno: find("deno"))
    }

    public func save(_ source: MediaSource, in folder: URL, name: String? = nil,
                     options: ExportOptions, profile: URL? = nil,
                     progress: @escaping @Sendable (String) -> Void) async throws -> URL {
        try Task.checkCancellation()
        try options.validate()
        guard canConvert else { throw MediaToolFailure.missingTools }
        guard Self.isLocal(folder) else { throw MediaToolFailure.folder }
        let files = FileManager.default
        try files.createDirectory(at: folder, withIntermediateDirectories: true)
        let stage = try Self.staging(in: folder)
        defer { try? files.removeItem(at: stage) }
        let recording: (url: URL, title: String)
        switch source {
        case let .file(file):
            guard profile == nil, Self.isLocal(file), files.isReadableFile(atPath: file.path),
                  try file.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile == true
            else { throw MediaToolFailure.source }
            recording = (file, file.deletingPathExtension().lastPathComponent)
        case let .link(link):
            recording = try await download(link, options: options, batch: name != nil, profile: profile,
                                           directory: stage, progress: progress)
        }
        let output = try await convert(recording.url, options: options, in: stage, progress: progress)
        // A flat, signed-in preview can have only the ID for private videos.
        // Prefer the retrieved title over that placeholder once available.
        let stem: String
        if case let .link(link) = source, let name, !name.isEmpty {
            let id = link.site == .youtube
                ? URLComponents(url: link.url, resolvingAgainstBaseURL: false)?.queryItems?.first { $0.name == "v" }?.value
                : link.url.lastPathComponent
            let placeholder = link.site.rawValue + " " + (id ?? "")
            let hasName = recording.title != link.site.rawValue + " video"
            let usePreview = !hasName || (link.site == .youtube && name != placeholder)
            stem = Self.safeTitle(usePreview ? name : recording.title)
        } else {
            stem = Self.safeTitle(name ?? recording.title)
        }
        for number in 1...10_000 {
            try Task.checkCancellation()
            let suffix = number == 1 ? "" : " (\(number))"
            let target = folder.appendingPathComponent(stem + suffix + "." + output.pathExtension)
            do {
                try MediaExporter.publish(output, to: target)
                return target
            } catch MediaExporter.Failure.occupied {
                continue // Atomic rename lost a race or the original already has this name.
            }
        }
        throw MediaExporter.Failure.occupied
    }

    static func isLocal(_ url: URL) -> Bool {
        url.isFileURL && ((url.host ?? "").isEmpty || url.host == "localhost")
    }

    static func isRegularOutput(_ url: URL) -> Bool {
        let keys: Set<URLResourceKey> = [.isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey]
        guard let values = try? url.resourceValues(forKeys: keys) else { return false }
        return values.isRegularFile == true && values.isSymbolicLink == false && (values.fileSize ?? 0) > 0
    }

    static func staging(in folder: URL) throws -> URL {
        let stage = folder.appendingPathComponent(".ripstream-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: stage, withIntermediateDirectories: false,
                                                attributes: [.posixPermissions: 0o700])
        return stage
    }

    /// The same folders and completion journal may later be used on Windows.
    static func safeTitle(_ title: String) -> String {
        let invalid = CharacterSet(charactersIn: "/\\:*?\"<>|").union(.controlCharacters)
            .union(.whitespacesAndNewlines)
        let trim = CharacterSet(charactersIn: " .")
        let cleaned = title.components(separatedBy: invalid).filter { !$0.isEmpty }
            .joined(separator: " ").trimmingCharacters(in: trim)
        var result = ""
        for character in cleaned {
            guard result.utf8.count + String(character).utf8.count <= 199 else { break }
            result.append(character)
        }
        result = result.trimmingCharacters(in: trim)
        if result.range(of: #"(?i)^(CON|PRN|AUX|NUL|CLOCK\$|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³]) *(\.|$)"#,
                        options: .regularExpression) != nil { result = "_" + result }
        return result.isEmpty ? "Untitled" : result
    }
}
