import RipStreamCore
import SwiftUI

@MainActor
struct CollectionView: View {
    @ObservedObject var model: Workspace
    @State private var otherFormat = true

    var body: some View {
        VStack(spacing: 16) {
            HStack(spacing: 16) {
                VStack(alignment: .leading, spacing: 9) {
                    Text("Save as").fontWeight(.medium)
                    ChoiceBar(selection: kind, items: [(false, "Video"), (true, "Audio only")])
                }
                VStack(alignment: .leading, spacing: 9) {
                    Text("Format").fontWeight(.medium)
                    ChoiceBar(selection: format,
                              items: [(true, "Best available"), (false, model.audio ? "MP3" : "MP4 for editing")])
                        .help(model.audio
                            ? "Keep the original audio, usually M4A or Opus, or convert each track to 320 kbps stereo MP3."
                            : "Keep the original streams in MP4 or MKV, or convert to H.264 MP4 with AAC audio at the source resolution.")
                }
            }
            .disabled(model.busy)
            if let list = model.collection {
                titles(list)
            } else {
                VStack(spacing: 10) {
                    if model.busy {
                        ProgressView().controlSize(.small)
                        Text("Loading titles…").font(.title3.bold())
                        Text("Large channels can take a few minutes.").foregroundStyle(Brand.muted)
                    } else {
                        Image(systemName: "list.triangle").font(.system(size: 30)).foregroundStyle(Brand.violet)
                        Text("Preview a collection").font(.title3.bold())
                        Text("Choose a YouTube channel or playlist, a TikTok profile or collection, or a Vimeo channel or showcase.")
                            .frame(maxWidth: 410).foregroundStyle(Brand.muted)
                            .font(.system(size: 14)).multilineTextAlignment(.center)
                    }
                }
                .padding().frame(maxWidth: .infinity, minHeight: 228).panel()
            }
        }
    }

    // Remember the video and audio choices independently while reviewing a list.
    private var kind: Binding<Bool> {
        Binding(get: { model.audio }, set: { audio in
            guard !model.busy, audio != model.audio else { return }
            let current = model.original
            model.original = otherFormat
            otherFormat = current
            model.audio = audio
            model.resetBatchFormat()
        })
    }

    private var format: Binding<Bool> {
        Binding(get: { model.original }, set: { keep in
            guard !model.busy, keep != model.original else { return }
            model.original = keep
            model.resetBatchFormat()
        })
    }

    private var currentID: String? {
        model.statuses.first { entry in
            if case .working = entry.value { return true }
            return false
        }?.key
    }

    private var unfinished: Set<String> {
        guard !model.busy, !model.needsNewPreview, !model.statuses.isEmpty else { return [] }
        return model.selected.filter { model.statuses[$0]?.complete != true }
    }

    private func titles(_ list: VideoCollection) -> some View {
        let active = currentID
        let finished = model.statuses.count - (active == nil ? 0 : 1)
        let remaining = unfinished
        return VStack(spacing: 0) {
            HStack(spacing: 12) {
                Toggle(list.title, isOn: Binding(
                    get: { !list.videos.isEmpty && model.selected.count == list.videos.count },
                    set: { model.selected = $0 ? Set(list.videos.map(\.id)) : [] }
                ))
                .fontWeight(.semibold).lineLimit(1).help("Select or clear all available titles")
                .disabled(model.busy || model.needsNewPreview || list.videos.isEmpty)
                Spacer()
                if model.busy {
                    Text("\(model.statuses.count) of \(model.selected.count)")
                        .monospacedDigit().foregroundStyle(Brand.mint)
                } else {
                    if !remaining.isEmpty && remaining.count < model.selected.count {
                        Button("Select unfinished") { model.selected = remaining }
                            .buttonStyle(.plain).foregroundStyle(Brand.mint)
                            .help("Keep only unfinished titles checked for the next download.")
                    }
                    Text("\(model.selected.count) of \(list.rows.count) selected")
                        .foregroundStyle(Brand.muted)
                }
            }
            .font(.system(size: 13)).padding(.horizontal, 15).frame(height: 45)
            .background(Brand.rule.opacity(0.32))
            .overlay(alignment: .bottom) {
                if model.busy && !model.selected.isEmpty {
                    ProgressView(value: Double(finished), total: Double(model.selected.count))
                        .progressViewStyle(.linear).accessibilityLabel("Collection progress")
                }
            }
            ScrollViewReader { proxy in
                ScrollView {
                    LazyVStack(spacing: 0) {
                        ForEach(list.rows) { video in
                            row(video).id(video.id)
                        }
                    }
                }
                .frame(height: 192)
                .onChange(of: active) { id in
                    if let id { proxy.scrollTo(id, anchor: .center) }
                }
            }
        }
        .toggleStyle(.checkbox)
        .clipShape(RoundedRectangle(cornerRadius: 11))
        .panel()
    }

    private func row(_ video: CollectionVideo) -> some View {
        let selected = model.selected.contains(video.id)
        return HStack(spacing: 10) {
            Toggle(isOn: Binding(
                get: { selected },
                set: { checked in
                    guard video.available, !model.busy, !model.needsNewPreview else { return }
                    if checked { model.selected.insert(video.id) }
                    else { model.selected.remove(video.id) }
                }
            )) {
                HStack(spacing: 10) {
                    Text("\(video.number)").font(.system(size: 12)).monospacedDigit()
                        .foregroundStyle(Brand.muted).frame(minWidth: 25, alignment: .trailing)
                    Text(video.title).lineLimit(1).truncationMode(.tail)
                }
            }
            .disabled(!video.available || model.busy || model.needsNewPreview)
            .accessibilityLabel(video.title)
            Spacer(minLength: 0)
            if let access = video.access {
                Text(access).font(.system(size: 12)).foregroundStyle(Brand.violet)
            }
            Text(video.duration).monospacedDigit().foregroundStyle(Brand.muted)
                .frame(minWidth: 60, alignment: .trailing)
            status(video, selected: selected).fontWeight(.semibold)
                .frame(width: 102, alignment: .trailing).lineLimit(1)
        }
        .padding(.horizontal, 15).font(.system(size: 13)).frame(height: 41)
        .overlay(alignment: .bottom) { Divider() }
        .help(video.skipReason ?? video.title)
    }

    @ViewBuilder private func status(_ video: CollectionVideo, selected: Bool) -> some View {
        if let reason = video.skipReason {
            Text("Skipped").foregroundStyle(Brand.muted).help(reason).accessibilityHint(reason)
        } else {
            switch model.statuses[video.id] {
            case .working(let text):
                Text("Working").foregroundStyle(Brand.mint).help(text)
            case .saved: Text("Saved").foregroundStyle(Brand.mint)
            case .skipped: Text("Already saved").foregroundStyle(Brand.muted)
            case .stopped: Text("Stopped").foregroundStyle(Brand.warning).help("Download again to retry.")
            case .failed(let error):
                Text("Failed").foregroundStyle(Brand.warning).help(error).accessibilityHint(error)
            case nil:
                Text(model.busy ? (selected ? "Queued" : "—") : "Ready").foregroundStyle(Brand.muted)
            }
        }
    }
}

struct CollectionCapacity: View {
    private struct Query: Equatable {
        let folder: URL
        let busy: Bool
    }

    let folder: URL
    let busy: Bool
    @State private var text = ""

    var body: some View {
        Text(text).font(.system(size: 13)).foregroundStyle(Brand.muted)
            .task(id: Query(folder: folder, busy: busy)) { if !busy { await refresh() } }
    }

    @MainActor private func refresh() async {
        let location = folder
        let available = await Task.detached(priority: .utility) {
            let files = FileManager.default
            // The default RipStream folder may not exist until the first save.
            let root = files.fileExists(atPath: location.path) ? location : location.deletingLastPathComponent()
            let attributes = try? files.attributesOfFileSystem(forPath: root.path)
            return (attributes?[.systemFreeSize] as? NSNumber)?.int64Value
        }.value
        guard !Task.isCancelled else { return }
        text = available.map { ByteCountFormatter.string(fromByteCount: $0, countStyle: .file) + " available" } ?? ""
    }
}
