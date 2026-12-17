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
            CommandGroup(replacing: .help) {
                Button("RipStream Help") { workspace.dialog = .help }
                    .keyboardShortcut(KeyEquivalent(Character(UnicodeScalar(NSF1FunctionKey)!)), modifiers: [])
                    .disabled(workspace.dialog != nil)
                Button("Media tools…") { workspace.dialog = .tools }
                    .disabled(workspace.busy || workspace.dialog != nil)
                if let manual = Bundle.main.url(forResource: "RipStream User Manual", withExtension: "html") {
                    Button("User manual") { NSWorkspace.shared.open(manual) }
                }
                if let pdf = Bundle.main.url(forResource: "RipStream User Manual", withExtension: "pdf") {
                    Button("User manual (PDF)") { NSWorkspace.shared.open(pdf) }
                }
                if let sample = Bundle.main.url(forResource: "Sample clip", withExtension: "mp4") {
                    Button("Open sample clip") { workspace.loadFile(sample) }
                        .disabled(workspace.busy || workspace.dialog != nil)
                }
            }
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
        guard workspace.confirmStop() else { return .terminateCancel }
        workspace.close()
        guard workspace.busy else { return .terminateNow }
        Task {
            await workspace.waitForJob()
            sender.reply(toApplicationShouldTerminate: true)
        }
        return .terminateLater
    }
}
