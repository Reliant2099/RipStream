import Foundation

extension MediaTools {
    // Shared policy for previews and individual downloads. Keep the generic
    // extractor disabled, including for links returned by a provider.
    func providerArguments(_ link: SocialLink, profile: URL?) throws -> [String] {
        let extractors: String
        switch (link.site, link.isCollection) {
        case (.youtube, true): extractors = "youtube:tab,youtube:playlist,youtube"
        case (.vimeo, true): extractors = "vimeo:album,vimeo:channel,vimeo"
        case (.tiktok, true): extractors = "tiktok:collection,tiktok:user,tiktok"
        case (.facebook, false): extractors = "facebook,facebook:reel"
        case (.x, false): extractors = "twitter"
        case (_, false): extractors = link.site.rawValue.lowercased()
        default: throw MediaToolFailure.unavailable
        }
        var args = [
            "--ignore-config", "--no-plugin-dirs", "--no-cache-dir", "--no-remote-components",
            "--use-extractors", extractors, "--encoding", "utf-8", "--color", "never",
            "--socket-timeout", "20", "--retries", "2", "--extractor-retries", "2",
            "--no-js-runtimes", "--no-cookies", "--no-cookies-from-browser"
        ]
        if let ffmpeg { args += ["--ffmpeg-location", ffmpeg.path] }
        if let deno { args += ["--js-runtimes", "deno:" + deno.path] }
        if let profile {
            // Never allow an omitted path, a profile name or container syntax
            // to fall back to a user's regular browser.
            guard Self.isLocal(profile), profile.path.hasPrefix("/"), !profile.path.contains(":"),
                  !profile.path.contains("\n"),
                  let attributes = try? profile.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey]),
                  attributes.isDirectory == true, attributes.isSymbolicLink == false,
                  Self.isRegularOutput(profile.appendingPathComponent("cookies.sqlite"))
            else { throw MediaToolFailure.denied }
            args += ["--cookies-from-browser", "firefox:" + profile.path]
        }
        return args
    }

    public func preview(_ link: SocialLink, profile: URL? = nil) async throws -> Data {
        try Task.checkCancellation()
        guard link.isCollection else { throw MediaToolFailure.unavailable }
        guard let downloader else { throw MediaToolFailure.missingTools }
        let directory = try Self.staging(in: FileManager.default.temporaryDirectory)
        defer { try? FileManager.default.removeItem(at: directory) }
        var args = try providerArguments(link, profile: profile)
        args += ["--yes-playlist", "--flat-playlist", "--simulate", "--dump-single-json",
                 "--", link.url.absoluteString]
        let result = try await MediaProcess.run(downloader, args, in: directory, outputLimit: 64 * 1024 * 1024)
        try result.checkDownload(signedIn: profile != nil)
        return result.output
    }

    func download(_ original: SocialLink, options: ExportOptions, profile: URL?, directory: URL,
                  progress: @escaping @Sendable (String) -> Void) async throws -> (URL, String) {
        guard !original.isCollection else { throw MediaToolFailure.unavailable }
        guard let downloader else { throw MediaToolFailure.missingTools }
        try Task.checkCancellation()
        let site = original.site.rawValue
        progress("Loading video details from \(site)…")
        let link = try await original.resolved()
        guard !link.isCollection, !link.isShare, link.site == original.site else {
            throw MediaToolFailure.unavailable
        }
        var args = try providerArguments(link, profile: profile)
        args += [
            "--no-playlist", "--playlist-items", "1", "--no-overwrites", "--no-simulate",
            "--quiet", "--progress", "--newline", "--progress-delta", "0.4",
            "--progress-template", "download:TRANSFER %(progress._percent_str)s",
            "--print", "after_move:TITLE %(title)j", "--fragment-retries", "2",
            "--abort-on-unavailable-fragments", "--merge-output-format", "mkv",
            "--match-filters", "!is_live & live_status!=?is_live & live_status!=?is_upcoming & live_status!=?post_live",
            "-o", "source.%(ext)s", "-f", options.kind.audioOnly ? "ba/b" : "bv*+ba/b/bv"
        ]
        if link.site == .vimeo { args.append("--check-formats") }
        if options.kind == .mp4 {
            let resolution = options.quality == 0 ? "res" : "res:\(options.quality)"
            args += ["-S", resolution + ",hdr:sdr"]
        }
        var address = link.url.absoluteString
        if link.site == .vimeo, profile != nil {
            // Account access uses Vimeo's own video page, including any
            // validated hash from the original unlisted player URL.
            address = address.replacingOccurrences(of: "https://player.vimeo.com/video/", with: "https://vimeo.com/")
                .replacingOccurrences(of: "?h=", with: "/")
        }
        args += ["--", address]
        let result = try await MediaProcess.run(downloader, args, in: directory) { line in
            guard line.hasPrefix("TRANSFER "),
                  let percent = Double(String(line.dropFirst(9)).trimmingCharacters(in: CharacterSet(charactersIn: " %\r"))),
                  (0...100).contains(percent) else { return }
            progress("Downloading from \(site) · \(Int(percent))%")
        }
        try result.checkDownload(signedIn: profile != nil)
        let lines = String(decoding: result.output, as: UTF8.self).split(whereSeparator: \.isNewline)
        let final = lines.last { $0.hasPrefix("TITLE ") }
        let title = final.flatMap { try? JSONDecoder().decode(String.self, from: Data($0.dropFirst(6).utf8)) }

        // The provider controls the title and extension. Ignore reported paths,
        // and accept a single completed, regular file inside our private stage.
        let files = try FileManager.default.contentsOfDirectory(at: directory, includingPropertiesForKeys: nil)
            .filter { $0.lastPathComponent.hasPrefix("source.") }
        guard final != nil, files.count == 1, let file = files.first,
              file.lastPathComponent.range(of: #"^source\.[A-Za-z0-9]{2,8}\z"#, options: .regularExpression) != nil
        else { throw MediaToolFailure.unavailable }
        guard Self.isRegularOutput(file) else { throw MediaToolFailure.unavailable }
        return (file, title ?? "\(site) video")
    }
}
