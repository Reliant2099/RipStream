import Foundation
import XCTest
@testable import RipStreamCore

final class MediaToolsTests: XCTestCase {
    private let files = FileManager.default
    private let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
    private var destination: URL { folder.appendingPathComponent("Saved clips") }

    override func setUpWithError() throws {
        try files.createDirectory(at: destination, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        try files.removeItem(at: folder)
    }

    private func tool(_ name: String, _ body: String) throws -> URL {
        let url = folder.appendingPathComponent(name)
        try ("#!/bin/sh\nset -eu\n" + body + "\n").write(to: url, atomically: true, encoding: .utf8)
        try files.setAttributes([.posixPermissions: 0o700], ofItemAtPath: url.path)
        return url
    }

    private func syntheticTools(download: String) throws -> MediaTools {
        let retriever = try tool("test provider", download)
        let converter = try tool("test encoder", """
            for arg in "$@"; do last=$arg; done
            printf 'out_time_us=2000000\\n'
            printf 'synthetic output' > "$last"
            """)
        let probe = try tool("test probe", """
            echo '{"streams":[{"codec_type":"video","codec_name":"h264"},{"codec_type":"audio","codec_name":"aac"}],"format":{"duration":"5.0"}}'
            """)
        return MediaTools(downloader: retriever, ffmpeg: converter, ffprobe: probe, deno: nil)
    }

    func testInstallerRejectsCorruptAndLinkedFiles() throws {
        let payload = folder.appendingPathComponent("payload")
        let link = folder.appendingPathComponent("alias")
        try Data("abc".utf8).write(to: payload)
        try files.createSymbolicLink(at: link, withDestinationURL: payload)
        let digest = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"
        try ToolInstaller.verify(payload, name: "fixture", digest: digest, size: 3)
        XCTAssertThrowsError(try ToolInstaller.verify(payload, name: "fixture", digest: digest, size: 10))
        XCTAssertThrowsError(try ToolInstaller.verify(link, name: "fixture", digest: digest))
        try Data("ABC".utf8).write(to: payload)
        XCTAssertThrowsError(try ToolInstaller.verify(payload, name: "fixture", digest: digest))
        XCTAssertFalse(MediaTools.discover(in: folder, system: false).canDownload)
    }

    func testNamesAndQuality() throws {
        XCTAssertEqual(MediaTools.safeTitle("../../Safe:title"), "Safe title")
        XCTAssertEqual(MediaTools.safeTitle(" .. /\n\t\\:?*<>|\" "), "Untitled")
        XCTAssertEqual(MediaTools.safeTitle("Con.txt"), "_Con.txt")
        XCTAssertLessThanOrEqual(MediaTools.safeTitle(String(repeating: "🎵", count: 200)).utf8.count, 200)
        XCTAssertThrowsError(try ExportOptions(kind: .mp3, quality: 1080).validate())
        XCTAssertThrowsError(try ExportOptions(kind: .mp4, quality: 320).validate())
        XCTAssertThrowsError(try ExportOptions(kind: .mp4, start: .nan).validate())
        XCTAssertThrowsError(try ExportOptions(kind: .mp4, start: 2, end: 1).validate())
        XCTAssertThrowsError(try ExportOptions(kind: .bestVideo, end: 2).validate())
    }

    func testProviderRestrictionsAndExplicitProfile() throws {
        let tools = try syntheticTools(download: "exit 1")
        for (address, extractor) in [
            ("https://youtu.be/clip0000001", "youtube"),
            ("https://www.facebook.com/reel/123456789/", "facebook,facebook:reel"),
            ("https://www.instagram.com/reel/clip0000001/", "instagram"),
            ("https://www.tiktok.com/@sample/video/7312345678901234567", "tiktok"),
            ("https://x.com/sample/status/1812345678901234567", "twitter"),
            ("https://vimeo.com/123456789", "vimeo")
        ] {
            let link = try XCTUnwrap(SocialLink.parse(address))
            let arguments = try tools.providerArguments(link, profile: nil)
            XCTAssertTrue(arguments.contains(extractor))
            for flag in ["--ignore-config", "--no-cache-dir", "--no-plugin-dirs", "--no-remote-components",
                         "--no-cookies", "--no-cookies-from-browser"] {
                XCTAssertTrue(arguments.contains(flag))
            }
            XCTAssertFalse(arguments.contains("--cookies-from-browser"))
        }
        let link = try XCTUnwrap(SocialLink.parse("https://youtu.be/clip0000001"))
        XCTAssertThrowsError(try tools.providerArguments(link, profile: destination))
        try Data([1]).write(to: destination.appendingPathComponent("cookies.sqlite"))
        XCTAssertThrowsError(try tools.providerArguments(link, profile: destination))
        let lease = try TemporaryProfile()
        defer { withExtendedLifetime(lease) {} }
        try Data([1]).write(to: lease.folder.appendingPathComponent("cookies.sqlite"))
        let signed = try tools.providerArguments(link, profile: lease.folder)
        XCTAssertEqual(Array(signed.suffix(2)), ["--cookies-from-browser", "firefox:" + lease.folder.path])
    }

    func testPreviewNeverRequestsMedia() async throws {
        let tools = try syntheticTools(download: """
            case "$*" in
                *--yes-playlist*--flat-playlist*--simulate*--dump-single-json*) echo '{"entries":[]}' ;;
                *) exit 1 ;;
            esac
            """)
        let playlist = try XCTUnwrap(SocialLink.parse("https://www.youtube.com/playlist?list=PL0123456789abcdefghijkl",
                                                      collection: true))
        let result = try await tools.preview(playlist)
        XCTAssertEqual(String(decoding: result, as: UTF8.self), "{\"entries\":[]}\n")
        XCTAssertTrue(try files.contentsOfDirectory(atPath: destination.path).isEmpty)
    }

    func testDownloadUsesCanonicalURLAndKeepsExistingFile() async throws {
        let tools = try syntheticTools(download: """
            case "$*" in
                *--no-playlist*"--playlist-items 1"*"-- https://www.youtube.com/watch?v=clip0000001") ;;
                *) exit 1 ;;
            esac
            printf 'input' > source.mp4
            echo 'TRANSFER 100.0%'
            echo 'TITLE "../../Safe:title"'
            """)
        let link = try XCTUnwrap(SocialLink.parse("https://youtu.be/clip0000001?si=drop"))
        let existing = destination.appendingPathComponent("Safe title.mp4")
        try Data([9]).write(to: existing)
        let target = try await tools.save(.link(link), in: destination, options: ExportOptions(kind: .mp4)) { _ in }
        XCTAssertEqual(target.lastPathComponent, "Safe title (2).mp4")
        XCTAssertEqual(try Data(contentsOf: existing), Data([9]))
        XCTAssertEqual(try String(contentsOf: target, encoding: .utf8), "synthetic output")
        XCTAssertEqual(try files.contentsOfDirectory(atPath: destination.path).count, 2)
    }

    func testAdaptiveStreamProgress() {
        for (line, expected) in [
            ("TRANSFER  9.9% none opus", "Downloading audio from YouTube · 9%"),
            ("TRANSFER 100.0% vp9 none", "Downloading video from YouTube · 100%"),
            ("TRANSFER 25.4% avc1 aac", "Downloading video and audio from YouTube · 25%"),
            ("NAME \"Test / video\"", "Downloading “Test video”")
        ] {
            XCTAssertEqual(MediaTools.transferMessage(line, site: "YouTube"), expected)
        }
        for line in ["TRANSFER 102%", "TRANSFER nan%", "TRANSFER 1.2", "error from remote site", "NAME {"] {
            XCTAssertNil(MediaTools.transferMessage(line, site: "YouTube"))
        }
    }

    func testBatchQualitySelectionAndPrivateTitle() async throws {
        let tools = try syntheticTools(download: """
            case "$*" in
                *"-f bv*+ba/b/bv -S res,fps,hdr:12,quality,channels,abr,asr"*) ;;
                *) exit 1 ;;
            esac
            printf 'input' > source.mp4
            echo 'TITLE "Field notes"'
            """)
        let link = try XCTUnwrap(SocialLink.parse("https://youtu.be/clip0000001"))
        let output = try await tools.save(.link(link), in: destination, name: "YouTube clip0000001",
                                          options: ExportOptions(kind: .bestVideo)) { _ in }
        XCTAssertEqual(output.lastPathComponent, "Field notes.mp4")
    }

    func testProviderErrorsAndUnexpectedFilesPublishNothing() async throws {
        let link = try XCTUnwrap(SocialLink.parse("https://youtu.be/clip0000001"))
        for (script, failure) in [
            ("echo 'HTTP 429: sensitive data' >&2; exit 1", MediaToolFailure.rateLimited),
            ("echo 'private video' >&2; exit 1", .signIn),
            ("echo 'Instagram sent an empty media response' >&2; exit 1", .signIn),
            ("echo 'this recording is DRM-protected' >&2; exit 1", .protected),
            ("echo 'premieres tomorrow' >&2; exit 1", .upcoming),
            ("echo 'failed to resolve' >&2; exit 1", .network),
            ("echo 'disk full' >&2; exit 1", .noSpace),
            ("echo 'unfinished' > source.mp4.part", .unavailable),
            ("/bin/ln -s /dev/null source.mp4; echo 'TITLE \"Bad\"'", .unavailable)
        ] {
            let tools = try syntheticTools(download: script)
            do {
                _ = try await tools.save(.link(link), in: destination, options: ExportOptions(kind: .mp4)) { _ in }
                XCTFail("Unexpected success")
            } catch {
                XCTAssertEqual(error as? MediaToolFailure, failure)
            }
            XCTAssertTrue(try files.contentsOfDirectory(atPath: destination.path).isEmpty)
        }
    }

    func testCancelDuringSilentDownload() async throws {
        let tools = try syntheticTools(download: "echo partial > source.mp4.part; exec /bin/sleep 5")
        let link = try XCTUnwrap(SocialLink.parse("https://youtu.be/clip0000001"))
        let folder = destination
        let task = Task {
            try await tools.save(.link(link), in: folder, options: ExportOptions(kind: .mp4)) { _ in }
        }
        for _ in 0..<100 {
            if try files.subpathsOfDirectory(atPath: folder.path).contains(where: { $0.hasSuffix(".part") }) { break }
            try await Task.sleep(for: .milliseconds(20))
        }
        task.cancel()
        do {
            _ = try await task.value
            XCTFail("Cancelled download completed")
        } catch is CancellationError {}
        XCTAssertTrue(try files.contentsOfDirectory(atPath: folder.path).isEmpty)
    }

    func testRealFFmpegOnBundledSyntheticClipWhenInstalled() async throws {
        let tools: MediaTools
        if ProcessInfo.processInfo.environment["RIPSTREAM_REQUIRE_MEDIA_TOOLS"] == "1" {
            try await ToolInstaller.install(in: folder) { print($0) }
            tools = MediaTools.discover(in: folder, system: false)
            XCTAssertTrue(tools.canDownload && tools.hasDeno, "The Mac runner must discover all four media tools.")
            let downloader = try XCTUnwrap(tools.downloader)
            let video = try XCTUnwrap(SocialLink.parse("https://youtu.be/clip0000001"))
            let arguments = try tools.providerArguments(video, profile: nil)
            let available = try await MediaProcess.run(downloader, arguments + ["--list-extractors"], in: folder)
            XCTAssertEqual(available.status, 0)
            XCTAssertTrue(String(decoding: available.output, as: UTF8.self).lowercased().contains("youtube"))
        } else {
            tools = MediaTools.discover()
        }
        guard tools.canConvert else { throw XCTSkip("Install FFmpeg and ffprobe for the codec check.") }
        var root = URL(fileURLWithPath: #filePath)
        for _ in 0..<5 { root.deleteLastPathComponent() }
        let clip = root.appendingPathComponent("Source/Manual/sample.mp4")
        let original = try Data(contentsOf: clip)
        let sample = folder.appendingPathComponent("sample.mp4")
        try files.copyItem(at: clip, to: sample)
        let provider: URL
        if let downloader = tools.downloader {
            // Replace only the remote response. Use the actual downloader, format
            // selection, progress, file handoff, trim, conversion and verification.
            // File input is restricted to this generated, offline test fixture.
            let metadata = [
                "id": "clip0000001", "title": "Synthetic sample", "url": sample.absoluteString,
                "ext": "mp4", "protocol": "file", "format_id": "1", "acodec": "aac", "vcodec": "h264",
                "extractor": "youtube", "extractor_key": "Youtube",
                "webpage_url": "https://www.youtube.com/watch?v=clip0000001"
            ]
            try JSONEncoder().encode(metadata).write(to: folder.appendingPathComponent("recording.json"))
            try files.createSymbolicLink(at: folder.appendingPathComponent("downloader"), withDestinationURL: downloader)
            provider = try tool("offline-provider", """
                exec /bin/bash -c '
                    set -eu
                    [[ "$#" -gt 2 && "${!#}" == "https://www.youtube.com/watch?v=clip0000001" ]]
                    exec "$0/downloader" "${@:1:$#-2}" --enable-file-urls --load-info-json "$0/recording.json"
                ' "${0%/*}" "$@"
                """)
        } else {
            provider = try tool("offline-provider", """
                /bin/cp "${0%/*}/sample.mp4" source.mp4
                echo 'TITLE "Synthetic sample"'
                """)
        }
        let offline = MediaTools(downloader: provider, ffmpeg: tools.ffmpeg, ffprobe: tools.ffprobe, deno: tools.deno)
        let link = try XCTUnwrap(SocialLink.parse("https://youtu.be/clip0000001"))
        let saved = try await offline.save(.link(link), in: destination,
                                           options: ExportOptions(kind: .mp4, quality: 1080, start: 1, end: 4)) { _ in }
        XCTAssertEqual(saved.lastPathComponent, "Synthetic sample.mp4")
        let probe = try XCTUnwrap(tools.ffprobe)
        let result = try await MediaProcess.run(probe, ["-v", "error", "-show_entries", "format=duration",
                                                        "-of", "csv=p=0", saved.path], in: folder)
        let value = String(decoding: result.output, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
        XCTAssertEqual(try XCTUnwrap(Double(value)), 3, accuracy: 0.15)
        for options in [ExportOptions(kind: .mp4, quality: 720, start: 1, end: 4),
                        ExportOptions(kind: .mp3, quality: 192), ExportOptions(kind: .bestVideo),
                        ExportOptions(kind: .bestAudio)] {
            let output = try await tools.save(.file(clip), in: destination, options: options) { _ in }
            XCTAssertGreaterThan(try Data(contentsOf: output).count, 32)
        }
        XCTAssertEqual(try Data(contentsOf: clip), original)
        try await checkQuality(tools, clip: clip, trimmed: saved)
    }

    private func checkQuality(_ tools: MediaTools, clip: URL, trimmed: URL) async throws {
        let probe = try XCTUnwrap(tools.ffprobe)
        func metadata(_ file: URL) async throws -> Set<String> {
            let result = try await MediaProcess.run(probe, [
                "-v", "error", "-show_entries", "stream=codec_name,width,height,bit_rate,channels,sample_rate,pix_fmt",
                "-of", "default=noprint_wrappers=1", "-i", file.path
            ], in: folder)
            XCTAssertEqual(result.status, 0)
            return Set(String(decoding: result.output, as: UTF8.self).components(separatedBy: .newlines))
        }
        // The sample is a 640×360 video with mono audio. An HD choice must
        // preserve its dimensions while converting to 48 kHz stereo.
        let small = try await metadata(trimmed)
        XCTAssertTrue(small.isSuperset(of: ["codec_name=h264", "codec_name=aac", "width=640", "height=360",
                                           "pix_fmt=yuv420p", "channels=2", "sample_rate=48000"]))
        let audio = try await tools.save(.file(clip), in: destination,
                                         options: ExportOptions(kind: .mp3, quality: 256, start: 1.125, end: 2.875)) { _ in }
        let music = try await metadata(audio)
        XCTAssertTrue(music.isSuperset(of: ["codec_name=mp3", "bit_rate=256000", "channels=2", "sample_rate=48000"]))
        XCTAssertFalse(music.contains("codec_name=h264"))

        let ffmpeg = try XCTUnwrap(tools.ffmpeg)
        let portrait = folder.appendingPathComponent("Silent portrait 🎵.mp4")
        let created = try await MediaProcess.run(ffmpeg, [
            "-v", "error", "-nostdin", "-n", "-i", clip.path, "-an", "-frames:v", "4",
            "-vf", "transpose=clock,scale=900:1600", "-c:v", "libx264", portrait.path
        ], in: folder)
        XCTAssertEqual(created.status, 0)
        let video = try await tools.save(.file(portrait), in: destination, options: ExportOptions(kind: .mp4, quality: 720)) { _ in }
        let tall = try await metadata(video)
        XCTAssertTrue(tall.isSuperset(of: ["width=720", "height=1280", "codec_name=h264"]))
        XCTAssertFalse(tall.contains("codec_name=aac"))
        do {
            _ = try await tools.save(.file(portrait), in: destination, options: ExportOptions(kind: .mp3)) { _ in }
            XCTFail("Silent recording produced audio")
        } catch MediaToolFailure.noAudio {}
    }
}
