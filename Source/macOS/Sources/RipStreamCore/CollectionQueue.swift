import Foundation

public enum BatchStatus: Equatable, Sendable {
    case working(String), saved, skipped, stopped, failed(String)

    public var complete: Bool { self == .saved || self == .skipped }
}

// Copies of a signed-in preview share one approval. A retry needs a new
// confirmation, including after a cancelled or partially completed run.
actor CollectionApproval {
    private var profile: URL?
    private let expires: ContinuousClock.Instant

    init(profile: URL, now: ContinuousClock.Instant = ContinuousClock().now) {
        self.profile = profile
        expires = now.advanced(by: .seconds(900))
    }

    func consume(_ selected: URL?) throws {
        guard let profile, profile == selected, ContinuousClock().now < expires else {
            throw CollectionFailure.expired
        }
        self.profile = nil
    }
}

extension VideoCollection {
    public func download(selected: Set<String>, in folder: URL, kind: OutputKind, tools: MediaTools,
                         profile: URL? = nil,
                         update: @escaping @MainActor @Sendable (String, BatchStatus) -> Void) async throws -> URL {
        let delay: UInt64 = profile == nil ? 1_800_000_000 : 5_500_000_000
        return try await run(selected: selected, in: folder, kind: kind, profile: profile,
                             delay: delay, update: update) { video, destination, progress in
            try await tools.save(.link(video.link), in: destination, name: video.title,
                                 options: ExportOptions(kind: kind), profile: profile, progress: progress)
        }
    }

    func run(selected: Set<String>, in folder: URL, kind: OutputKind, profile: URL? = nil,
             delay: UInt64 = 0,
             update: @escaping @MainActor @Sendable (String, BatchStatus) -> Void,
             save: (CollectionVideo, URL, @escaping @Sendable (String) -> Void) async throws -> URL) async throws -> URL {
        try Task.checkCancellation()
        let chosen = videos.filter { selected.contains($0.id) }
        guard !chosen.isEmpty else { throw CollectionFailure.noSelection }
        if let approval {
            try await approval.consume(profile)
        } else if profile != nil {
            throw CollectionFailure.expired
        }
        let target = destination(in: folder)
        let journal = try BatchJournal(folder: target)
        defer { journal.close() }
        var started = false
        for video in chosen {
            try Task.checkCancellation()
            let key = video.link.site.rawValue + kind.journalName + ":" + video.id
            if journal.contains(key) {
                await update(video.id, .skipped)
                continue
            }
            let progress = await RowProgress(id: video.id, update: update)
            do {
                if started && delay > 0 { try await Task.sleep(nanoseconds: delay) }
                try Task.checkCancellation()
                started = true
                let output = try await save(video, target) { message in
                    Task { @MainActor in progress.report(.working(message)) }
                }
                // Once published, journal the file even if Stop was just clicked.
                try journal.record(key, output: output)
                await progress.report(.saved)
            } catch is CancellationError {
                await progress.report(.stopped)
                throw CancellationError()
            } catch {
                await progress.report(.failed(error.localizedDescription))
                // A missing title should not block the next available one.
                // Disk, network, session and rate-limit failures affect the whole run.
                guard let failure = error as? MediaToolFailure,
                      [.unavailable, .source, .noAudio, .noVideo, .conversion, .verification,
                       .protected, .upcoming, .signIn].contains(failure)
                else { throw error }
            }
        }
        try Task.checkCancellation()
        return target
    }
}

private extension OutputKind {
    var journalName: String {
        switch self {
        case .mp4: return "MP4"
        case .mp3: return "MP3"
        case .bestVideo: return "Video"
        case .bestAudio: return "Audio"
        }
    }
}

// A progress notification already enqueued on the main actor must never
// overwrite a terminal status, including when a user immediately retries.
@MainActor
private final class RowProgress {
    let id: String
    let update: @MainActor @Sendable (String, BatchStatus) -> Void
    var finished = false

    init(id: String, update: @escaping @MainActor @Sendable (String, BatchStatus) -> Void) {
        self.id = id
        self.update = update
        update(id, .working("Preparing…"))
    }

    func report(_ status: BatchStatus) {
        guard !finished else { return }
        switch status {
        case .working: break
        default: finished = true
        }
        update(id, status)
    }
}
