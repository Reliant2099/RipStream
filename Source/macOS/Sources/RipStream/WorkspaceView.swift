import AppKit
import RipStreamCore
import SwiftUI

@MainActor
struct WorkspaceView: View {
    @ObservedObject var model: Workspace
    var checkingUpdates = true
    @FocusState private var editingLink: Bool
    @State private var draggingFile = false

    var body: some View {
        VStack(spacing: 0) {
            titleBar
            ScrollView {
                VStack(alignment: .leading, spacing: compact ? 12 : 20) {
                    if model.page == .collection {
                        collectionHeading.disabled(model.busy)
                        source.disabled(model.busy)
                        CollectionView(model: model)
                    } else {
                        VStack(spacing: compact ? 3 : 10) {
                            BrandHeader()
                            tabs.disabled(model.busy)
                        }
                        .padding(.top, compact ? 0 : 14)
                        source.disabled(model.busy)
                        FormatView(model: model).disabled(model.busy)
                    }
                    saveTo.disabled(model.busy)
                    actions
                }
                .frame(maxWidth: 854)
                .padding(.horizontal, 36).padding(.bottom, compact ? 10 : 20)
                .frame(maxWidth: .infinity)
            }
        }
        .frame(minWidth: 656, minHeight: 470)
        .font(.system(size: 15)).foregroundStyle(Brand.text)
        .background(Brand.background.ignoresSafeArea())
        .background(WindowClose(workspace: model, active: model.busy))
        .preferredColorScheme(.dark)
        .tint(Brand.mint)
        .overlay {
            if draggingFile && !model.busy {
                Text("Drop one video or audio file here").font(.title2.bold()).foregroundStyle(Brand.mint)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    .background(Brand.background.opacity(0.95)).allowsHitTesting(false)
            }
        }
        .dropDestination(for: URL.self) { urls, _ in
            guard !model.busy, model.dialog == nil, urls.count == 1, let url = urls.first, url.isFileURL else { return false }
            model.loadFile(url)
            return true
        } isTargeted: { draggingFile = $0 }
        .onOpenURL { model.receive($0) }
        .onChange(of: model.focusRequest) { _ in
            editingLink = true
            DispatchQueue.main.async {
                guard editingLink, let editor = NSApp.keyWindow?.firstResponder as? NSTextView else { return }
                editor.selectAll(nil)
            }
        }
        .onChange(of: model.resolution) { _ in model.reset() }
        .onChange(of: model.bitrate) { _ in model.reset() }
        .onChange(of: model.trim) { _ in model.reset() }
        .onChange(of: model.start) { _ in model.reset() }
        .onChange(of: model.end) { _ in model.reset() }
        .onSubmit {
            guard !model.busy, model.dialog == nil else { return }
            if model.page == .collection { model.preview() } else { model.save() }
        }
        .onDisappear { model.close() }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
            if !model.busy { model.refreshTools() }
        }
        .sheet(item: $model.dialog) { dialog in
            switch dialog {
            case .tools: ToolSetup(model: model)
            case .help: HelpView(model: model)
            case .signIn:
                if let link = model.link { SignInView(model: model, link: link) }
            }
        }
    }

    private var compact: Bool { model.page != .collection && model.trim }

    private var titleBar: some View {
        HStack(spacing: 14) {
            if model.pending != nil {
                Button("Open browser link →", action: model.openPending)
                    .disabled(model.busy).foregroundStyle(Brand.mint)
                    .help(model.pending?.url.absoluteString ?? "")
            }
            Spacer()
            if checkingUpdates {
                UpdateBar()
            } else {
                Text("Check for updates")
            }
            Button { model.dialog = .help } label: {
                Image(systemName: "questionmark.circle").font(.system(size: 16))
            }
            .help("Help and media tools").accessibilityLabel("Help and media tools")
            .keyboardShortcut("?", modifiers: .command)
            .disabled(model.busy)
        }
        .buttonStyle(.plain).font(.system(size: 12, weight: .medium)).foregroundStyle(Brand.muted)
        .padding(.horizontal, 20).frame(height: 30)
    }

    private var tabs: some View {
        HStack(spacing: 24) {
            tab(.link, "From link", "globe")
            tab(.file, "From file", "folder")
            tab(.collection, "Channels & playlists", "list.triangle")
            Spacer(minLength: 0)
            if model.page == .link { signIn }
        }
        .buttonStyle(.plain)
        .background(alignment: .bottom) { Brand.rule.frame(height: 1) }
    }

    private func tab(_ page: Page, _ title: String, _ icon: String) -> some View {
        let active = model.page == page
        return Button { model.switchPage(page) } label: {
            HStack(spacing: 8) {
                Image(systemName: icon).font(.system(size: 17))
                    .foregroundStyle(page == .link ? Brand.mint : (page == .collection ? Brand.violet : (active ? Brand.text : Brand.muted)))
                Text(title).font(.system(size: 15, weight: .semibold)).fixedSize()
                    .foregroundStyle(active ? Brand.text : Brand.muted)
            }
            .frame(height: 44)
            .overlay(alignment: .bottom) { (active ? Brand.mint : .clear).frame(height: 2) }
            .contentShape(Rectangle())
        }
        .accessibilityAddTraits(active ? .isSelected : [])
    }

    private var signIn: some View {
        Button(action: model.signIn) {
            Label(model.page == .collection || model.listOnly ? "Sign in & preview" : "Sign in…", systemImage: "person")
        }
        .buttonStyle(.plain).font(.system(size: 14, weight: .medium))
        .foregroundStyle(Brand.mint)
        .help("Paste a link first. Sign in for this job with Firefox, Brave or Chrome.")
    }

    private var collectionHeading: some View {
        HStack(spacing: 15) {
            Button { model.switchPage(.link) } label: { Label("Back", systemImage: "arrow.left") }
                .keyboardShortcut(.cancelAction)
                .foregroundStyle(Brand.mint).buttonStyle(.plain)
            Divider().frame(height: 26)
            Image(systemName: "list.triangle").foregroundStyle(Brand.mint).font(.title2)
            Text("Channels & playlists").font(.system(size: 23, weight: .semibold))
            Spacer()
            if model.session != nil {
                Button("End session", action: model.endSession).buttonStyle(.plain).foregroundStyle(Brand.mint)
            } else { signIn }
        }
        .padding(.top, 14)
    }

    @ViewBuilder private var source: some View {
        if model.page == .file {
            HStack(spacing: 13) {
                Image(systemName: "doc.text").font(.title3).foregroundStyle(Brand.muted)
                Text(model.file?.path ?? "Choose or drop a video or audio file")
                    .lineLimit(1).truncationMode(.middle).help(model.file?.path ?? "Choose a recording")
                Spacer()
                Button("Browse…", action: model.chooseFile).buttonStyle(ActionStyle())
            }
            .padding(.leading, 16).padding(.trailing, 11).frame(height: 54).panel()
        } else {
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 12) {
                    HStack(spacing: 12) {
                        Image(systemName: "link").font(.system(size: 18)).foregroundStyle(Brand.muted)
                        TextField(model.page == .link ? "Paste a video or playlist link" : "Paste a channel or playlist link",
                                  text: Binding(get: { model.linkText }, set: { model.setText($0) }))
                            .textFieldStyle(.plain).focused($editingLink)
                            .accessibilityLabel(model.page == .link ? "Video link" : "Channel or playlist link")
                        if model.linkText.isEmpty {
                            Button(action: model.paste) { Label("Paste", systemImage: "doc.on.clipboard") }
                                .buttonStyle(ActionStyle())
                        } else {
                            if model.listOnly, let kind = model.listLink?.collectionKind {
                                Text(kind).font(.callout.weight(.semibold)).foregroundStyle(Brand.mint)
                            } else if let link = model.link {
                                Text(link.site.rawValue).font(.callout.weight(.semibold)).foregroundStyle(Brand.mint)
                            }
                            Button { model.setText(""); editingLink = true } label: {
                                Image(systemName: "xmark.circle.fill").foregroundStyle(Brand.muted)
                            }
                            .buttonStyle(.plain).accessibilityLabel("Clear link")
                        }
                    }
                    .padding(.leading, 16).padding(.trailing, 11).frame(height: 54).panel(focused: editingLink)
                    if model.page == .collection {
                        Button(model.session != nil ? "Preview signed out" : (model.collection == nil ? "Preview" : "Refresh")) { model.preview() }
                            .buttonStyle(ActionStyle(primary: true)).disabled(model.link == nil)
                    }
                }
                linkHint
            }
        }
    }

    @ViewBuilder private var linkHint: some View {
        if !model.linkText.isEmpty {
            HStack(spacing: 16) {
                if model.page == .link, model.listLink != nil {
                    Button("Open in Channels & playlists →", action: model.showList)
                        .buttonStyle(.plain).foregroundStyle(Brand.mint)
                } else if model.link == nil {
                    Text(model.page == .link ? "Paste the full address of an individual video." :
                         "Use a YouTube channel or playlist, a TikTok profile or collection, or a Vimeo channel or showcase.")
                        .foregroundStyle(Brand.warning)
                }
                if model.page == .link, let link = model.link, link.site == .youtube {
                    Link("Watch now ↗", destination: link.url).foregroundStyle(Brand.mint)
                }
            }
            .font(.system(size: 13, weight: .medium))
        }
    }

    private var saveTo: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text("Save to").fontWeight(.medium)
                Spacer()
                if model.page == .collection { CollectionCapacity(folder: model.folder, busy: model.busy) }
            }
            HStack(spacing: 12) {
                Image(systemName: "folder").foregroundStyle(Brand.muted).font(.system(size: 18))
                Text((model.destination.path as NSString).abbreviatingWithTildeInPath)
                    .font(.system(size: 14)).lineLimit(1).truncationMode(.middle).help(model.destination.path)
                Spacer()
                Button("Choose folder…", action: model.chooseFolder).buttonStyle(ActionStyle())
            }
            .padding(.leading, 16).padding(.trailing, 11).frame(height: 50).panel()
        }
    }

    private var stopLabel: String {
        if model.stopping { return "Stopping…" }
        if model.page == .collection { return model.collection == nil ? "Cancel preview" : "Stop download" }
        return "Cancel"
    }

    private var setup: Bool { model.needsSetup && !model.listOnly }

    private var actions: some View {
        VStack(spacing: 13) {
            if model.busy {
                HStack(spacing: 12) {
                    if model.page != .collection, let percent = Workspace.percent(from: model.message) {
                        VStack(alignment: .leading, spacing: 8) {
                            Text(model.message)
                            ProgressView(value: percent, total: 100).progressViewStyle(.linear)
                        }
                    } else {
                        ProgressView().controlSize(.small)
                        Text(model.message).frame(maxWidth: .infinity, alignment: .leading)
                    }
                    Button(stopLabel, action: model.cancel)
                        .buttonStyle(ActionStyle()).keyboardShortcut(.cancelAction).disabled(model.stopping)
                }
                .frame(minHeight: 50)
            } else {
                Button {
                    if setup { model.dialog = .tools } else { model.save() }
                } label: {
                    Label(setup ? "Set up media tools…" : model.actionTitle,
                          systemImage: setup ? "wrench.and.screwdriver" : (model.listOnly ? "list.triangle" : "arrow.down.to.line"))
                        .frame(maxWidth: .infinity)
                }
                .buttonStyle(ActionStyle(primary: true))
                .keyboardShortcut(.return, modifiers: .command)
                .disabled(model.page == .collection && !model.ready && !setup)
            }
            HStack(spacing: 12) {
                if !model.busy, !model.message.isEmpty {
                    Text(model.message).foregroundStyle(model.isError ? Brand.warning : Brand.muted)
                        .lineLimit(3).truncationMode(.middle).help(model.message)
                        .frame(maxWidth: .infinity, alignment: .leading)
                } else if !model.busy && model.page == .link && model.linkText.isEmpty {
                    Text("YouTube, Facebook, Instagram, TikTok, X and Vimeo").foregroundStyle(Brand.muted)
                }
                Spacer(minLength: 0)
                if let result = model.result {
                    Button("Show in Finder ↗") { NSWorkspace.shared.activateFileViewerSelecting([result]) }
                } else {
                    Button("Open folder ↗", action: model.openFolder)
                }
            }
            .font(.system(size: 13)).buttonStyle(.plain).foregroundStyle(Brand.mint)
        }
        .padding(.top, 4)
    }
}
