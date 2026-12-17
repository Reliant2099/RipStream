import Foundation

/// A URL reconstructed from a known provider, path and identifiers. Parsing
/// a paste or a browser handoff never requests the page or loads a profile.
public struct SocialLink: Equatable, Sendable {
    public enum Site: String, Sendable {
        case youtube = "YouTube", facebook = "Facebook", instagram = "Instagram"
        case tiktok = "TikTok", x = "X", vimeo = "Vimeo"
    }

    public let site: Site
    public let url: URL
    public let isCollection: Bool
    public let isShare: Bool

    /// Windows groups profiles with channels and showcases with playlists.
    public var collectionKind: String? {
        guard isCollection else { return nil }
        switch site {
        case .youtube: return url.path == "/playlist" ? "Playlist" : "Channel"
        case .tiktok: return url.path.contains("/collection/") ? "Playlist" : "Channel"
        case .vimeo: return url.path.hasPrefix("/channels/") ? "Channel" : "Playlist"
        default: return nil
        }
    }

    // A flat channel preview may return tab references instead of entries.
    // Only revisit a known tab on the channel the user originally chose.
    func channelTab(_ name: String) -> SocialLink? {
        guard site == .youtube, isCollection, url.path != "/playlist",
              ["videos", "shorts", "streams"].contains(name) else { return nil }
        return SocialLink(.youtube, url.absoluteString + "/" + name, collection: true)
    }

    private init?(_ site: Site, _ canonical: String, collection: Bool = false, share: Bool = false) {
        guard let url = URL(string: canonical) else { return nil }
        self.site = site
        self.url = url
        isCollection = collection
        isShare = share
    }

    public static func handoff(_ input: URL) -> SocialLink? {
        // Match the full envelope produced by Browser/{Brave,Firefox}/links.js.
        // No extra fields (including instructions to download or sign in).
        let request = input.absoluteString
        guard request.utf8.count <= 16_384 else { return nil }
        let video = "cutroom://open/?mode=video&url="
        let batch = "cutroom://open/?mode=batch&url="
        let collection = request.hasPrefix(batch)
        guard collection || request.hasPrefix(video) else { return nil }
        let encoded = request.dropFirst(collection ? batch.count : video.count)
        guard !encoded.contains("&"), let page = String(encoded).removingPercentEncoding,
              page.lowercased().hasPrefix("https://"),
              page.range(of: #"[\s\p{Cc}\p{Cf}\\<>#"]"#, options: .regularExpression) == nil else { return nil }
        return parse(page, collection: collection)
    }

    /// A watch page can identify a video and a playlist. Only return the
    /// requested mode, ignoring unrelated parameters and playback state.
    public static func parse(_ input: String, collection: Bool = false) -> SocialLink? {
        guard let a = Address(input) else { return nil }
        let path = a.path, parts = a.parts
        let handle = "[A-Za-z0-9_][A-Za-z0-9_.-]*"
        let token = "[A-Za-z0-9_-]{3,180}"
        switch a.host {
        case "youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com", "studio.youtube.com",
             "youtu.be", "www.youtu.be", "youtube-nocookie.com", "www.youtube-nocookie.com":
            return youtube(a, collection: collection)
        case "tiktok.com", "m.tiktok.com", "www.tiktok.com":
            let root = "https://www.tiktok.com/"
            if collection {
                guard parts[0].matchesPath(#"@[\p{L}\p{M}\p{N}\p{Pc}.-]{1,160}"#),
                      parts[0].range(of: #"[\p{L}\p{N}_]"#, options: .regularExpression) != nil,
                      let name = Address.encode(String(parts[0].dropFirst())) else { return nil }
                let profile = root + "@" + name
                if parts.count == 1 { return SocialLink(.tiktok, profile, collection: true) }
                guard parts.count == 3, parts[1] == "collection", parts[2].matchesPath(".{1,320}-[0-9]{1,25}"),
                      let title = Address.encode(parts[2]) else { return nil }
                return SocialLink(.tiktok, profile + "/collection/" + title, collection: true)
            }
            if path.matchesPath("t/" + token) { return SocialLink(.tiktok, root + path + "/", share: true) }
            if path.matchesPath("@/video/[0-9]+") { return SocialLink(.tiktok, root + "share/video/" + parts[2]) }
            if path.matchesPath("(?:(?:@\(handle)|share)/video|embed)/[0-9]+") {
                return SocialLink(.tiktok, root + path)
            }
        case "vimeo.com", "www.vimeo.com", "player.vimeo.com":
            let player = a.host == "player.vimeo.com"
            if collection {
                let name = "[A-Za-z0-9_-][A-Za-z0-9_.-]{0,159}"
                guard !player, path.matchesPath("channels/\(name)|(?:album|showcase)/\(name)(?:/embed2?)?") else { return nil }
                return SocialLink(.vimeo, "https://vimeo.com/" + path, collection: true)
            }
            let clip = player && parts[0] == "video" ? Array(parts.dropFirst()) : parts
            guard (1...2).contains(clip.count), clip[0].matchesPath("[0-9]+") else { return nil }
            var url = "https://player.vimeo.com/video/" + clip[0]
            let validHash = "[0-9a-fA-F]{10}"
            if clip.count == 2 {
                guard clip[1].matchesPath(validHash) else { return nil }
                url += "?h=" + clip[1]
            } else if let hash = a.query["h"], hash.matchesPath(validHash) { url += "?h=" + hash }
            return SocialLink(.vimeo, url)
        default:
            guard !collection else { return nil }
            return single(a, handle: handle, token: token)
        }
        return nil
    }

    private static func youtube(_ a: Address, collection: Bool) -> SocialLink? {
        let root = "https://www.youtube.com/"
        let videoID = "[A-Za-z0-9_-]{11}"
        let channelID = "UC[A-Za-z0-9_-]{22}"
        let path = a.path, parts = a.parts
        func playlist(_ id: String?) -> SocialLink? {
            guard let id, id.matchesPath("WL|LL|(?:PL|UU|FL|UL|TL|PU|OLAK5uy_|EC|VL|HL|MPREb_)[A-Za-z0-9_-]{6,164}") else { return nil }
            return SocialLink(.youtube, root + "playlist?list=" + id, collection: true)
        }

        if a.host == "studio.youtube.com" {
            if collection {
                if path.matchesPath("channel/\(channelID)(?:/videos(?:/[a-z_-]{1,24})?)?") {
                    return SocialLink(.youtube, root + "channel/" + parts[1], collection: true)
                }
                if path.matchesPath("playlist/[A-Za-z0-9_-]+/(?:edit|videos)") { return playlist(parts[1]) }
            } else if path.matchesPath("video/\(videoID)/edit") {
                return SocialLink(.youtube, root + "watch?v=" + parts[1])
            }
            return nil
        }

        let short = a.host.hasSuffix("youtu.be")
        let regular = !short && !a.host.hasSuffix("youtube-nocookie.com")
        let embed = !short && parts.count == 2 && parts[0] == "embed"
        var id: String?
        if short { id = path }
        else if regular && path == "watch" { id = a.query["v"] }
        else if embed || (regular && parts.count == 2 && ["shorts", "v", "live"].contains(parts[0])) {
            id = parts[1]
        }
        if let id, id.matchesPath(videoID) {
            if collection { return playlist(a.query["list"]) }
            guard !embed || id != "videoseries" else { return nil }
            return SocialLink(.youtube, root + "watch?v=" + id)
        }
        guard collection, regular else { return nil }
        if path == "watch" || path == "playlist" { return playlist(a.query["list"]) }

        // A channel tab is a link to the whole channel, matching Windows.
        let handle = parts[0].hasPrefix("@")
        let length = handle ? 1 : 2
        guard parts.count == length ||
                (parts.count == length + 1 && ["videos", "shorts", "streams", "featured"].contains(parts[length])) else { return nil }
        if parts[0] == "channel", parts[1].matchesPath(channelID) {
            return SocialLink(.youtube, root + "channel/" + parts[1], collection: true)
        }
        guard handle || ["c", "user"].contains(parts[0]) else { return nil }
        let name = handle ? String(parts[0].dropFirst()) : parts[1]
        guard name.matchesPath(#"[\p{L}\p{N}\p{M}\p{Pc}\p{Pd}.\u00B7\u30FB]{1,160}"#),
              name.range(of: #"[\p{L}\p{N}]"#, options: .regularExpression) != nil,
              let escaped = Address.encode(name) else { return nil }
        return SocialLink(.youtube, root + (handle ? "@" : parts[0] + "/") + escaped, collection: true)
    }

    private static func single(_ a: Address, handle: String, token: String) -> SocialLink? {
        let path = a.path, parts = a.parts
        switch a.host {
        case "facebook.com", "www.facebook.com", "mbasic.facebook.com", "web.facebook.com", "m.facebook.com", "mobile.facebook.com":
            let root = "https://www.facebook.com/"
            let post = "(?:[0-9]+|pfbid[A-Za-z0-9]+)"
            if path.matchesPath("share/(?:(?:r|v|p)/)?" + token) {
                return SocialLink(.facebook, root + path + "/", share: true)
            }
            if path.matchesPath("reels?/[0-9]+") { return SocialLink(.facebook, root + "reel/" + parts[1]) }
            if ["watch", "watch/live", "video.php", "video/video.php", "video/embed", "photo.php"].contains(path),
               let id = a.query["v"] ?? a.query["video_id"], id.matchesPath("[0-9]+") {
                return SocialLink(.facebook, root + "watch/?v=" + id)
            }
            if ["story.php", "permalink.php"].contains(path),
               let story = a.query["story_fbid"], story.matchesPath(post) {
                var link = root + path + "?story_fbid=" + story
                if let owner = a.query["id"] {
                    guard owner.matchesPath("[0-9]+") else { return nil }
                    link += "&id=" + owner
                }
                return SocialLink(.facebook, link)
            }
            if path.matchesPath("\(handle)/videos/(?:[^/]+/)?[0-9]+"), let id = parts.last {
                return SocialLink(.facebook, root + parts[0] + "/videos/" + id + "/")
            }
            if path.matchesPath("\(handle)/posts/\(post)|groups/\(handle)/(?:posts|permalink)/\(post)") {
                return SocialLink(.facebook, root + path + "/")
            }
        case "fb.watch", "www.fb.watch":
            if path.matchesPath(token) { return SocialLink(.facebook, "https://fb.watch/" + path + "/", share: true) }
        case "instagram.com", "www.instagram.com", "m.instagram.com", "instagr.am", "www.instagr.am":
            let root = "https://www.instagram.com/"
            let kind = "(?:reels?|p|tv)"
            if path.matchesPath("share/" + kind) { return nil }
            if path.matchesPath("share/(?:\(kind)/)?" + token) {
                return SocialLink(.instagram, root + path + "/", share: true)
            }
            let index: Int
            if path.matchesPath("\(handle)/\(kind)/\(token)(?:/embed)?") { index = 1 }
            else if path.matchesPath("\(kind)/\(token)(?:/embed)?") { index = 0 }
            else { return nil }
            let type = parts[index], id = parts[index + 1]
            guard id != "audio" else { return nil }
            return SocialLink(.instagram, root + (type == "reels" ? "reel" : type) + "/" + id + "/")
        case "vm.tiktok.com", "vt.tiktok.com":
            if path.matchesPath(token) { return SocialLink(.tiktok, "https://" + a.host + "/" + path + "/", share: true) }
        case "x.com", "www.x.com", "mobile.x.com", "twitter.com", "www.twitter.com", "mobile.twitter.com", "m.twitter.com":
            if path.matchesPath("(?:(?:[A-Za-z0-9_]+|i/web)/status|statuses)/[0-9]+(?:/video/[1-9][0-9]*)?") {
                return SocialLink(.x, "https://x.com/" + path)
            }
        default: break
        }
        return nil
    }
}

/// Check the original authority and path before URL normalization can
/// discard dot segments or accept credentials, ports, and encoded delimiters.
private struct Address {
    let host: String
    let parts: [String]
    let query: [String: String]
    var path: String { parts.joined(separator: "/") }

    init?(_ input: String) {
        guard input.utf8.count <= 8192 else { return nil }
        var text = input.trimmingCharacters(in: .whitespacesAndNewlines)
        guard text.range(of: #"[\s\p{Cc}\p{Cf}\\]|%(?![A-Fa-f0-9]{2})"#, options: .regularExpression) == nil else { return nil }
        for prefix in ["https://", "http://", "//"] where text.lowercased().hasPrefix(prefix) {
            text.removeFirst(prefix.count)
            break
        }
        let address = text.prefix { $0 != "#" }.split(separator: "?", maxSplits: 1, omittingEmptySubsequences: false)
        guard let location = address.first else { return nil }
        let segments = location.split(separator: "/", omittingEmptySubsequences: false)
        guard (2...7).contains(segments.count), String(segments[0]).matchesPath("[a-zA-Z0-9.-]+") else { return nil }
        host = segments[0].lowercased()
        var decoded = [String]()
        for segment in segments.dropFirst().dropLast(segments.last == "" ? 1 : 0) {
            guard let value = String(segment).removingPercentEncoding, !value.isEmpty, value != ".", value != "..",
                  value.range(of: #"[/\\?%#\p{Cc}\p{Cf}\uFFFD]"#, options: .regularExpression) == nil else { return nil }
            decoded.append(value)
        }
        guard !decoded.isEmpty else { return nil }
        parts = decoded

        var fields = [String: String]()
        if address.count == 2 {
            for pair in address[1].split(separator: "&") {
                let field = pair.split(separator: "=", maxSplits: 1, omittingEmptySubsequences: false)
                guard let name = String(field[0]).removingPercentEncoding,
                      ["v", "list", "video_id", "id", "story_fbid", "h"].contains(name) else { continue }
                // Ambiguity invalidates this identifier only. A watch URL
                // with two list IDs can still identify exactly one video.
                if fields[name] != nil || field.count != 2 { fields[name] = "" }
                else { fields[name] = String(field[1]).removingPercentEncoding ?? "" }
            }
        }
        query = fields
    }

    static func encode(_ name: String) -> String? {
        let unreserved = CharacterSet(charactersIn: "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._~")
        return name.addingPercentEncoding(withAllowedCharacters: unreserved)
    }
}

private extension String {
    func matchesPath(_ pattern: String) -> Bool {
        range(of: "\\A(?:" + pattern + ")\\z", options: .regularExpression) != nil
    }
}
