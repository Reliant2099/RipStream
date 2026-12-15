import XCTest
@testable import RipStream
@testable import RipStreamCore

final class WorkspaceTests: XCTestCase {
    @MainActor
    func testFailureCancelSuccessThenPreviewAndSaveOneTitle() async throws {
        let files = FileManager.default
        let folder = files.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try files.createDirectory(at: folder, withIntermediateDirectories: false)
        defer { try? files.removeItem(at: folder) }
        let domain = "RipStreamTests." + UUID().uuidString
        let defaults = try XCTUnwrap(UserDefaults(suiteName: domain))
        defer { defaults.removePersistentDomain(forName: domain) }
        defaults.set(folder, forKey: "saveFolder")

        // Each step runs against a synthetic provider and two local tool doubles.
        func tool(_ name: String, _ body: String) throws -> URL {
            let url = folder.appendingPathComponent(name)
            try ("#!/bin/sh\nset -eu\n" + body + "\n").write(to: url, atomically: true, encoding: .utf8)
            try files.setAttributes([.posixPermissions: 0o700], ofItemAtPath: url.path)
            return url
        }
        let provider = try tool("provider", """
            case "$*" in
                *--dump-single-json*)
                    echo '{"title":"Set","entries":[{"id":"clip0000001","title":"One"},{"id":"clip0000002","title":"Two"}]}' ;;
                *clip0000003*) exit 1 ;;
                *) echo data > source.mp4; echo 'TITLE "Sample"' ;;
            esac
            """)
        let encoder = try tool("encoder", "for arg in \"$@\"; do last=$arg; done\necho media > \"$last\"")
        let probe = try tool("probe", """
            echo '{"streams":[{"codec_type":"video","codec_name":"h264"}],"format":{"duration":"5.0"}}'
            """)
        let tools = MediaTools(downloader: provider, ffmpeg: encoder, ffprobe: probe, deno: nil)
        let model = Workspace(defaults: defaults, discover: { tools })
        model.setText("https://youtu.be/clip0000003")
        model.save()
        await model.waitForJob()
        XCTAssertTrue(model.isError)
        XCTAssertEqual(model.videoText, "https://youtu.be/clip0000003")
        model.setText("https://youtu.be/clip0000001")
        model.save()
        model.close()
        await model.waitForJob()
        XCTAssertFalse(model.busy)
        XCTAssertNil(model.result)
        XCTAssertEqual(model.videoText, "https://youtu.be/clip0000001")
        model.save()
        await model.waitForJob()
        XCTAssertEqual(model.result?.lastPathComponent, "Sample.mp4")
        XCTAssertEqual(model.videoText, "")

        model.switchPage(.collection)
        model.setText("https://www.youtube.com/playlist?list=PL0123456789abcdef")
        model.preview()
        await model.waitForJob()
        XCTAssertEqual(model.selected.count, 2)
        XCTAssertFalse(files.fileExists(atPath: model.destination.path))
        model.selected = ["clip0000002"]
        model.save()
        await model.waitForJob()
        XCTAssertEqual(model.statuses, ["clip0000002": .saved])
        XCTAssertEqual(model.collectionText, "")
        XCTAssertTrue(files.fileExists(atPath: folder.appendingPathComponent("Set/Two.mp4").path))
        XCTAssertFalse(files.fileExists(atPath: folder.appendingPathComponent("Set/One.mp4").path))
    }

    @MainActor
    func testBrowserHandoffIsReviewOnlyAndProtectsDraft() async throws {
        let domain = "RipStreamTests." + UUID().uuidString
        let defaults = try XCTUnwrap(UserDefaults(suiteName: domain))
        defer { defaults.removePersistentDomain(forName: domain) }
        let model = Workspace(defaults: defaults)
        XCTAssertEqual(model.page, .link)
        let video = try XCTUnwrap(URL(string: "cutroom://open/?mode=video&url=https%3A%2F%2Fyoutu.be%2Fclip0000001"))
        let batch = try XCTUnwrap(URL(string: "cutroom://open/?mode=batch&url=https%3A%2F%2Fwww.youtube.com%2F%40sample"))
        model.receive(video)
        XCTAssertTrue(model.ready)
        XCTAssertFalse(model.busy)
        XCTAssertNil(model.dialog)
        model.receive(batch)
        XCTAssertEqual(model.page, .link)
        XCTAssertEqual(model.pending?.isCollection, true)
        model.openPending()
        XCTAssertEqual(model.page, .collection)
        XCTAssertNil(model.collection)
        XCTAssertFalse(model.ready)
        XCTAssertFalse(model.busy)
        XCTAssertNil(model.session)
        model.switchPage(.link)
        XCTAssertEqual(model.videoText, "https://www.youtube.com/watch?v=clip0000001")
        XCTAssertFalse(defaults.dictionaryRepresentation().values.contains { String(describing: $0).contains("clip0000001") })
    }

    @MainActor
    func testVideoAndPlaylistAreSeparateChoices() async throws {
        let domain = "RipStreamTests." + UUID().uuidString
        let defaults = try XCTUnwrap(UserDefaults(suiteName: domain))
        defer { defaults.removePersistentDomain(forName: domain) }
        let model = Workspace(defaults: defaults)
        model.setText("https://www.youtube.com/watch?v=clip0000001&list=PL0123456789abcdef")
        XCTAssertEqual(model.link?.isCollection, false)
        XCTAssertEqual(model.listLink?.isCollection, true)
        model.showList()
        XCTAssertEqual(model.page, .collection)
        XCTAssertEqual(model.collectionText, "https://www.youtube.com/playlist?list=PL0123456789abcdef")
        XCTAssertFalse(model.busy)
        model.loadFile(URL(fileURLWithPath: "/tmp/RipStream-fixture.mov"))
        model.format = .m4a
        XCTAssertTrue(model.native)
        XCTAssertTrue(model.ready)
        model.switchPage(.link)
        XCTAssertEqual(model.format, .mp4)
        XCTAssertNotNil(model.file)
        XCTAssertNil(model.result)
    }
}
