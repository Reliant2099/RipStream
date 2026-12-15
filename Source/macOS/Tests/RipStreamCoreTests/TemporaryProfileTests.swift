import XCTest
@testable import RipStreamCore

final class TemporaryProfileTests: XCTestCase {
    func testOnlyExpiredOwnedProfilesAreRemoved() throws {
        let files = FileManager.default
        let root = files.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        defer { try? files.removeItem(at: root) }
        var active: TemporaryProfile? = try TemporaryProfile(root: root)
        let folder = try XCTUnwrap(active?.folder)
        let expired = root.appendingPathComponent(UUID().uuidString)
        let other = root.appendingPathComponent("other")
        for url in [expired, other] {
            try files.createDirectory(at: url, withIntermediateDirectories: false)
            try Data("2147483647".utf8).write(to: url.appendingPathComponent("owner"))
        }
        let symlink = root.appendingPathComponent(UUID().uuidString)
        try files.createSymbolicLink(at: symlink, withDestinationURL: other)
        TemporaryProfile.removeAbandoned(in: root)
        XCTAssertTrue(files.fileExists(atPath: folder.path))
        XCTAssertTrue(files.fileExists(atPath: other.path))
        XCTAssertTrue(files.fileExists(atPath: symlink.path))
        XCTAssertFalse(files.fileExists(atPath: expired.path))
        active = nil
        XCTAssertFalse(files.fileExists(atPath: folder.path))
    }
}
