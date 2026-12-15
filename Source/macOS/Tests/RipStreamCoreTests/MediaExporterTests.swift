import AVFoundation
import XCTest
@testable import RipStreamCore

final class MediaExporterTests: XCTestCase {
    private let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)

    override func setUpWithError() throws {
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: false)
    }

    override func tearDownWithError() throws {
        try FileManager.default.removeItem(at: folder)
    }

    private func tone() throws -> URL {
        let url = folder.appendingPathComponent("tone.caf")
        let format = try XCTUnwrap(AVAudioFormat(standardFormatWithSampleRate: 44100, channels: 1))
        let buffer = try XCTUnwrap(AVAudioPCMBuffer(pcmFormat: format, frameCapacity: 22050))
        buffer.frameLength = buffer.frameCapacity
        let samples = try XCTUnwrap(buffer.floatChannelData)[0]
        for index in 0..<Int(buffer.frameLength) {
            samples[index] = 0.1 * sin(2 * Float.pi * 440 * Float(index) / 44100)
        }
        try AVAudioFile(forWriting: url, settings: format.settings).write(from: buffer)
        return url
    }

    func testAudioRoundTrip() async throws {
        let source = try tone()
        let original = try Data(contentsOf: source)
        let output = folder.appendingPathComponent("My tone.m4a")
        try await MediaExporter.export(source: source, destination: output, format: .m4a)
        let duration = try await AVURLAsset(url: output).load(.duration)
        XCTAssertEqual(duration.seconds, 0.5, accuracy: 0.1)
        XCTAssertEqual(try Data(contentsOf: source), original)
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: folder.path).sorted(),
                       ["My tone.m4a", "tone.caf"])
    }

    func testVideoUsingManualSample() async throws {
        var root = URL(fileURLWithPath: #filePath)
        for _ in 0..<5 { root.deleteLastPathComponent() }
        let sample = root.appendingPathComponent("Source/Manual/sample.mp4")
        let output = folder.appendingPathComponent("copy.mp4")
        try await MediaExporter.export(source: sample, destination: output, format: .mp4)
        let video = try await AVURLAsset(url: output).loadTracks(withMediaType: .video)
        XCTAssertFalse(video.isEmpty)
        let trimmed = folder.appendingPathComponent("trim.mp4")
        try await MediaExporter.export(source: sample, destination: trimmed, format: .mp4,
                                       trim: ClipRange(start: "0:01", end: "0:04"))
        let duration = try await AVURLAsset(url: trimmed).load(.duration)
        XCTAssertEqual(duration.seconds, 3, accuracy: 0.15)
    }

    func testValidation() async throws {
        let source = try tone()
        let output = folder.appendingPathComponent("copy.mp4")
        let remote = try XCTUnwrap(URL(string: "https://example.invalid/movie.mp4"))
        let cases: [(URL, URL, MediaExporter.Failure)] = [
            (remote, output, .localOnly), (source, remote, .localOnly),
            (source, source, .wrongExtension(.mp4)), (folder, output, .invalidSource),
            (source, output, .missingTrack(.mp4))
        ]
        for (input, destination, expected) in cases {
            do {
                try await MediaExporter.export(source: input, destination: destination, format: .mp4)
                XCTFail("Expected \(expected)")
            } catch {
                XCTAssertEqual(error as? MediaExporter.Failure, expected)
            }
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: output.path))
    }

    func testLateCollisionPreservesBothFiles() throws {
        let output = folder.appendingPathComponent("output.m4a")
        let existing = folder.appendingPathComponent("existing.m4a")
        try Data([1]).write(to: output)
        try Data([2]).write(to: existing)
        XCTAssertThrowsError(try MediaExporter.publish(output, to: existing)) {
            XCTAssertEqual($0 as? MediaExporter.Failure, .occupied)
        }
        XCTAssertEqual(try Data(contentsOf: output), Data([1]))
        XCTAssertEqual(try Data(contentsOf: existing), Data([2]))
    }

    func testCancelledTaskPublishesNothing() async throws {
        let source = try tone()
        let output = folder.appendingPathComponent("copy.m4a")
        let task = Task {
            withUnsafeCurrentTask { $0?.cancel() }
            try await MediaExporter.export(source: source, destination: output, format: .m4a)
        }
        do {
            try await task.value
            XCTFail("Expected cancellation")
        } catch is CancellationError {}
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: folder.path), ["tone.caf"])
    }
}
