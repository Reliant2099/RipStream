import AppKit
import RipStreamCore
import SwiftUI

@main
@MainActor
struct RipStreamApp: App {
    @StateObject private var workspace = Workspace()
    @NSApplicationDelegateAdaptor(QuitHandler.self) private var quitHandler

    init() {
        TemporaryProfile.removeAbandoned()
    }

    var body: some Scene {
        Window("RipStream", id: "converter") {
            WorkspaceView(model: workspace)
                .onAppear { quitHandler.workspace = workspace }
        }
        .defaultSize(width: 726, height: 730)
        .windowResizability(.contentMinSize)
        .commands {
            CommandGroup(after: .appInfo) {
                Link("View Mac downloads…", destination: MacUpdates.releases)
            }
            CommandGroup(after: .newItem) {
                Button("Open File…", action: workspace.chooseFile).keyboardShortcut("o")
                    .disabled(workspace.busy || workspace.dialog != nil)
                Button("Focus Link", action: workspace.focusLink).keyboardShortcut("l")
                    .disabled(workspace.busy || workspace.dialog != nil)
                Button("Channels & Playlists") { workspace.switchPage(.collection) }
                    .disabled(workspace.busy || workspace.dialog != nil)
            }
        }
    }
}

// willTerminate is too late to wait for child processes and staged files.
@MainActor
final class QuitHandler: NSObject, NSApplicationDelegate {
    weak var workspace: Workspace?

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard let workspace else { return .terminateNow }
        workspace.close()
        guard workspace.busy else { return .terminateNow }
        Task {
            await workspace.waitForJob()
            sender.reply(toApplicationShouldTerminate: true)
        }
        return .terminateLater
    }
}
