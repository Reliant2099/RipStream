import Darwin
import Foundation

/// One newly-created Firefox profile per consent dialog. Both the Firefox
/// process and the approved operation retain the lease until they finish.
public final class TemporaryProfile: Sendable {
    public let folder: URL
    private let container: URL
    private static var root: URL {
        FileManager.default.temporaryDirectory.appendingPathComponent("app.cutroom.ripstream.mac", isDirectory: true)
    }

    public convenience init() throws {
        try self.init(root: Self.root)
    }

    init(root: URL) throws {
        let files = FileManager.default
        try files.createDirectory(at: root, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        guard Self.directory(root) else { throw CocoaError(.fileWriteNoPermission) }
        container = root.appendingPathComponent(UUID().uuidString, isDirectory: true)
        folder = container.appendingPathComponent("profile", isDirectory: true)
        try files.createDirectory(at: container, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        do {
            try files.createDirectory(at: folder, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
            try markOwner(browser: nil)
        } catch {
            try? files.removeItem(at: container)
            throw error
        }
    }

    deinit { try? FileManager.default.removeItem(at: container) }

    public func markOwner(browser: Int32?) throws {
        var pids = [String(getpid())]
        if let browser { pids.append(String(browser)) }
        try Data(pids.joined(separator: " ").utf8).write(to: container.appendingPathComponent("owner"), options: .atomic)
    }

    private static func directory(_ url: URL) -> Bool {
        guard let values = try? url.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey]) else { return false }
        return values.isDirectory == true && values.isSymbolicLink == false
    }

    public static func removeAbandoned() { removeAbandoned(in: root) }

    static func removeAbandoned(in root: URL) {
        let files = FileManager.default
        guard directory(root), let items = try? files.contentsOfDirectory(at: root, includingPropertiesForKeys: nil) else { return }
        for item in items where UUID(uuidString: item.lastPathComponent) != nil && directory(item) {
            let marker = item.appendingPathComponent("owner")
            guard let values = try? marker.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey]),
                  values.isRegularFile == true, values.isSymbolicLink == false, (values.fileSize ?? 0) < 32,
                  let contents = try? String(contentsOf: marker, encoding: .utf8) else { continue }
            let pids = contents.split(separator: " ")
            guard (1...2).contains(pids.count), pids.allSatisfy({ text in
                guard let pid = Int32(text), pid > 1 else { return false }
                return kill(pid, 0) != 0 && errno == ESRCH
            }) else { continue }
            try? files.removeItem(at: item)
        }
    }
}
