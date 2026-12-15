import AppKit
import RipStreamCore
import SwiftUI
import UniformTypeIdentifiers

@main
struct RipStreamApp: App {
    var body: some Scene {
        Window("RipStream", id: "converter") {
            ConverterView()
        }
        .windowResizability(.contentSize)
        .commands {
            CommandGroup(after: .appInfo) {
                Link("View releases on GitHub…", destination: MacUpdates.releases)
            }
        }
    }
}

private struct ConverterView: View {
    @State private var input: URL?
    @State private var format = ExportFormat.m4a
    @State private var job: Task<Void, Never>?
    @State private var output: URL?
    @State private var status = "Choose a recording you own or have permission to convert."

    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            Label("Convert a local file", systemImage: "waveform")
                .font(.title2.bold())
            HStack(spacing: 12) {
                Image(systemName: input == nil ? "doc.badge.plus" : "doc")
                    .font(.title2).foregroundStyle(.secondary)
                Text(input?.lastPathComponent ?? "No file selected")
                    .lineLimit(1).truncationMode(.middle)
                    .help(input?.path ?? "Select a video or audio file")
                Spacer()
                Button("Choose File…", action: chooseFile).keyboardShortcut("o")
            }
            .padding(14)
            .background(.quaternary, in: RoundedRectangle(cornerRadius: 10))
            .disabled(job != nil)
            Picker("Export as", selection: $format) {
                Text("M4A audio").tag(ExportFormat.m4a)
                Text("MP4 video").tag(ExportFormat.mp4)
            }
            .pickerStyle(.segmented)
            .disabled(job != nil)
            .onChange(of: format) { _ in resetStatus() }
            Divider()
            HStack(spacing: 12) {
                if job != nil { ProgressView().controlSize(.small) }
                Text(status).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                Spacer()
                if job != nil {
                    Button("Cancel") { job?.cancel() }.keyboardShortcut(.cancelAction)
                } else {
                    if let output {
                        Button("Show in Finder") {
                            NSWorkspace.shared.activateFileViewerSelecting([output])
                        }
                    }
                    Button("Export…", action: exportFile)
                        .keyboardShortcut(.defaultAction)
                        .disabled(input == nil)
                }
            }
            Divider()
            UpdateBar()
        }
        .padding(24).frame(width: 550)
        .onDisappear { job?.cancel() }
    }

    private func chooseFile() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.movie, .audio]
        panel.allowsMultipleSelection = false
        guard panel.runModal() == .OK, let url = panel.url else { return }
        input = url
        resetStatus()
    }

    private func resetStatus() {
        output = nil
        status = input == nil ? "Choose a local recording." : "Export to a new file. Your original stays in place."
    }

    private func exportFile() {
        guard let input, job == nil else { return }
        let selected = format
        let panel = NSSavePanel()
        panel.allowedContentTypes = [selected == .m4a ? .mpeg4Audio : .mpeg4Movie]
        panel.nameFieldStringValue = input.deletingPathExtension().lastPathComponent
            + " - RipStream." + selected.rawValue
        panel.message = "Choose a new filename. RipStream keeps existing files."
        guard panel.runModal() == .OK, let target = panel.url else { return }
        output = nil
        status = "Exporting " + selected.rawValue.uppercased() + "…"
        job = Task { @MainActor in
            defer { job = nil }
            do {
                try await MediaExporter.export(source: input, destination: target, format: selected)
                output = target
                status = "Export complete."
            } catch is CancellationError {
                status = "Export canceled."
            } catch {
                status = error.localizedDescription
            }
        }
    }
}
