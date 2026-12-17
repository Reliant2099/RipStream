import CoreFoundation
import Foundation

public struct CollectionVideo: Identifiable, Sendable {
    public let id: String
    public let number: Int
    public let title: String
    public let duration: String
    public let access: String?
    public let skipReason: String?
    public var available: Bool { skipReason == nil }
    let link: SocialLink
}

public struct VideoCollection: Sendable {
    public let title: String
    /// Retain unavailable titles for review, but never pass them to the queue.
    public let rows: [CollectionVideo]
    public let videos: [CollectionVideo]
    public let duplicates: Int
    public let partial: Bool
    let approval: CollectionApproval?

    public var previewMessage: String {
        var notes = [String]()
        let unavailable = rows.count - videos.count
        if unavailable > 0 { notes.append("\(unavailable) unavailable.") }
        if duplicates > 0 { notes.append("\(duplicates) duplicate\(duplicates == 1 ? "" : "s") skipped.") }
        if partial { notes.append("Some videos may be missing. Refresh to try again.") }
        if approval != nil {
            notes.append("Start within 15 minutes. Access ends after this download.")
        } else if rows.contains(where: { $0.access == "Private" || $0.access == "Account" }) {
            notes.append("Choose Sign in & preview to check for private videos.")
        }
        return notes.isEmpty ? "Review the selected titles before downloading." : notes.joined(separator: " ")
    }

    public func destination(in folder: URL) -> URL {
        folder.appendingPathComponent(MediaTools.safeTitle(title), isDirectory: true)
    }

    public static func preview(_ link: SocialLink, tools: MediaTools, profile: URL? = nil) async throws -> VideoCollection {
        try await preview(link, profile: profile) { page in
            try await tools.preview(page, profile: profile)
        }
    }

    static func preview(_ link: SocialLink, profile: URL? = nil,
                        load: (SocialLink) async throws -> Data) async throws -> VideoCollection {
        guard link.isCollection else { throw CollectionFailure.invalidLink }
        try Task.checkCancellation()
        var index = CollectionIndex(source: link, signedIn: profile != nil)
        try index.read(await load(link))
        func supplement(_ page: SocialLink) async throws {
            try Task.checkCancellation()
            do {
                let data = try await load(page)
                try index.read(data, supplemental: true)
            } catch CollectionFailure.empty {
                index.partial = true
            } catch MediaToolFailure.unavailable {
                index.partial = true
            }
        }
        for page in index.tabs.compactMap({ link.channelTab($0) }) {
            try await supplement(page)
        }
        // The uploads playlist can include the owner's private uploads. Its
        // normal overlap with public channel tabs isn't a duplicate warning.
        if index.channel && (profile != nil || index.rows.isEmpty) {
            if let page = index.uploads {
                let duplicates = index.duplicates
                try await supplement(page)
                index.duplicates = duplicates
            } else if profile != nil {
                index.partial = true
            }
        }
        try Task.checkCancellation()
        guard !index.rows.isEmpty else { throw CollectionFailure.empty }
        return VideoCollection(title: index.title, rows: index.rows, videos: index.rows.filter(\.available),
                               duplicates: index.duplicates, partial: index.partial,
                               approval: profile.map { CollectionApproval(profile: $0) })
    }
}

enum CollectionFailure: LocalizedError {
    case invalidLink, empty, noSelection, expired, folder, index, write

    var errorDescription: String? {
        switch self {
        case .invalidLink: return "Paste a YouTube, TikTok or Vimeo collection link."
        case .empty: return "No available videos found. Check the link and account, then try again."
        case .noSelection: return "Choose at least one video."
        case .expired: return "Sign in and preview the collection again."
        case .folder: return "Choose a writable folder without a linked collection folder."
        case .index: return "The collection index is busy, damaged or inaccessible. Try again or choose another folder."
        case .write: return "File saved, but the completion record failed. Check disk space and folder permissions."
        }
    }
}

// Flat playlist entries are provider data. Never pass an arbitrary entry URL,
// playlist redirect or extractor name to another downloader process.
private struct CollectionIndex {
    typealias Row = [String: Any]
    let source: SocialLink
    let signedIn: Bool
    var title = ""
    var rows = [CollectionVideo]()
    var duplicates = 0
    var partial = false
    var seen = Set<String>()
    var channelIDs = Set<String>()
    var tabs = [String]()

    var channel: Bool { source.site == .youtube && source.url.path != "/playlist" }

    var uploads: SocialLink? {
        guard channelIDs.count == 1, let id = channelIDs.first else { return nil }
        return SocialLink.parse("https://www.youtube.com/playlist?list=UU" + id.dropFirst(2), collection: true)
    }

    mutating func read(_ data: Data, supplemental: Bool = false) throws {
        guard let root = (try? JSONSerialization.jsonObject(with: data)) as? Row,
              let entries = root["entries"] as? [Any] else { throw CollectionFailure.empty }
        if channel {
            if source.url.path.hasPrefix("/channel/") { noteChannel(source.url.lastPathComponent) }
            noteChannel(text(root, "id"))
            noteChannel(text(root, "channel_id"))
            if channelIDs.count > 1 { partial = true }
        }
        if !supplemental { title = collectionName(root) }
        if entries.isEmpty || (root["playlist_count"] as? Int ?? 0) > entries.count { partial = true }
        try add(entries, allowTabs: channel && !supplemental)
    }

    private func collectionName(_ root: Row) -> String {
        let name = text(root, "title")
        let site = source.site.rawValue
        if channel {
            let label = name.replacingOccurrences(of: #" - (Videos|Shorts|Live|Streams)$"#,
                                                  with: "", options: .regularExpression)
            return [text(root, "channel"), text(root, "uploader"), label].first { !$0.isEmpty } ?? "YouTube channel"
        }
        return [name, text(root, "id")].first { !$0.isEmpty } ?? "\(site) playlist"
    }

    private mutating func noteChannel(_ id: String) {
        if id.range(of: #"^UC[A-Za-z0-9_-]{22}$"#, options: .regularExpression) != nil {
            channelIDs.insert(id)
        }
    }

    private mutating func add(_ entries: [Any], allowTabs: Bool) throws {
        for item in entries {
            try Task.checkCancellation()
            guard let row = item as? Row else { partial = true; continue }
            if allowTabs, let tab = row["entries"] as? [Any] {
                noteChannel(text(row, "channel_id"))
                try add(tab, allowTabs: false)
                continue
            }
            if allowTabs, let url = URL(string: text(row, "url")),
               source.channelTab(url.lastPathComponent) != nil,
               let channel = SocialLink.parse(url.absoluteString, collection: true),
               channel == source || (channel.site == .youtube && channelIDs.contains(channel.url.lastPathComponent)) {
                if !tabs.contains(url.lastPathComponent) { tabs.append(url.lastPathComponent) }
                continue
            }
            guard let video = video(row) else { partial = true; continue }
            if seen.insert(video.id).inserted { rows.append(video) }
            else { duplicates += 1 }
        }
    }

    private func video(_ row: Row) -> CollectionVideo? {
        var title = text(row, "title")
        let access = text(row, "availability")
        let placeholder = title.lowercased() == "[private video]"
        let live = text(row, "live_status")
        let label: String?
        if placeholder || access == "private" { label = "Private" }
        else if access == "needs_auth" { label = "Account" }
        else if access == "unlisted" { label = "Unlisted" }
        else { label = nil }
        let reason: String?
        if live == "is_live" || row["is_live"] as? Bool == true {
            reason = "Live now. Try again after the recording is available."
        } else if live == "is_upcoming" {
            reason = "This recording has not premiered yet."
        } else if live == "post_live" {
            reason = "The stream ended and the recording is still processing."
        } else if ["premium_only", "subscriber_only"].contains(access) {
            reason = "Premium and subscriber-only videos are skipped."
        } else if ["[deleted video]", "[unavailable video]"].contains(title.lowercased()) {
            reason = "This video was deleted or is unavailable."
        } else if !signedIn && (label == "Private" || label == "Account") {
            reason = "Choose Sign in & preview with an account that has access."
        } else {
            reason = nil
        }

        var id = text(row, "id")
        let address = text(row, "url")
        let link: SocialLink
        // Vimeo also emits channel-relative permalinks. Match the exact
        // previewed collection and rebuild its player's single-video URL.
        let inChannel = source.site == .vimeo && source.url.path.hasPrefix("/channels/")
            && address == source.url.absoluteString + "/" + id
        if !address.isEmpty && address != id && !inChannel {
            guard let parsed = SocialLink.parse(address), parsed.site == source.site, !parsed.isShare else { return nil }
            let actual: String
            if source.site == .youtube {
                let query = URLComponents(url: parsed.url, resolvingAgainstBaseURL: false)?.queryItems
                actual = query?.first { $0.name == "v" }?.value ?? ""
            } else {
                guard parsed.url.path.contains("/video/") || parsed.url.path.hasPrefix("/embed/") else { return nil }
                actual = parsed.url.lastPathComponent
            }
            guard id.isEmpty || id == actual else { return nil }
            id = actual
            link = parsed
        } else {
            let prefix: String
            switch source.site {
            case .youtube: prefix = "https://www.youtube.com/watch?v="
            case .vimeo: prefix = "https://vimeo.com/"
            case .tiktok: prefix = "https://www.tiktok.com/share/video/"
            default: return nil
            }
            guard let parsed = SocialLink.parse(prefix + id) else { return nil }
            link = parsed
        }
        let pattern = source.site == .youtube ? #"^[A-Za-z0-9_-]{11}$"# : #"^[0-9]{1,30}$"#
        guard id.range(of: pattern, options: .regularExpression) != nil else { return nil }
        if title.isEmpty || (placeholder && signedIn) { title = "\(source.site.rawValue) \(id)" }
        return CollectionVideo(id: id, number: rows.count + 1, title: title, duration: duration(row),
                               access: label, skipReason: reason, link: link)
    }

    private func text(_ row: Row, _ key: String) -> String {
        if let number = row[key] as? NSNumber, CFGetTypeID(number) != CFBooleanGetTypeID() {
            return number.stringValue
        }
        guard let raw = row[key] as? String, raw != "NA" else { return "" }
        return raw.split(whereSeparator: { $0.isWhitespace }).joined(separator: " ")
    }

    private func duration(_ row: Row) -> String {
        guard let value = Double(text(row, "duration")), value > 0, value < 100_000_000 else { return "—" }
        let seconds = Int(value.rounded())
        if seconds >= 3600 {
            return String(format: "%d:%02d:%02d", seconds / 3600, seconds / 60 % 60, seconds % 60)
        }
        return String(format: "%d:%02d", seconds / 60, seconds % 60)
    }
}
