import Foundation

public enum SignInBrowser: String, CaseIterable, Sendable {
    case separate = "Separate Firefox", firefox = "Firefox", brave = "Brave", chrome = "Chrome"

    private static var support: URL {
        FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
    }

    func root(in support: URL) -> URL {
        switch self {
        case .separate: return TemporaryProfile.root
        case .firefox: return support.appendingPathComponent("Firefox/Profiles")
        case .brave: return support.appendingPathComponent("BraveSoftware/Brave-Browser")
        case .chrome: return support.appendingPathComponent("Google/Chrome")
        }
    }

    private func matches(_ profile: URL, support: URL) -> Bool {
        let parent = profile.deletingLastPathComponent()
        let name = profile.lastPathComponent
        guard MediaTools.isLocal(profile), profile.path.hasPrefix("/"), !profile.path.contains(":"),
              profile.path.rangeOfCharacter(from: .controlCharacters) == nil,
              profile.path == profile.standardizedFileURL.path,
              !name.hasPrefix("."), !name.hasPrefix("-") else { return false }
        if self == .separate {
            return name == "profile" && UUID(uuidString: parent.lastPathComponent) != nil &&
                parent.deletingLastPathComponent().path == TemporaryProfile.root.path
        }
        guard parent.path == root(in: support).path else { return false }
        return self == .firefox || name == "Default" ||
            name.range(of: #"^Profile [0-9]+\z"#, options: .regularExpression) != nil
    }

    private static func directory(_ url: URL) -> Bool {
        guard let info = try? url.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey]) else { return false }
        return info.isDirectory == true && info.isSymbolicLink == false
    }

    // Called only after the user chooses to list this browser's folders.
    // No cookie file or account metadata is opened during selection.
    public func profiles() -> [URL] { profiles(in: Self.support) }

    func profiles(in support: URL) -> [URL] {
        let folder = root(in: support)
        guard self != .separate, Self.directory(folder),
              folder.resolvingSymlinksInPath().path == root(in: support.resolvingSymlinksInPath()).path,
              let names = try? FileManager.default.contentsOfDirectory(atPath: folder.path)
        else { return [] }
        // Retain the same spelling of the approved parent throughout. File URLs
        // from enumeration can turn /var into /private/var on macOS.
        return names.map { folder.appendingPathComponent($0, isDirectory: true) }
            .filter { matches($0, support: support) && Self.directory($0) }
            .sorted { $0.lastPathComponent.localizedStandardCompare($1.lastPathComponent) == .orderedAscending }
    }

    public func accepts(_ folder: URL) -> Bool {
        matches(folder, support: Self.support)
    }

    // Only the confirmed job reaches this point. Fail closed if the directory
    // disappeared or was redirected. Never fall back to the default profile.
    static func argument(for profile: URL, support: URL = SignInBrowser.support) throws -> String {
        guard let browser = allCases.first(where: { $0.matches(profile, support: support) }),
              directory(profile), directory(profile.deletingLastPathComponent()) else { throw MediaToolFailure.denied }
        if browser != .separate {
            guard profile.deletingLastPathComponent().resolvingSymlinksInPath().path ==
                    browser.root(in: support.resolvingSymlinksInPath()).path else { throw MediaToolFailure.denied }
        }
        let firefox = browser == .firefox || browser == .separate
        let database = profile.appendingPathComponent(firefox ? "cookies.sqlite" : "Cookies")
        guard MediaTools.isRegularOutput(database) else { throw MediaToolFailure.denied }
        let name = firefox ? "firefox" : browser.rawValue.lowercased()
        return name + ":" + profile.path + (browser == .firefox ? "::none" : "")
    }
}
