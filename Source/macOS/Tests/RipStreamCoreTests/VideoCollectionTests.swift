import XCTest
@testable import RipStreamCore

final class VideoCollectionTests: XCTestCase {
    private let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString,
                                                                                     isDirectory: true)

    override func setUpWithError() throws {
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: false)
    }

    override func tearDownWithError() throws {
        try FileManager.default.removeItem(at: folder)
    }

    private func collection(_ address: String) throws -> SocialLink {
        try XCTUnwrap(SocialLink.parse(address, collection: true))
    }

    func testChannelsDeduplicateTabsAndRejectUntrustedEntries() async throws {
        let link = try collection("https://www.youtube.com/@test.channel/videos")
        let json = #"""
        {"title":"Sample - Videos", "entries":[
          {"entries":[
            {"id":"clip0000001","title":"New\n   clip","duration":125.1},
            {"id":"clip0000002","title":"Short"},
            {"id":"clip0000003","availability":"private"},
            {"id":"clip0000004","title":"[Deleted video]"},
            {"id":"clip0000005","availability":"needs_auth"},
            {"id":"clip0000006","title":"[Private video]"},
            {"id":"clip0000007","availability":"subscriber_only"},
            {"id":"clip0000008","availability":"premium_only"}
          ]},
          {"entries":[
            {"id":"clip0000002","title":"Duplicate"},
            {"url":"https://youtu.be/clip0000009?si=extra","duration":90061.2,"live_status":"was_live"},
            {"id":"clip0000010","live_status":"is_live"},
            {"id":"clip0000011","live_status":"is_upcoming"},
            {"id":"clip0000012","live_status":"post_live"},
            {"id":"clip0000013","url":"https://vimeo.com/1234"},
            {"id":"clip0000014","url":"https://youtu.be/clip0000015"},
            {"id":"clip0000016","url":"https://example.invalid/download"},
            {"id":"clip0000017","url":"file:///private/test.mp4"},
            {"id":"../malformed"},null
          ]}
        ]}
        """#
        let result = try await VideoCollection.preview(link) { _ in Data(json.utf8) }
        XCTAssertEqual(result.title, "Sample")
        XCTAssertTrue(result.partial)
        XCTAssertEqual(result.videos.map(\.title), ["New clip", "Short", "YouTube clip0000009"])
        XCTAssertEqual(result.videos.map(\.duration), ["2:05", "—", "25:01:01"])
        XCTAssertEqual(result.rows.map(\.number), Array(1...12))
        XCTAssertEqual(result.duplicates, 1)
        XCTAssertTrue(result.previewMessage.contains("9 unavailable. 1 duplicate skipped."))
        XCTAssertTrue(result.previewMessage.contains("Sign in & preview"))
        XCTAssertEqual(result.rows[2].access, "Private")
        XCTAssertEqual(result.rows[4].access, "Account")
        XCTAssertTrue(result.rows[9].skipReason?.contains("Live now") == true)
        XCTAssertTrue(result.rows[10].skipReason?.contains("premiered") == true)
        XCTAssertTrue(result.rows[11].skipReason?.contains("processing") == true)
        for video in result.videos {
            XCTAssertEqual(video.link.url.absoluteString, "https://www.youtube.com/watch?v=" + video.id)
        }
    }

    func testAllUnavailableTitlesRemainVisibleAndCannotBeQueued() async throws {
        let source = try collection("https://www.youtube.com/playlist?list=PL0123456789abcde")
        let list = try await VideoCollection.preview(source) { _ in
            Data(#"""
            {"title":"Private list","entries":[
              {"id":"clip0000001","title":"[Private video]"},
              {"id":"clip0000002","title":"[Unavailable video]"},
              {"id":"clip0000003","availability":"subscriber_only"}
            ]}
            """#.utf8)
        }
        XCTAssertEqual(list.rows.map(\.id), ["clip0000001", "clip0000002", "clip0000003"])
        XCTAssertTrue(list.rows.allSatisfy { $0.skipReason != nil })
        XCTAssertFalse(list.partial)
        XCTAssertTrue(list.videos.isEmpty)
        do {
            _ = try await list.run(selected: Set(list.rows.map(\.id)), in: folder, kind: .mp4,
                                   update: { _, _ in XCTFail("Unavailable title started") }, save: Self.save)
            XCTFail("Unavailable titles must never reach the queue")
        } catch CollectionFailure.noSelection {}
        XCTAssertFalse(FileManager.default.fileExists(atPath: list.destination(in: folder).path))
    }

    func testChannelTabReferencesAreBoundedAndStayOnSelectedChannel() async throws {
        let source = try collection("https://www.youtube.com/@example")
        var requests = [URL]()
        let result = try await VideoCollection.preview(source) { page in
            requests.append(page.url)
            if page == source {
                return Data(#"""
                {"entries":[{"id":"clip0000001"},{"url":"https://www.youtube.com/@example/shorts"},
                  {"url":"https://www.youtube.com/@example/shorts"},{"url":"https://www.youtube.com/@other/streams"}]}
                """#.utf8)
            }
            return Data(#"{"entries":[{"id":"clip0000002"},{"id":"clip0000001"}]}"#.utf8)
        }
        XCTAssertEqual(requests.map(\.absoluteString), [source.url.absoluteString, source.url.absoluteString + "/shorts"])
        XCTAssertEqual(result.videos.map(\.id), ["clip0000001", "clip0000002"])
    }

    func testVimeoAndTikTokIDsAndUnlistedVideoHash() async throws {
        let vimeo = try collection("https://vimeo.com/showcase/2632481")
        let result = try await VideoCollection.preview(vimeo) { _ in
            Data(#"""
            {"id":"2632481","entries":[
              {"id":12345,"url":"https://vimeo.com/12345/abcdef0123"},
              {"id":"12346"},{"id":"12347","url":"https://vimeo.com/12348"},{"id":true}
            ]}
            """#.utf8)
        }
        XCTAssertEqual(result.videos.map { $0.link.url.absoluteString }, [
            "https://player.vimeo.com/video/12345?h=abcdef0123", "https://player.vimeo.com/video/12346"
        ])
        let channel = try collection("https://vimeo.com/channels/fixtures")
        let item = try await VideoCollection.preview(channel) { _ in
            Data(#"{"entries":[{"id":"12345","url":"https://vimeo.com/channels/fixtures/12345"}]}"#.utf8)
        }
        XCTAssertEqual(item.videos.first?.link.url.absoluteString, "https://player.vimeo.com/video/12345")
        let tiktok = try collection("https://www.tiktok.com/@test.user")
        let profile = try await VideoCollection.preview(tiktok) { _ in
            Data(#"""
            {"entries":[
              {"url":"https://www.tiktok.com/@test.user/video/7312345678901234567?share_id=extra"},
              {"id":"7312345678901234568"},{"id":"1234","url":"https://vm.tiktok.com/1234"}
            ]}
            """#.utf8)
        }
        XCTAssertEqual(profile.videos.map(\.id), ["7312345678901234567", "7312345678901234568"])
    }

    func testSignedPreviewIncludesUploadsAndOnlyAllowsOneRun() async throws {
        let link = try collection("https://www.youtube.com/@sample")
        let profile = folder.appendingPathComponent("synthetic-profile")
        let result = try await VideoCollection.preview(link, profile: profile) { page in
            if page == link {
                return Data(#"{"channel_id":"UC0123456789abcdefghijkl","entries":[{"id":"clip0000001"}]}"#.utf8)
            }
            XCTAssertEqual(page.url.absoluteString, "https://www.youtube.com/playlist?list=UU0123456789abcdefghijkl")
            return Data(#"{"entries":[{"id":"clip0000001"},{"id":"clip0000002","title":"[Private video]"}]}"#.utf8)
        }
        XCTAssertEqual(result.videos.map(\.id), ["clip0000001", "clip0000002"])
        XCTAssertFalse(result.partial)
        XCTAssertEqual(result.duplicates, 0, "Uploads overlap is expected")
        XCTAssertEqual(result.videos.last?.access, "Private")
        XCTAssertTrue(result.previewMessage.contains("15 minutes"))
        let approval = try XCTUnwrap(result.approval)
        do {
            try await approval.consume(folder)
            XCTFail("Another profile cannot be substituted")
        } catch CollectionFailure.expired {}
        _ = try await result.run(selected: ["clip0000002"], in: folder, kind: .mp4, profile: profile,
                                 update: { _, _ in }, save: Self.save)
        do {
            try await approval.consume(profile)
            XCTFail("Approval should be single use")
        } catch CollectionFailure.expired {}
        let stale = CollectionApproval(profile: profile, now: ContinuousClock().now.advanced(by: .seconds(-901)))
        do {
            try await stale.consume(profile)
            XCTFail("Approval should expire")
        } catch CollectionFailure.expired {}
    }

    private static func save(_ video: CollectionVideo, _ folder: URL,
                             _ progress: @escaping @Sendable (String) -> Void) throws -> URL {
        progress("Saving…")
        let output = folder.appendingPathComponent(video.id + ".mp4")
        try Data(video.id.utf8).write(to: output, options: .withoutOverwriting)
        return output
    }

    @MainActor
    private final class Results {
        var rows = [String: BatchStatus]()
    }

    @MainActor
    func testCancellationResumeSelectionAndPartialFailure() async throws {
        let link = try collection("https://www.youtube.com/playlist?list=PL0123456789abcde")
        let result = try await VideoCollection.preview(link) { _ in
            Data(#"""
            {"title":"../Queue: Test", "entries":[
              {"id":"clip0000001"},{"id":"clip0000002"},{"id":"clip0000003"},{"id":"clip0000004"}
            ]}
            """#.utf8)
        }
        let selected: Set<String> = ["clip0000001", "clip0000002", "clip0000003"]
        let rows = Results()
        let report: @MainActor @Sendable (String, BatchStatus) -> Void = { id, status in rows.rows[id] = status }
        do {
            _ = try await result.run(selected: selected, in: folder, kind: .mp4, update: report) { video, dir, progress in
                if video.id == "clip0000002" { throw CancellationError() }
                return try Self.save(video, dir, progress)
            }
            XCTFail("Expected cancellation")
        } catch is CancellationError {}
        XCTAssertEqual(rows.rows["clip0000001"], .saved)
        XCTAssertEqual(rows.rows["clip0000002"], .stopped)
        XCTAssertNil(rows.rows["clip0000003"])

        let target = try await result.run(selected: selected, in: folder, kind: .mp4, update: report) { video, dir, progress in
            if video.id == "clip0000002" { throw MediaToolFailure.unavailable }
            return try Self.save(video, dir, progress)
        }
        XCTAssertEqual(target.path, folder.appendingPathComponent("Queue Test").path)
        XCTAssertEqual(rows.rows["clip0000001"], .skipped)
        XCTAssertEqual(rows.rows["clip0000002"], .failed(MediaToolFailure.unavailable.localizedDescription))
        XCTAssertEqual(rows.rows["clip0000003"], .saved)
        XCTAssertNil(rows.rows["clip0000004"])
        _ = try await result.run(selected: selected, in: folder, kind: .mp4, update: report, save: Self.save)
        XCTAssertEqual(rows.rows["clip0000002"], .saved)
        XCTAssertEqual(rows.rows["clip0000003"], .skipped)
        let index = try String(contentsOf: target.appendingPathComponent(BatchJournal.name), encoding: .utf8)
        XCTAssertTrue(index.hasPrefix("# Cutroom batch index v1\nYouTubeMP4:clip0000001\t11\t"))
        XCTAssertEqual(index.split(separator: "\n").count, 4)
        XCTAssertFalse(index.contains("https://"))
    }

    @MainActor
    func testPerVideoRestrictionsDoNotPreventRemainingDownloads() async throws {
        let source = try collection("https://vimeo.com/channels/fixtures")
        let list = try await VideoCollection.preview(source) { _ in
            Data(#"""
            {"title":"Clips","entries":[
                {"id":"1","availability":"premium_only"},{"id":"2"},{"id":"3"},{"id":"4"},
                {"id":"5","availability":"unlisted"}
            ]}
            """#.utf8)
        }
        let result = Results()
        _ = try await list.run(selected: Set(list.rows.map(\.id)), in: folder, kind: .bestVideo,
                               update: { id, status in result.rows[id] = status }) { video, folder, progress in
            switch video.id {
            case "2": throw MediaToolFailure.protected
            case "3": throw MediaToolFailure.upcoming
            case "4": throw MediaToolFailure.signIn
            default: return try Self.save(video, folder, progress)
            }
        }
        XCTAssertNil(result.rows["1"])
        XCTAssertEqual(result.rows["2"], .failed(MediaToolFailure.protected.localizedDescription))
        XCTAssertEqual(result.rows["3"], .failed(MediaToolFailure.upcoming.localizedDescription))
        XCTAssertEqual(result.rows["4"], .failed(MediaToolFailure.signIn.localizedDescription))
        XCTAssertEqual(result.rows["5"], .saved)
        XCTAssertEqual(list.rows.last?.access, "Unlisted")
    }

    func testMalformedRecordCannotClaimAnExistingFile() throws {
        let file = folder.appendingPathComponent("sample.mp4")
        try Data([1]).write(to: file)
        try FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSince1970: 1_000_000_000)],
                                              ofItemAtPath: file.path)
        let journal = folder.appendingPathComponent(BatchJournal.name)
        let record = "\t1\t631355968000000000\tsample.mp4\n"
        let contents = "# Cutroom batch index v1\nVimeoMP4:1" + record + "invalid key" + record + "truncated"
        try Data(contents.utf8).write(to: journal)
        let index = try BatchJournal(folder: folder)
        defer { index.close() }
        XCTAssertTrue(index.contains("VimeoMP4:1"))
        XCTAssertThrowsError(try index.record("VimeoMP4:2\n", output: file))
        XCTAssertTrue(try String(contentsOf: journal, encoding: .utf8).hasSuffix("truncated\n"))
    }

    func testJournalRejectsConcurrentWriterAndDetectsChangedFiles() throws {
        let journal = try BatchJournal(folder: folder)
        defer { journal.close() }
        XCTAssertThrowsError(try BatchJournal(folder: folder))
        let file = folder.appendingPathComponent("sample.mp4")
        let key = "VimeoVideo:123"
        try Data([1]).write(to: file)
        try FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSince1970: 1_000_000_000)],
                                              ofItemAtPath: file.path)
        try journal.record(key, output: file)
        XCTAssertTrue(journal.contains(key))
        XCTAssertFalse(journal.contains("VimeoMP4:123"))
        let index = try String(contentsOf: folder.appendingPathComponent(BatchJournal.name), encoding: .utf8)
        XCTAssertTrue(index.contains("VimeoVideo:123\t1\t631355968000000000\tsample.mp4\n"))
        try FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSince1970: 1_000_000_001)],
                                              ofItemAtPath: file.path)
        XCTAssertFalse(journal.contains(key))
        try journal.record(key, output: file)
        try journal.record("VimeoVideo:456", output: file)
        XCTAssertFalse(journal.contains(key))
        XCTAssertTrue(journal.contains("VimeoVideo:456"))
        try Data([1, 2]).write(to: file)
        XCTAssertFalse(journal.contains("VimeoVideo:456"))
    }

    func testJournalRejectsSymlinksAndDoesNotAppendToUnrelatedFile() throws {
        let journal = folder.appendingPathComponent(BatchJournal.name)
        let other = folder.appendingPathComponent("test.txt")
        try Data("unrelated".utf8).write(to: other)
        let files = FileManager.default
        try files.createSymbolicLink(at: journal, withDestinationURL: other)
        XCTAssertThrowsError(try BatchJournal(folder: folder))
        try files.removeItem(at: journal)
        try files.moveItem(at: other, to: journal)
        XCTAssertThrowsError(try BatchJournal(folder: folder))
        XCTAssertEqual(try Data(contentsOf: journal), Data("unrelated".utf8))
        let link = folder.appendingPathComponent("alias")
        try files.createSymbolicLink(at: link, withDestinationURL: folder)
        XCTAssertThrowsError(try BatchJournal(folder: link))
    }
}
