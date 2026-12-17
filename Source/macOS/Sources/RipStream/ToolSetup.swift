import AppKit
import RipStreamCore
import SwiftUI

@MainActor
struct ToolSetup: View {
    @ObservedObject var model: Workspace
    @State private var running = false
    @State private var installation: Task<Void, Never>?
    @State private var note = ""
    private let command = "brew install yt-dlp ffmpeg deno"
    private var brew: String? {
        ["/opt/homebrew/bin/brew", "/usr/local/bin/brew"].first { FileManager.default.isExecutableFile(atPath: $0) }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            Label("Media tools", systemImage: "wrench.and.screwdriver").font(.title2.bold())
            Text("RipStream uses yt-dlp for links, FFmpeg and ffprobe to convert and check files, and Deno for YouTube. Local M4A and MP4 conversion also works with Apple’s built-in tools.")
            ForEach(["yt-dlp", "ffmpeg", "ffprobe", "deno"], id: \.self) { name in
                let found = name == "deno" ? model.tools.hasDeno : !model.tools.missing.contains(name)
                HStack {
                    Text(name).font(.body.monospaced())
                    Spacer()
                    Label(found ? "Found" : "Missing", systemImage: found ? "checkmark.circle" : "minus.circle")
                        .foregroundStyle(found ? Brand.mint : Brand.warning)
                }
            }
            if (!model.tools.canDownload || !model.tools.hasDeno) && !running {
                Divider()
                Text("Download \(ToolInstaller.downloadSize) from GitHub and Martin Riedl’s FFmpeg server. RipStream checks each file’s SHA-256 and installs it for your Mac account only.")
                Button("Download and install tools", action: installVerifiedTools)
                    .buttonStyle(ActionStyle(primary: true))
                DisclosureGroup("Other options") {
                    if let brew {
                        Button("Install with Homebrew") { install(brew) }
                    } else {
                        Link("Get Homebrew ↗", destination: URL(string: "https://brew.sh/")!)
                    }
                HStack {
                    Text(command).font(.body.monospaced()).textSelection(.enabled)
                    Spacer()
                    Button("Copy") {
                        NSPasteboard.general.clearContents()
                        NSPasteboard.general.setString(command, forType: .string)
                    }
                }
                }
            }
            if !note.isEmpty { Text(note).foregroundStyle(Brand.muted) }
            HStack {
                if running {
                    ProgressView().controlSize(.small)
                    if let installation {
                        Button("Cancel") { installation.cancel() }
                    } else {
                        Text("Installing with Homebrew…")
                    }
                } else {
                    Button("Check again") { model.refreshTools(); note = "" }
                }
                Spacer()
                Button("Done") { model.dialog = nil }.keyboardShortcut(.cancelAction).disabled(running)
            }
        }
        .padding(26).frame(width: 490).interactiveDismissDisabled(running)
        .onAppear { model.refreshTools() }
    }

    private func installVerifiedTools() {
        guard !running else { return }
        note = "Preparing download…"
        running = true
        installation = Task { @MainActor in
            defer { running = false; installation = nil }
            do {
                try await ToolInstaller.install { step in
                    Task { @MainActor in if running { note = step } }
                }
                model.refreshTools()
                note = model.tools.canDownload && model.tools.hasDeno ? "Tools are ready." : "Check your installation."
            } catch {
                note = Task.isCancelled ? "Installation canceled." : error.localizedDescription
            }
        }
    }

    private func install(_ brew: String) {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: brew)
        process.arguments = ["install", "yt-dlp", "ffmpeg", "deno"]
        process.standardInput = FileHandle.nullDevice
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        process.terminationHandler = { process in
            let success = process.terminationStatus == 0
            Task { @MainActor in
                model.refreshTools()
                running = false
                note = success && model.tools.canDownload ? "Tools are ready." :
                    "Setup didn’t finish. Run the command in Terminal to see Homebrew’s instructions."
            }
        }
        do {
            try process.run()
            note = ""
            running = true
        } catch { note = "Couldn’t start Homebrew. Run the command in Terminal." }
    }
}

@MainActor
struct HelpView: View {
    @ObservedObject var model: Workspace

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            Text("Download & convert").font(.title2.bold())
            Text("Use recordings you own or have permission to save. Websites may restrict access.")
            Text("From link  ·  ⌘L").font(.headline)
            Text("Paste a YouTube, Facebook, Instagram, TikTok, X or Vimeo video. Try a full video address if a share link fails. Choose MP4 for video or MP3 for audio.")
            Text("Channels & playlists").font(.headline)
            Text("Preview a YouTube, TikTok or Vimeo collection, check the titles you want and click Download. Use the same folder and format to skip completed files.")
            Text("From file  ·  ⌘O").font(.headline)
            Text("Choose or drop a recording. Use Trim clip to set the part to save. An empty End keeps the rest of the recording.")
            HStack {
                Button("Media tools…") { model.dialog = .tools }
                Spacer()
                Button("Done") { model.dialog = nil }.keyboardShortcut(.cancelAction)
            }
        }
        .padding(26).frame(width: 460)
    }
}
