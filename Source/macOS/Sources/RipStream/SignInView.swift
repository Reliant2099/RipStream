import AppKit
import RipStreamCore
import SwiftUI

struct AccountSession {
    let link: SocialLink
    let browser: SignInBrowser
    let folder: URL
    private let lease: TemporaryProfile?

    init(link: SocialLink, lease: TemporaryProfile) {
        self.link = link
        self.browser = .separate
        self.folder = lease.folder
        self.lease = lease
    }

    init?(link: SocialLink, browser: SignInBrowser, folder: URL) {
        guard browser != .separate, browser.accepts(folder) else { return nil }
        self.link = link
        self.browser = browser
        self.folder = folder
        self.lease = nil
    }

    var ready: Bool {
        browser != .separate || FileManager.default.isReadableFile(atPath: folder.appendingPathComponent("cookies.sqlite").path)
    }
}

@MainActor
struct SignInView: View {
    @ObservedObject var model: Workspace
    let link: SocialLink
    @State private var choice = SignInBrowser.separate
    @State private var profiles: [URL] = []
    @State private var selected: URL?
    @State private var pending: AccountSession?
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
        VStack(alignment: .leading, spacing: 15) {
            Label("Sign in to \(link.site.rawValue)", systemImage: "person").font(.title2.bold())
            Text(link.url.absoluteString).font(.callout).lineLimit(2).truncationMode(.middle)
                .textSelection(.enabled).foregroundStyle(Brand.muted)
            Picker("Browser", selection: $choice) {
                ForEach(SignInBrowser.allCases, id: \.self) { Text($0.rawValue).tag($0) }
            }
            .pickerStyle(.segmented).disabled(waiting)
            .onChange(of: choice) { _ in
                pending = nil
                profiles = []
                selected = nil
                failure = ""
            }
            if choice == .separate {
                Text("Sign in only to this service in the new Firefox window. Quit that copy with ⌘Q without signing out. RipStream deletes the temporary profile after use.")
            } else {
                Text("List the standard \(choice.rawValue) profile folders, then choose one. Opening the site does not approve the job.")
                if !profiles.isEmpty {
                    Picker("Profile folder", selection: $selected) {
                        ForEach(profiles, id: \.self) { url in
                            Text(url.lastPathComponent).tag(Optional(url))
                        }
                    }
                    .onChange(of: selected) { _ in pending = nil; failure = "" }
                }
                if let selected {
                    Text("Check the account in \(selected.lastPathComponent) before confirming. \(choice == .firefox ? "Use a tab outside containers." : "macOS may ask for Keychain access.") If the wrong profile opens, switch to the selected one or use Separate Firefox.")
                }
            }
            Divider()
            Text("When you confirm, yt-dlp can read cookies for all sites in this profile. Some services may restrict your account.")
            Text(link.isCollection ?
                 "Approval covers this preview and one download of your selection. Start within 15 minutes of the preview." :
                 "Approval covers this download only.")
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
                if let pending, pending.browser == choice, choice == .separate || pending.folder == selected {
                    Button(link.isCollection ? "Preview with account" : model.actionTitle) {
                        model.approve(pending)
                    }.buttonStyle(ActionStyle(primary: true))
                } else if choice == .separate {
                    Button("Open Separate Firefox", action: launch).disabled(waiting)
                } else if let selected {
                    Button("Open in \(choice.rawValue)") { openRegular(selected) }
                } else {
                    Button("List \(choice.rawValue) profiles") {
                        profiles = choice.profiles()
                        selected = profiles.first
                        failure = profiles.isEmpty ? "No standard profiles found. Try Separate Firefox." : ""
                    }
                }
            }
        }
        .padding(26).frame(width: 535)
    }

    private func process() -> Process? {
        let files = FileManager.default
        let name: String
        switch choice {
        case .separate, .firefox: name = "Firefox.app/Contents/MacOS/firefox"
        case .brave: name = "Brave Browser.app/Contents/MacOS/Brave Browser"
        case .chrome: name = "Google Chrome.app/Contents/MacOS/Google Chrome"
        }
        let candidates = [URL(fileURLWithPath: "/Applications"), files.homeDirectoryForCurrentUser.appendingPathComponent("Applications")]
        guard let binary = candidates.map({ $0.appendingPathComponent(name) })
            .first(where: { files.isExecutableFile(atPath: $0.path) }) else {
            failure = "Install \(choice == .separate ? "Firefox" : choice.rawValue) in Applications, then try again."
            return nil
        }
        let process = Process()
        process.executableURL = binary
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        return process
    }

    private func openRegular(_ folder: URL) {
        guard let browser = process(), let session = AccountSession(link: link, browser: choice, folder: folder) else { return }
        browser.arguments = choice == .firefox ? ["-profile", folder.path, "-new-tab", home] :
            ["--profile-directory=" + folder.lastPathComponent, home]
        do {
            try browser.run()
            pending = session
            failure = ""
        } catch { failure = "Couldn’t open the browser. Try Separate Firefox." }
    }

    private func launch() {
        guard let process = process() else { return }
        do {
            let lease = try TemporaryProfile()
            process.arguments = ["-no-remote", "-profile", lease.folder.path, "-new-window", home]
            process.terminationHandler = { process in
                let success = process.terminationStatus == 0
                Task { @MainActor in
                    waiting = false
                    let session = AccountSession(link: link, lease: lease)
                    if success && session.ready { pending = session }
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
