import XCTest
@testable import RipStreamCore

final class SignInBrowserTests: XCTestCase {
    func testExplicitProfileSelectionAndNoFallback() throws {
        let files = FileManager.default
        let support = files.temporaryDirectory.appendingPathComponent(UUID().uuidString, isDirectory: true)
        defer { try? files.removeItem(at: support) }
        for browser in [SignInBrowser.firefox, .chrome, .brave] {
            let firefox = browser == .firefox
            let root = browser.root(in: support)
            let selected = root.appendingPathComponent(firefox ? "test.default" : "Profile 1", isDirectory: true)
            try files.createDirectory(at: selected, withIntermediateDirectories: true)
            try files.createDirectory(at: root.appendingPathComponent("bad::profile"), withIntermediateDirectories: true)
            try files.createSymbolicLink(at: root.appendingPathComponent("Default"), withDestinationURL: selected)
            if !firefox {
                try files.createDirectory(at: root.appendingPathComponent("Guest Profile"), withIntermediateDirectories: true)
            }
            XCTAssertEqual(browser.profiles(in: support).map(\.path), [selected.path])
            XCTAssertThrowsError(try SignInBrowser.argument(for: selected, support: support))
            let db = selected.appendingPathComponent(firefox ? "cookies.sqlite" : "Cookies")
            try Data([1]).write(to: db)
            let spec = browser.rawValue.lowercased() + ":" + selected.path + (firefox ? "::none" : "")
            XCTAssertEqual(try SignInBrowser.argument(for: selected, support: support), spec)
            XCTAssertThrowsError(try SignInBrowser.argument(for: root.appendingPathComponent("Default"), support: support))
            try files.removeItem(at: db)
            XCTAssertThrowsError(try SignInBrowser.argument(for: selected, support: support))
        }
    }
}
