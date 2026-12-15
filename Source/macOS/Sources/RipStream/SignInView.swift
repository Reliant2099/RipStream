import AppKit
import RipStreamCore
import SwiftUI

struct FirefoxSession {
    let link: SocialLink
    let lease: TemporaryProfile
    var folder: URL { lease.folder }
    var ready: Bool {
        FileManager.default.isReadableFile(atPath: folder.appendingPathComponent("cookies.sqlite").path)
    }
}

@MainActor
struct SignInView: View {
    @ObservedObject var model: Workspace
    let link: SocialLink
    @State private var approvedProfile: FirefoxSession?
    @State private var waiting = false
    @State private var failure = ""

    private var home: String {
        switch link.site {
        case .youtube: return "https://www.youtube.com/"
        case .tiktok: return "https://www.tiktok.com/"
        case .instagram: return "https://www.instagram.com/"
        case .facebook: return "https://www.facebook.com/"
        case .x: return "https://x.com/"
        case .vimeo: return "https://vimeo.com/"
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            Label("Sign in to \(link.site.rawValue)", systemImage: "person").font(.title2.bold())
            Text("Separate Firefox").font(.headline)
            Text("Sign in only to this service in a fresh Firefox window. Check your account, then quit that copy of Firefox with ⌘Q without signing out. Your regular profiles stay separate.")
            Text(link.url.absoluteString).font(.callout).lineLimit(2).truncationMode(.middle)
                .textSelection(.enabled).foregroundStyle(Brand.muted)
            Text("When you confirm below, yt-dlp can read cookies for all sites in this temporary profile.")
            Text(link.isCollection ?
                 "Approval covers this preview and one download of your selection. Start within 15 minutes of the preview." :
                 "Approval covers this download only. RipStream removes the temporary profile after use.")
            if waiting {
                HStack {
                    ProgressView().controlSize(.small)
                    Text("Waiting for the separate Firefox window to quit…")
                }
            }
            if !failure.isEmpty { Text(failure).foregroundStyle(Brand.warning) }
            HStack {
                Button("Cancel") { model.dialog = nil }.keyboardShortcut(.cancelAction)
                Spacer()
                if let approvedProfile {
                    Button(link.isCollection ? "Preview with account" : model.actionTitle) {
                        model.approve(approvedProfile)
                    }
                    .buttonStyle(ActionStyle(primary: true))
                } else {
                    Button("Open Separate Firefox", action: launch).disabled(waiting)
                }
            }
        }
        .padding(26).frame(width: 485)
    }

    private func launch() {
        let files = FileManager.default
        let candidates = [URL(fileURLWithPath: "/Applications"), files.homeDirectoryForCurrentUser.appendingPathComponent("Applications")]
        guard let binary = candidates.map({ $0.appendingPathComponent("Firefox.app/Contents/MacOS/firefox") })
            .first(where: { files.isExecutableFile(atPath: $0.path) }) else {
            failure = "Install Firefox in Applications, then try again."
            return
        }
        do {
            let lease = try TemporaryProfile()
            let process = Process()
            process.executableURL = binary
            process.arguments = ["-no-remote", "-profile", lease.folder.path, "-new-window", home]
            process.standardOutput = FileHandle.nullDevice
            process.standardError = FileHandle.nullDevice
            process.terminationHandler = { process in
                let success = process.terminationStatus == 0
                Task { @MainActor in
                    waiting = false
                    let session = FirefoxSession(link: link, lease: lease)
                    if success && session.ready { approvedProfile = session }
                    else { failure = "Firefox closed without a saved session. Try signing in again." }
                }
            }
            try process.run()
            waiting = true
            do {
                try lease.markOwner(browser: process.processIdentifier)
                failure = ""
            } catch {
                failure = "Keep RipStream open until you quit this Firefox window so the temporary profile can be removed."
            }
        } catch { failure = "Couldn’t start a separate Firefox session. Check the installation and try again." }
    }
}
