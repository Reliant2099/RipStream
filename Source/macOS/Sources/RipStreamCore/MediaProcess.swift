import Darwin
import Foundation

/// Run a fixed executable directly. Both pipes must drain while the process is
/// running, even if the provider is verbose or a preview spans many pages.
struct MediaProcess {
    let status: Int32
    let output: Data
    private let diagnostics: String

    static func run(_ executable: URL, _ arguments: [String], in directory: URL,
                    outputLimit: Int = 2 * 1024 * 1024,
                    onLine: (@Sendable (String) -> Void)? = nil) async throws -> MediaProcess {
        try Task.checkCancellation()
        // A downloader may briefly copy a browser database or cache runtime
        // files. Keep its scratch space off the user's destination volume and
        // remove it even if cancellation prevents the tool's own cleanup.
        let scratch = try MediaTools.staging(in: FileManager.default.temporaryDirectory)
        defer { try? FileManager.default.removeItem(at: scratch) }
        let process = Process()
        process.executableURL = executable
        process.arguments = arguments
        process.currentDirectoryURL = directory
        process.environment = [
            "PATH": "/usr/bin:/bin:/usr/sbin:/sbin:/opt/homebrew/bin:/usr/local/bin",
            "LANG": "en_US.UTF-8", "HOME": scratch.path, "TMPDIR": scratch.path + "/",
            "DENO_DIR": scratch.appendingPathComponent("deno").path
        ]
        let stdout = Pipe(), stderr = Pipe()
        process.standardOutput = stdout
        process.standardError = stderr
        process.standardInput = FileHandle.nullDevice
        do { try process.run() } catch { throw MediaToolFailure.missingTools }

        async let data = drain(stdout.fileHandleForReading, limit: outputLimit, onLine: onLine)
        // Long transfers can produce many progress lines before an error.
        async let errors = drain(stderr.fileHandleForReading, limit: 64 * 1024, keepTail: true, onLine: onLine)
        let clock = ContinuousClock()
        let deadline = clock.now.advanced(by: .seconds(6 * 3600))
        var timedOut = false
        while process.isRunning {
            timedOut = clock.now >= deadline
            if Task.isCancelled || timedOut {
                // yt-dlp may be waiting on a merger. Only signal a process
                // group when the launched process is its leader.
                let pid = process.processIdentifier
                if pid > 1 && process.isRunning {
                    _ = kill(getpgid(pid) == pid ? -pid : pid, SIGKILL)
                }
                break
            }
            try? await Task.sleep(for: .milliseconds(100))
        }
        let (output, error) = await (data, errors)
        try Task.checkCancellation()
        if timedOut { throw MediaToolFailure.network }
        guard outputLimit == 0 || output.count <= outputLimit else { throw MediaToolFailure.tooLarge }
        let diagnostic = String(decoding: error, as: UTF8.self).lowercased()
        if ["no space left", "disk quota exceeded", "disk full", "not enough space"].contains(where: { diagnostic.contains($0) }) {
            throw MediaToolFailure.noSpace
        }
        return MediaProcess(status: process.terminationStatus, output: output, diagnostics: diagnostic)
    }

    private static func drain(_ file: FileHandle, limit: Int, keepTail: Bool = false,
                              onLine: (@Sendable (String) -> Void)?) async -> Data {
        await withCheckedContinuation { continuation in
            DispatchQueue.global(qos: .utility).async {
                defer { try? file.close() }
                var data = Data(), pending = Data()
                while let chunk = try? file.read(upToCount: 32 * 1024), !chunk.isEmpty {
                    if keepTail {
                        data.append(chunk)
                        if data.count > limit { data.removeFirst(data.count - limit) }
                    } else if limit > 0 {
                        data.append(chunk.prefix(limit + 1 - data.count))
                    }
                    if let onLine {
                        pending.append(chunk)
                        while let newline = pending.firstIndex(of: 10) {
                            onLine(String(decoding: pending[..<newline], as: UTF8.self))
                            pending.removeSubrange(...newline)
                        }
                        if pending.count > 64 * 1024 { pending.removeAll() }
                    }
                }
                continuation.resume(returning: data)
            }
        }
    }

    // Never display raw provider diagnostics, signed URLs or profile paths.
    func checkDownload(signedIn: Bool, audioOnly: Bool = false) throws {
        guard status != 0 else { return }
        func mentions(_ words: String...) -> Bool { words.contains { diagnostics.contains($0) } }
        if mentions("http 429", "http error 429", "too many requests", "rate limit", "rate-limit",
                    "content isn’t available, try again later", "content isn't available, try again later") {
            throw MediaToolFailure.rateLimited
        }
        if mentions("timed out", "resolve host", "failed to resolve", "getaddrinfo", "network is unreachable") {
            throw MediaToolFailure.network
        }
        if mentions("no such option", "unrecognized option") { throw MediaToolFailure.missingTools }
        if mentions("drm protected", "drm-protected") { throw MediaToolFailure.protected }
        if mentions("will begin", "upcoming", "premieres") { throw MediaToolFailure.upcoming }
        if mentions("private video", "video is private", "private playlist", "members-only", "sign in", "login",
                    "log in", "logged-in", "cookies", "confirm your age", "empty media response",
                    "not granting access", "password", "blocked from accessing") {
            throw signedIn ? MediaToolFailure.denied : MediaToolFailure.signIn
        }
        if mentions("requested format is not available", "no audio") {
            throw audioOnly ? MediaToolFailure.noAudio : MediaToolFailure.noVideo
        }
        throw MediaToolFailure.unavailable
    }
}
