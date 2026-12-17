import XCTest
@testable import RipStreamCore

final class SocialLinkTests: XCTestCase {
    private let video = "https://www.youtube.com/watch?v=clip0000001"
    private let playlist = "https://www.youtube.com/playlist?list=PLAbcd0123456789"

    func testVideoFormsAndCanonicalBrowserHandoffs() throws {
        // Same synthetic inputs and canonical targets as Browser/tests/links.cjs.
        let cases: [(SocialLink.Site, String, String)] = [
            (.youtube, "youtu.be/clip0000001?si=x", video),
            (.youtube, "  HTTP://M.YOUTUBE.COM/shorts/clip0000001?si=tracking#ignored  ", video),
            (.youtube, "https://youtube-nocookie.com/embed/clip0000001", video),
            (.youtube, "https://studio.youtube.com/video/clip0000001/edit", video),
            (.youtube, "music.youtube.com/watch?v=clip000000%31", video),
            (.facebook, "facebook.com/foo/videos/title/12345/?reference=user", "https://www.facebook.com/foo/videos/12345/"),
            (.facebook, "m.facebook.com/watch/?v=1234567&fbclid=foo", "https://www.facebook.com/watch/?v=1234567"),
            (.facebook, "facebook.com/groups/sample/permalink/12345", "https://www.facebook.com/groups/sample/permalink/12345/"),
            (.facebook, "facebook.com/reels/12345", "https://www.facebook.com/reel/12345"),
            (.facebook, "facebook.com/story.php?id=12&story_fbid=pfbidABC", "https://www.facebook.com/story.php?story_fbid=pfbidABC&id=12"),
            (.instagram, "m.instagram.com/name/reels/Xabcd-123/?igsh=x", "https://www.instagram.com/reel/Xabcd-123/"),
            (.instagram, "//instagr.am/p/clip123/embed/", "https://www.instagram.com/p/clip123/"),
            (.x, "twitter.com/sample/status/123/video/1?other=x", "https://x.com/sample/status/123/video/1"),
            (.x, "mobile.twitter.com/i/web/status/12345?utm_source=x", "https://x.com/i/web/status/12345"),
            (.tiktok, "tiktok.com/@example/video/12345?ui=x", "https://www.tiktok.com/@example/video/12345"),
            (.tiktok, "m.tiktok.com/@/video/12345", "https://www.tiktok.com/share/video/12345"),
            (.vimeo, "vimeo.com/1234/abcd123456?ts=13", "https://player.vimeo.com/video/1234?h=abcd123456"),
            (.vimeo, "https://www.vimeo.com/12345", "https://player.vimeo.com/video/12345")
        ]
        for (site, input, canonical) in cases {
            let link = try XCTUnwrap(SocialLink.parse(input), input)
            XCTAssertEqual(link.site, site)
            XCTAssertEqual(link.url.absoluteString, canonical)
            XCTAssertFalse(link.isCollection)
            XCTAssertNil(link.collectionKind)
            XCTAssertFalse(link.isShare)
            XCTAssertEqual(try handoff(canonical, mode: "video"), link)
            XCTAssertNil(try handoff(canonical, mode: "batch"))
        }
    }

    func testCollectionLabelsAndIndependentVideoAndPlaylistIdentifiers() throws {
        for input in ["youtube.com/@sample", "vimeo.com/channels/sample", "tiktok.com/@sample"] {
            XCTAssertEqual(SocialLink.parse(input, collection: true)?.collectionKind, "Channel")
        }
        for input in [playlist, "vimeo.com/showcase/123", "tiktok.com/@sample/collection/Title-123"] {
            XCTAssertEqual(SocialLink.parse(input, collection: true)?.collectionKind, "Playlist")
        }
        let ambiguousList = video + "&list=WL&list=LL"
        XCTAssertEqual(try handoff(ambiguousList, mode: "video")?.url.absoluteString, video)
        XCTAssertNil(try handoff(ambiguousList, mode: "batch"))
        let ambiguousVideo = video + "&v=clip0000002&list=PLAbcd0123456789"
        XCTAssertNil(try handoff(ambiguousVideo, mode: "video"))
        XCTAssertEqual(try handoff(ambiguousVideo, mode: "batch")?.url.absoluteString, playlist)
        XCTAssertEqual(SocialLink.parse("vimeo.com/123?h=tracking")?.url.absoluteString, "https://player.vimeo.com/video/123")
    }

    func testCollectionsAndHandoffs() throws {
        let context = video + "&list=PLAbcd0123456789&index=4"
        XCTAssertEqual(try handoff(context, mode: "video")?.url.absoluteString, video)
        XCTAssertEqual(try handoff(context, mode: "batch")?.url.absoluteString, playlist)
        let yt = "https://www.youtube.com/"
        let cases = [
            ("www.youtube-nocookie.com/embed/videoseries?list=PLAbcd0123456789", playlist),
            ("youtu.be/clip0000001?list=PLAbcd0123456789", playlist),
            ("studio.youtube.com/playlist/PLAbcd0123456789/edit", playlist),
            ("studio.youtube.com/channel/UC0123456789abcdefghijkl/videos/upload", yt + "channel/UC0123456789abcdefghijkl"),
            ("youtube.com/user/My_Channel/featured", yt + "user/My_Channel"),
            ("youtube.com/%40caf%C3%A9/shorts", yt + "@caf%C3%A9"),
            ("youtube.com/@午後/streams", yt + "@%E5%8D%88%E5%BE%8C"),
            ("youtube.com/watch?v=clip0000001&list=WL", yt + "playlist?list=WL"),
            ("youtube.com/playlist?list=LL", yt + "playlist?list=LL"),
            ("vimeo.com/showcase/12234", "https://vimeo.com/showcase/12234"),
            ("vimeo.com/channels/staffpicks", "https://vimeo.com/channels/staffpicks"),
            ("m.tiktok.com/@sample?ui=x", "https://www.tiktok.com/@sample"),
            ("tiktok.com/@sample/collection/Own%20Videos-123", "https://www.tiktok.com/@sample/collection/Own%20Videos-123")
        ]
        for (input, expected) in cases {
            let link = try XCTUnwrap(SocialLink.parse(input, collection: true), input)
            XCTAssertTrue(link.isCollection)
            XCTAssertFalse(link.isShare)
            XCTAssertEqual(link.url.absoluteString, expected)
            XCTAssertEqual(try handoff(expected, mode: "batch"), link)
            XCTAssertNil(try handoff(expected, mode: "video"))
        }
    }

    func testRejectsInvalidAddressesAndAmbiguousIdentifiers() {
        for bad in [
            "", "file:///tmp/video.mp4", "ftp://vimeo.com/12345", "https://evil.test@vimeo.com/123",
            "https://user:pass@youtube.com/@x", "https://youtube.com:443/@x", "https://youtube.com\\@x.com/@test",
            "https://youtube.com.example.org/@X", "youtube.com/watch?v=clip0000001&%76=clip0000002",
            "youtube.com/feed/subscriptions", "youtube.com/playlist?list=RDMM", "youtube.com/@a%2fb",
            "youtube.com/@bad%", "youtube.com/@a%00", "youtube.com/@a%5cb", "youtube.com/@example/live",
            "youtube.com/c/../@foo", "youtube.com/c/%2e%2e", "youtube.com/@b\n--exec", "youtube.com/@a%0a",
            "youtube.com/playlist?list=WL&list=LL", "youtube.com/playlist?list=LL%0A",
            "studio.youtube.com/video/short/edit", "studio.youtube.com/playlist/PLAbcd0123456789/videos/more",
            "instagram.com/reel/audio", "instagram.com/direct/t/123", "instagram.com/share/reel/",
            "instagram.com//p/clip123/", "instagram.com/p/clip%2fabc/", "facebook.com/watch?v=123&v=456",
            "facebook.com/redirect?url=https://vimeo.com/12345", "facebook.com/groups/sample/posts/",
            "tiktok.com/@name/collection/foo%2Fbar-12345", "vm.tiktok.com/abc/def/", "tiktok.com/@example/live",
            "twitter.com/user/status/123/video/0", "x.com/profile", "vimeo.com/channels/test/12345",
            "vimeo.com/123/invalid", "https://youtube.com/@" + String(repeating: "x", count: 9000)
        ] {
            XCTAssertNil(SocialLink.parse(bad), bad)
            XCTAssertNil(SocialLink.parse(bad, collection: true), bad)
        }
    }

    func testHandoffDoesNotAcceptActionsOrArbitraryURLs() throws {
        for mode in ["open", "auto", "video&login=1", "batch&mode=video"] {
            XCTAssertNil(try handoff(video, mode: mode))
        }
        for suffix in ["&run=1", "&url=anything", "#run", "%00", "%0A", "%22"] {
            XCTAssertNil(try handoff(video, mode: "video", suffix: suffix))
        }
        for url in ["http://youtu.be/clip0000001", "https://localhost/video/1", "file:///tmp/clip.mp4", video + "#run"] {
            XCTAssertNil(try handoff(url, mode: "video"))
        }
    }

    func testShareResolutionOnlyRequestsValidatedShortLinks() async throws {
        let first = try XCTUnwrap(SocialLink.parse("fb.watch/test?si=ignore"))
        var requests = [String]()
        let direct = try await first.resolved { url in
            requests.append(url.absoluteString)
            if requests.count == 1 { return .redirect("https://m.facebook.com/share/r/abc123/?tracking=x") }
            return .html("<meta content='https://m.facebook.com/watch/?v=12345&amp;foo=1' property='og:url'>")
        }
        XCTAssertEqual(requests, ["https://fb.watch/test/", "https://www.facebook.com/share/r/abc123/"])
        XCTAssertEqual(direct.url.absoluteString, "https://www.facebook.com/watch/?v=12345")
        let unchanged = try await direct.resolved { _ in XCTFail("Unexpected request"); return nil }
        XCTAssertEqual(unchanged, direct)
        let instagram = try XCTUnwrap(SocialLink.parse("instagram.com/share/reel/abc123"))
        let reel = try await instagram.resolved { _ in .html(#"<link rel="canonical" href="/reel/demo123/?igsh=x">"#) }
        XCTAssertEqual(reel.url.absoluteString, "https://www.instagram.com/reel/demo123/")
        let tiktok = try XCTUnwrap(SocialLink.parse("vt.tiktok.com/abc123/"))
        let clip = try await tiktok.resolved { _ in .redirect("https://www.tiktok.com/@sample/video/12345") }
        XCTAssertEqual(clip.site, .tiktok)
        XCTAssertFalse(clip.isShare)
    }

    func testRejectsOffSiteRedirectsLoginAndLoops() async throws {
        let link = try XCTUnwrap(SocialLink.parse("facebook.com/share/r/abc123"))
        for location in ["/login", "/share/r/abc123/", "https://www.instagram.com/reel/abc123/",
                         "http://www.facebook.com/reel/12345", "//www.facebook.com.example.test/reel/12345",
                         "https://user@facebook.com/reel/12345", "https://facebook.com:8080/reel/12345",
                         "https://127.0.0.1/reel/12345", "file:///tmp/clip.mp4"] {
            var requests = 0
            do {
                _ = try await link.resolved { _ in requests += 1; return .redirect(location) }
                XCTFail("Accepted \(location)")
            } catch {
                XCTAssertEqual(requests, 1)
            }
        }
    }

    func testShareNetworkFailurePreservesPrivacyAndSuggestsRetry() async throws {
        let link = try XCTUnwrap(SocialLink.parse("fb.watch/sample/"))
        do {
            _ = try await link.resolved { url in
                throw URLError(.timedOut, userInfo: [NSURLErrorFailingURLErrorKey: url])
            }
            XCTFail("Accepted a failed share request")
        } catch {
            XCTAssertTrue(error.localizedDescription.contains("Facebook"))
            XCTAssertTrue(error.localizedDescription.contains("connection"))
            XCTAssertFalse(error.localizedDescription.contains("sample"))
        }
    }

    func testResolutionStopsAfterFourRequestsOrCancellation() async throws {
        let link = try XCTUnwrap(SocialLink.parse("vm.tiktok.com/sample/"))
        var requests = 0
        do {
            _ = try await link.resolved { _ in
                requests += 1
                return .redirect("https://vt.tiktok.com/sample\(requests)/")
            }
            XCTFail("Followed an unbounded redirect chain")
        } catch {
            XCTAssertEqual(requests, 4)
        }

        let job = Task {
            try await link.resolved { _ in
                withUnsafeCurrentTask { $0?.cancel() }
                return .redirect("https://www.tiktok.com/@sample/video/12345")
            }
        }
        do {
            _ = try await job.value
            XCTFail("Accepted a result after cancellation")
        } catch is CancellationError {}
    }

    private func handoff(_ page: String, mode: String, suffix: String = "") throws -> SocialLink? {
        let escaped = try XCTUnwrap(page.addingPercentEncoding(withAllowedCharacters: .alphanumerics))
        let envelope = try XCTUnwrap(URL(string: "cutroom://open/?mode=\(mode)&url=\(escaped)\(suffix)"))
        return SocialLink.handoff(envelope)
    }
}
