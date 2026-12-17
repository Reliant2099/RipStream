import AppKit
import RipStreamCore
import SwiftUI
import UniformTypeIdentifiers

enum Page { case link, file, collection }
enum Format: String, CaseIterable { case mp4 = "MP4", mp3 = "MP3", m4a = "M4A" }
enum Dialog: String, Identifiable {
    case tools, signIn, help
    var id: String { rawValue }
}

@MainActor
final class Workspace: ObservableObject {
    @Published private(set) var tools: MediaTools
    @Published private(set) var page = Page.link
    @Published private(set) var videoText = ""
    @Published private(set) var collectionText = ""
    @Published private(set) var file: URL?
    @Published private(set) var pending: SocialLink?
    @Published private(set) var focusRequest = 0
    @Published var dialog: Dialog?
    @Published var format = Format.mp4
    @Published var resolution = 1080
    @Published var bitrate = 192
    @Published var trim = false
    @Published var start = "0:00"
    @Published var end = ""
    @Published private(set) var folder: URL
    @Published private(set) var result: URL?
    @Published private(set) var message = ""
    @Published private(set) var isError = false
    @Published private(set) var busy = false
    @Published private(set) var stopping = false

    @Published var audio = false
    @Published var original = true
    @Published private(set) var collection: VideoCollection?
    @Published var selected: Set<String> = []
    @Published private(set) var statuses: [String: BatchStatus] = [:]
    @Published private(set) var session: AccountSession?
    @Published private(set) var needsNewPreview = false

    private var job: Task<Void, Never>?
    private var expiry: Task<Void, Never>?
    private var generation = 0
    private let defaults: UserDefaults
    private let discover: () -> MediaTools

    init(defaults: UserDefaults = .standard, discover: @escaping () -> MediaTools = MediaTools.discover) {
        self.defaults = defaults
        self.discover = discover
        self.tools = discover()
        let downloads = FileManager.default.urls(for: .downloadsDirectory, in: .userDomainMask).first
            ?? FileManager.default.homeDirectoryForCurrentUser
        folder = defaults.url(forKey: "saveFolder") ?? downloads.appendingPathComponent("RipStream", isDirectory: true)
        if defaults.string(forKey: "format") == "MP3" { format = .mp3 }
        let height = defaults.integer(forKey: "resolution")
        if defaults.object(forKey: "resolution") != nil, [0, 720, 1080, 2160].contains(height) { resolution = height }
        let rate = defaults.integer(forKey: "bitrate")
        if [128, 192, 256, 320].contains(rate) { bitrate = rate }
    }

    var linkText: String { page == .collection ? collectionText : videoText }
    var link: SocialLink? {
        guard page != .file else { return nil }
        return SocialLink.parse(linkText, collection: page == .collection)
    }
    var listLink: SocialLink? { SocialLink.parse(videoText, collection: true) }
    var listOnly: Bool { page == .link && link == nil && listLink != nil }
    var browserLinksEnabled: Bool {
        get { !defaults.bool(forKey: "browserLinksDisabled") }
        set {
            defaults.set(!newValue, forKey: "browserLinksDisabled")
            if !newValue { pending = nil }
            objectWillChange.send()
        }
    }
    var native: Bool { page == .file && (format == .m4a || (format == .mp4 && !tools.canConvert)) }
    var needsSetup: Bool { page == .file ? !native && !tools.canConvert : !tools.canDownload }
    var destination: URL { page == .collection ? collection?.destination(in: folder) ?? folder : folder }
    var actionTitle: String {
        if page == .file { return "Convert to \(format.rawValue)" }
        if listOnly { return "Open " + (listLink?.collectionKind?.lowercased() ?? "playlist") }
        if page == .link { return "Download \(format.rawValue)" }
        let unit = audio ? "track" : "video"
        return "Download \(selected.count) \(unit)\(selected.count == 1 ? "" : "s")"
    }
    var ready: Bool {
        switch page {
        case .link: return link != nil || listOnly
        case .file: return file != nil
        case .collection: return collection != nil && !needsNewPreview && !selected.isEmpty
        }
    }

    func refreshTools() { tools = discover() }

    static func percent(from message: String) -> Double? {
        guard let token = message.split(separator: " ").last, token.last == "%",
              let value = Double(token.dropLast()), (0...100).contains(value) else { return nil }
        return value
    }

    func focusLink() {
        guard !busy, dialog == nil else { return }
        if page == .file { switchPage(.link) }
        focusRequest += 1
    }

    func switchPage(_ next: Page) {
        guard !busy, dialog == nil, page != next else { return }
        if page == .collection { clearPreview() }
        if next == .collection, page == .link, let listLink {
            collectionText = listLink.url.absoluteString
        }
        page = next
        if next != .file && format == .m4a { format = .mp4 }
        reset()
    }

    func setText(_ value: String) {
        guard !busy, dialog == nil else { return }
        if page == .collection {
            guard value != collectionText else { return }
            clearPreview()
            collectionText = value
        } else {
            videoText = value
        }
        reset()
    }

    func paste() {
        guard !busy, dialog == nil else { return }
        let value = NSPasteboard.general.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        guard !value.isEmpty else { report("Copy a link first.", error: true); return }
        setText(value)
    }

    func showList() {
        guard !busy, dialog == nil, let listLink else { return }
        switchPage(.collection)
        setText(listLink.url.absoluteString)
    }

    // A browser request only fills a draft. Never replace another draft mid-job.
    func receive(_ url: URL) {
        guard browserLinksEnabled, let incoming = SocialLink.handoff(url) else { return }
        pending = incoming
        if !busy, dialog == nil, file == nil, videoText.isEmpty, collectionText.isEmpty, collection == nil {
            openPending()
        }
    }

    func openPending() {
        guard !busy, dialog == nil, let pending else { return }
        switchPage(pending.isCollection ? .collection : .link)
        setText(pending.url.absoluteString)
        report("Link from browser. Check the address and folder before starting.")
        self.pending = nil
    }

    func chooseFile() {
        guard !busy, dialog == nil else { return }
        let panel = NSOpenPanel()
        // FFmpeg also accepts formats like MKV and WebM that may have no registered UTI.
        panel.title = "Choose a video or audio file"
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = false
        if panel.runModal() == .OK, let url = panel.url { loadFile(url) }
    }

    func loadFile(_ url: URL) {
        guard !busy, dialog == nil, url.isFileURL else { return }
        switchPage(.file)
        file = url
        if ["wav", "flac", "aac", "m4a", "mp3", "ogg", "opus", "aif", "aiff", "wma"].contains(url.pathExtension.lowercased()) {
            format = .mp3
        }
        reset()
    }

    func chooseFolder() {
        guard !busy else { return }
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.directoryURL = folder
        panel.prompt = "Choose folder"
        if panel.runModal() == .OK, let url = panel.url {
            setFolder(url)
            statuses = [:]
            reset()
        }
    }

    func openFolder() {
        do {
            try FileManager.default.createDirectory(at: destination, withIntermediateDirectories: true)
            let values = try destination.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey])
            guard values.isDirectory == true, values.isSymbolicLink != true else {
                report("Choose a local folder without a symbolic link.", error: true)
                return
            }
            NSWorkspace.shared.selectFile(nil, inFileViewerRootedAtPath: destination.path)
        } catch { report(error.localizedDescription, error: true) }
    }

    private func setFolder(_ url: URL) {
        folder = url
        defaults.set(url, forKey: "saveFolder")
    }

    func reset() {
        guard !busy else { return }
        report("")
        result = nil
    }

    private func report(_ text: String, error: Bool = false) {
        message = text
        isError = error
    }

    func persistPreferences() {
        if format != .m4a { defaults.set(format.rawValue, forKey: "format") }
        defaults.set(resolution, forKey: "resolution")
        defaults.set(bitrate, forKey: "bitrate")
    }

    func resetBatchFormat() {
        guard !busy else { return }
        statuses.removeAll()
        if let collection, !needsNewPreview { report(collection.previewMessage, error: collection.partial) }
    }

    private func requestLink() {
        focusLink()
        let item = page == .collection ? "a channel or playlist" : "a video"
        report("Paste the full link to \(item) first.", error: true)
    }

    func signIn() {
        guard !busy, dialog == nil else { return }
        if listOnly { showList() }
        guard link != nil else { requestLink(); return }
        do {
            if page == .link && trim { _ = try ClipRange(start: start, end: end) }
        } catch {
            report(error.localizedDescription, error: true)
            return
        }
        refreshTools()
        guard !needsSetup else { dialog = .tools; return }
        if page == .collection { clearPreview() }
        dialog = .signIn
    }

    func approve(_ session: AccountSession) {
        guard dialog == .signIn, let link, session.link == link, session.ready else { return }
        dialog = nil
        if page == .collection { preview(using: session) }
        else { save(using: session) }
    }

    func endSession() {
        expiry?.cancel()
        expiry = nil
        if session != nil {
            needsNewPreview = true
            session = nil
            report("Session ended. Preview again to download.")
        }
    }

    private func clearPreview() {
        endSession()
        collection = nil
        needsNewPreview = false
        selected.removeAll()
        statuses.removeAll()
    }

    func preview(using account: AccountSession? = nil) {
        guard !busy, dialog == nil, page == .collection else { return }
        guard let link, account == nil || account?.link == link else { requestLink(); return }
        refreshTools()
        guard !needsSetup else { dialog = .tools; return }
        clearPreview()
        run("Loading titles from \(link.site.rawValue)…") { [self] _ in
            let list = try await VideoCollection.preview(link, tools: tools, profile: account?.folder)
            try Task.checkCancellation()
            collection = list
            selected = Set(list.videos.map(\.id))
            session = account
            if account != nil {
                expiry = Task { [weak self] in
                    do { try await Task.sleep(nanoseconds: 900_000_000_000) } catch { return }
                    self?.endSession()
                }
            }
            report(list.previewMessage, error: list.partial)
        }
    }

    func save(using account: AccountSession? = nil) {
        guard !busy, dialog == nil, account == nil || account?.link == link else { return }
        guard ready else {
            if page == .link { requestLink() }
            if page == .file { report("Choose or drop a video or audio file first.", error: true) }
            return
        }
        if listOnly { showList(); return }
        refreshTools()
        guard !needsSetup else { dialog = .tools; return }
        if page == .collection { downloadList(); return }

        do {
            let range = trim ? try ClipRange(start: start, end: end) : nil
            persistPreferences()
            if native, let file {
                saveNative(file, trim: range)
                return
            }
            let source: MediaSource
            if page == .link, let link { source = .link(link) }
            else if page == .file, let file { source = .file(file) }
            else { return }
            let options = ExportOptions(kind: format == .mp4 ? .mp4 : .mp3,
                                        quality: format == .mp4 ? resolution : bitrate,
                                        start: range?.start ?? 0, end: range?.end)
            run(page == .link ? "Starting download…" : "Converting…") { [self] token in
                defer { withExtendedLifetime(account) {} }
                let output = try await tools.save(source, in: folder, options: options, profile: account?.folder,
                                                  progress: progressHandler(token))
                result = output
                if page == .link { videoText = "" }
                report("Saved \(output.lastPathComponent)")
            }
        } catch { report(error.localizedDescription, error: true) }
    }

    private func progressHandler(_ token: Int) -> @Sendable (String) -> Void {
        { [weak self] progress in
            Task { @MainActor in
                guard let self, self.generation == token, self.busy, !self.stopping else { return }
                self.report(progress)
            }
        }
    }

    private func saveNative(_ source: URL, trim: ClipRange?) {
        let kind: ExportFormat = format == .m4a ? .m4a : .mp4
        let panel = NSSavePanel()
        panel.allowedContentTypes = [kind == .m4a ? .mpeg4Audio : .mpeg4Movie]
        panel.directoryURL = folder
        panel.nameFieldStringValue = source.deletingPathExtension().lastPathComponent + " - RipStream." + kind.rawValue
        panel.message = "Choose a new filename. RipStream keeps existing files."
        guard panel.runModal() == .OK, let target = panel.url else { return }
        setFolder(target.deletingLastPathComponent())
        run("Converting to \(format.rawValue)…") { [self] token in
            try await MediaExporter.export(source: source, destination: target, format: kind, trim: trim,
                                           progress: progressHandler(token))
            result = target
            report("Saved \(target.lastPathComponent)")
        }
    }

    private func downloadList() {
        guard let collection, !needsNewPreview else { return }
        let kind: OutputKind = audio ? (original ? .bestAudio : .mp3) : (original ? .bestVideo : .mp4)
        statuses = [:]
        run("Starting download…") { [self] token in
            expiry?.cancel()
            defer { endSessionAfterRun() }
            _ = try await collection.download(selected: selected, in: folder, kind: kind, tools: tools,
                                              profile: session?.folder) { [weak self] id, status in
                guard let self, self.generation == token, self.busy else { return }
                self.statuses[id] = status
                if case .working(let progress) = status, !self.stopping { self.report(progress) }
            }
            let saved = statuses.values.filter { $0 == .saved }.count
            let skipped = statuses.values.filter { $0 == .skipped }.count
            let failed = selected.count - saved - skipped
            if failed == 0 {
                if let listLink, listLink == link { videoText = "" }
                collectionText = ""
                report("\(saved) saved · \(skipped) already on disk")
            } else {
                report("\(saved) saved · \(skipped) already on disk · \(failed) failed", error: true)
            }
        }
    }

    private func endSessionAfterRun() {
        if session != nil { needsNewPreview = true; session = nil }
    }

    private func run(_ initial: String, operation: @escaping @MainActor (Int) async throws -> Void) {
        guard !busy else { return }
        busy = true
        generation += 1
        report(initial)
        result = nil
        job = Task {
            defer {
                if stopping { endSessionAfterRun() }
                busy = false
                stopping = false
                job = nil
            }
            do {
                try Task.checkCancellation()
                try await operation(generation)
            } catch {
                if Task.isCancelled || error is CancellationError {
                    report(page == .collection ? "Stopped. Completed files are safe." : "Canceled.")
                } else {
                    report(error.localizedDescription, error: true)
                }
            }
        }
    }

    func cancel() {
        guard busy, !stopping else { return }
        stopping = true
        report("Stopping…")
        job?.cancel()
    }

    func close() {
        persistPreferences()
        cancel()
        expiry?.cancel()
        if !busy { endSession() }
    }

    func waitForJob() async {
        await job?.value
    }
}
