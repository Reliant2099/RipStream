import AppKit
import SwiftUI
import XCTest
@testable import RipStream
@testable import RipStreamCore

final class LayoutTests: XCTestCase {
    @MainActor
    func testDesktopLayout() async throws {
        _ = NSApplication.shared
        let domain = "RipStreamLayout." + UUID().uuidString
        let defaults = try XCTUnwrap(UserDefaults(suiteName: domain))
        defer { defaults.removePersistentDomain(forName: domain) }
        defaults.set(URL(fileURLWithPath: "/Users/Sample/Downloads/RipStream"), forKey: "saveFolder")
        let dummy = URL(fileURLWithPath: "/dev/null")
        let workspace = Workspace(defaults: defaults, discover: {
            MediaTools(downloader: dummy, ffmpeg: dummy, ffprobe: dummy, deno: dummy)
        })
        let rect = NSRect(x: 0, y: 0, width: 726, height: 730)
        let window = NSWindow(contentRect: rect, styleMask: [.titled], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        defer { window.close() }
        window.appearance = NSAppearance(named: .darkAqua)
        let view = NSHostingView(rootView: WorkspaceView(model: workspace, checkingUpdates: false))
        window.contentView = view
        window.setContentSize(rect.size)
        view.layoutSubtreeIfNeeded()
        XCTAssertEqual(view.bounds.width, rect.width, accuracy: 1)
        XCTAssertEqual(view.bounds.height, rect.height, accuracy: 1)
        // Capture this test-only view, never the desktop or a user's real window.
        if let output = ProcessInfo.processInfo.environment["RIPSTREAM_LAYOUT_DIR"] {
            for name in ["desktop", "trim", "file", "collection"] {
                if name == "trim" {
                    workspace.setText("https://youtu.be/clip0000001")
                    workspace.trim = true
                    workspace.format = .mp3
                }
                if name == "file" {
                    workspace.loadFile(URL(fileURLWithPath: "/Users/Sample/Movies/Sample clip.mp4"))
                }
                if name == "collection" { workspace.switchPage(.collection) }
                try await Task.sleep(for: .milliseconds(300))
                view.layoutSubtreeIfNeeded()
                let bitmap = try XCTUnwrap(view.bitmapImageRepForCachingDisplay(in: view.bounds))
                view.cacheDisplay(in: view.bounds, to: bitmap)
                let png = try XCTUnwrap(bitmap.representation(using: .png, properties: [:]))
                let path = URL(fileURLWithPath: output).appendingPathComponent(name + ".png")
                try png.write(to: path)
            }
        }
    }
}
