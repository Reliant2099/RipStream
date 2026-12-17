import XCTest
@testable import RipStreamCore

final class ClipRangeTests: XCTestCase {
    func testTimeFormats() throws {
        let range = try ClipRange(start: " 1:02.5 ", end: "1:00:05")
        XCTAssertEqual(range.start, 62.5)
        XCTAssertEqual(range.end, 3605)
        XCTAssertEqual(try ClipRange(start: "", end: "65").start, 0)
        XCTAssertNil(try ClipRange(start: "1", end: "  ").end)
        XCTAssertEqual(try ClipRange(start: "00:01.125", end: "150:59.999").start, 1.125)
        XCTAssertEqual(try ClipRange(start: "9999999", end: "").start, 9_999_999)
    }

    func testBadTimes() {
        for start in ["1:60", "-1", "nan", "1:2:3:4", "1:2:", "1.2:03", "1e10", "6..0", "0:60:02",
                      "0.1234", "10000000", "2777:46:40", "00000000", "1: 1", "1::1", "1:20,5", ".123", "0."] {
            XCTAssertThrowsError(try ClipRange(start: start, end: ""))
        }
        XCTAssertThrowsError(try ClipRange(start: "1:00", end: "60"))
        XCTAssertThrowsError(try ClipRange(start: "8", end: "3"))
    }
}
