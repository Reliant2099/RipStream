import XCTest
import RipStreamCore

final class MacUpdatesTests: XCTestCase {
    private func result(schema: String = "1", build: String = "3", version: String = "0.3.0",
                        tag: String = "macos-0.3.0") -> MacUpdates.Status {
        let json = #"{"schema":\#(schema),"macos":{"build":\#(build),"version":"\#(version)","tag":"\#(tag)"}}"#
        return MacUpdates.status(for: Data(json.utf8), installed: 2)
    }

    func testOnlyHigherNumericBuildPrompts() {
        let page = URL(string: "https://github.com/Reliant2099/RipStream/releases/tag/macos-0.3.0")!
        XCTAssertEqual(result(), .available(version: "0.3.0", page: page))
        XCTAssertEqual(result(build: "2147483647"), .available(version: "0.3.0", page: page))
        XCTAssertEqual(result(build: "2", version: "99.9"), .current)
        XCTAssertEqual(result(build: "1"), .current)
    }

    func testMissingOrNullPlatform() {
        for json in [#"{"schema":1,"android":{"build":99}}"#, #"{"schema":1,"macos":null}"#] {
            XCTAssertEqual(MacUpdates.status(for: Data(json.utf8), installed: 2), .unpublished)
        }
    }

    func testMalformedResponses() {
        XCTAssertEqual(MacUpdates.status(for: nil, installed: 2), .failed)
        for json in ["<html>", "{}", "[]", #"{"schema":1,"macos":{}}"#,
                     #"{"schema":1,"macos":false}"#,
                     #"{"schema":1}"# + String(repeating: " ", count: 16384)] {
            XCTAssertEqual(MacUpdates.status(for: Data(json.utf8), installed: 2), .failed)
        }
        for invalid in ["true", "null", "1.0", "1e0", #""1""#, "2"] {
            XCTAssertEqual(result(schema: invalid), .failed, invalid)
        }
        for invalid in ["true", "false", "null", "3.0", "3e0", #""3""#, "0", "-1", "2147483648"] {
            XCTAssertEqual(result(build: invalid), .failed, invalid)
        }
    }

    func testUnsafeDisplayAndPathValues() {
        for invalid in ["1", "12345.0", "1.2.3.4.5", "1.2-beta", "１.２", "1.2\\n"] {
            XCTAssertEqual(result(version: invalid), .failed, invalid)
        }
        for invalid in ["windows-1", "macos-a", "macos-1..2", "macos-1.", "macos-1/other",
                        "macos-1%2f", "macos-1?x", "macos-1#x", "macos-1\\n", "https://example.test",
                        "macos-" + String(repeating: "1", count: 64)] {
            XCTAssertEqual(result(tag: invalid), .failed, invalid)
        }
    }

    func testThrottleCountsAttemptsIncludingFailuresAndAllowsManualRetry() {
        let now = Date(timeIntervalSince1970: 100000)
        XCTAssertTrue(MacUpdates.shouldCheck(lastAttempt: nil, now: now, manual: false))
        XCTAssertFalse(MacUpdates.shouldCheck(lastAttempt: now, now: now.addingTimeInterval(86399), manual: false))
        XCTAssertTrue(MacUpdates.shouldCheck(lastAttempt: now, now: now.addingTimeInterval(86400), manual: false))
        XCTAssertTrue(MacUpdates.shouldCheck(lastAttempt: now, now: now, manual: true))
        XCTAssertTrue(MacUpdates.shouldCheck(lastAttempt: now.addingTimeInterval(1), now: now, manual: false))
    }
}
