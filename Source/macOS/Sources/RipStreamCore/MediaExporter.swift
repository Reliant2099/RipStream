// macOS 13 uses the callback-based export API. Configure the session before
// starting, then only read progress or request cancellation while it runs.
@preconcurrency import AVFoundation
import Darwin
import Foundation

public enum ExportFormat: String, CaseIterable, Sendable {
    case m4a, mp4
}

public enum MediaExporter {
    // A cancellation handler may run concurrently with AVFoundation's export.
    // Expose only its cancellation operation across the task boundary.
    private struct Cancellation: @unchecked Sendable {
        private let session: AVAssetExportSession
        init(_ session: AVAssetExportSession) { self.session = session }
        func stop() { session.cancelExport() }
    }

    enum Failure: LocalizedError, Equatable {
        case localOnly, invalidSource, wrongExtension(ExportFormat), occupied
        case missingTrack(ExportFormat), unsupported, failed

        var errorDescription: String? {
            switch self {
            case .localOnly: return "Choose local files for both the source and destination."
            case .invalidSource: return "Choose a readable media file."
            case .wrongExtension(let format): return "Save the file with a .\(format.rawValue) extension."
            case .occupied: return "A file already exists there. Choose a different name."
            case .missingTrack(.m4a): return "M4A export requires an audio track."
            case .missingTrack(.mp4): return "MP4 export requires a video track."
            case .unsupported: return "AVFoundation cannot convert this file to the selected format."
            case .failed: return "The conversion did not produce a complete file."
            }
        }
    }

    public static func export(source: URL, destination: URL, format: ExportFormat,
                              trim: ClipRange? = nil,
                              progress: @escaping @Sendable (String) -> Void = { _ in }) async throws {
        try Task.checkCancellation()
        let files = FileManager.default
        for url in [source, destination] {
            guard url.isFileURL, (url.host ?? "").isEmpty || url.host == "localhost" else {
                throw Failure.localOnly
            }
        }
        guard destination.pathExtension.lowercased() == format.rawValue else {
            throw Failure.wrongExtension(format)
        }
        guard !files.fileExists(atPath: destination.path) else { throw Failure.occupied }
        guard files.isReadableFile(atPath: source.path),
              try source.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile == true
        else { throw Failure.invalidSource }

        // A local movie or playlist can itself point to external resources.
        progress("Checking recording…")
        let restrictions: [String: Any] = [
            AVURLAssetReferenceRestrictionsKey: AVAssetReferenceRestrictions.forbidAll.rawValue
        ]
        let asset = AVURLAsset(url: source, options: restrictions)
        let track: AVMediaType = format == .m4a ? .audio : .video
        let tracks = try await asset.loadTracks(withMediaType: track)
        guard !tracks.isEmpty else { throw Failure.missingTrack(format) }
        let preset = format == .m4a ? AVAssetExportPresetAppleM4A : AVAssetExportPresetHighestQuality
        let fileType: AVFileType = format == .m4a ? .m4a : .mp4
        guard let session = AVAssetExportSession(asset: asset, presetName: preset),
              session.supportedFileTypes.contains(fileType) else { throw Failure.unsupported }
        if let trim {
            let duration = try await asset.load(.duration)
            let end = min(trim.end ?? duration.seconds, duration.seconds)
            guard end.isFinite, trim.start < end else { throw ClipRange.Invalid.outsideRecording }
            session.timeRange = CMTimeRange(start: CMTime(seconds: trim.start, preferredTimescale: 1000),
                                             end: CMTime(seconds: end, preferredTimescale: 1000))
        }

        let staging = destination.deletingLastPathComponent()
            .appendingPathComponent(".ripstream-\(UUID().uuidString)", isDirectory: true)
        try files.createDirectory(at: staging, withIntermediateDirectories: false,
                                  attributes: [.posixPermissions: 0o700])
        defer { try? files.removeItem(at: staging) }
        let output = staging.appendingPathComponent("export.\(format.rawValue)")
        session.outputURL = output
        session.outputFileType = fileType
        try Task.checkCancellation()
        let phase = "Converting to " + format.rawValue.uppercased()
        progress(phase + " · 0%")
        let monitor = Task {
            var last = 0
            while !Task.isCancelled {
                do { try await Task.sleep(for: .milliseconds(250)) } catch { return }
                let fraction = session.progress
                guard fraction.isFinite else { continue }
                let percent = Int(min(99, max(0, fraction * 100)))
                if percent > last {
                    last = percent
                    progress("\(phase) · \(percent)%")
                }
            }
        }
        let cancellation = Cancellation(session)
        await withTaskCancellationHandler {
            await withCheckedContinuation { (completion: CheckedContinuation<Void, Never>) in
                session.exportAsynchronously { completion.resume() }
                // Cancellation may have arrived just before the session started.
                if Task.isCancelled { session.cancelExport() }
            }
        } onCancel: {
            cancellation.stop()
        }
        monitor.cancel()
        await monitor.value
        try Task.checkCancellation()
        if session.status == .cancelled { throw CancellationError() }
        if let error = session.error { throw error }
        guard session.status == .completed, MediaTools.isRegularOutput(output) else { throw Failure.failed }
        progress("Verifying \(format.rawValue.uppercased())…")
        let result = AVURLAsset(url: output, options: restrictions)
        let duration = try await result.load(.duration)
        let exported = try await result.loadTracks(withMediaType: track)
        guard duration.seconds.isFinite, duration.seconds > 0, !exported.isEmpty else { throw Failure.failed }
        try Task.checkCancellation()
        try publish(output, to: destination)
    }

    // A second export may have won the name since the initial existence check.
    static func publish(_ output: URL, to destination: URL) throws {
        guard renamex_np(output.path, destination.path, UInt32(RENAME_EXCL)) == 0 else {
            let code = errno
            if code == EEXIST { throw Failure.occupied }
            throw POSIXError(POSIXErrorCode(rawValue: code) ?? .EIO)
        }
    }
}
