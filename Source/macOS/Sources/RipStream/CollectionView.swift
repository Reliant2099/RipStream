import RipStreamCore
import SwiftUI

@MainActor
struct CollectionView: View {
    @ObservedObject var model: Workspace

    var body: some View {
        VStack(spacing: 16) {
            HStack(spacing: 16) {
                VStack(alignment: .leading, spacing: 9) {
                    Text("Save as").fontWeight(.medium)
                    ChoiceBar(selection: $model.audio, items: [(false, "Video"), (true, "Audio only")])
                }
                VStack(alignment: .leading, spacing: 9) {
                    Text("Format").fontWeight(.medium)
                    ChoiceBar(selection: $model.original,
                              items: [(true, "Best available"), (false, model.audio ? "MP3" : "MP4 for editing")])
                }
            }
            .disabled(model.busy)
            if let list = model.collection {
                VStack(spacing: 0) {
                    HStack(spacing: 12) {
                        Toggle(list.title, isOn: Binding(
                            get: { model.selected.count == list.videos.count },
                            set: { model.selected = $0 ? Set(list.videos.map(\.id)) : [] }
                        ))
                        .fontWeight(.semibold).lineLimit(1).help("Select or clear all titles")
                        .disabled(model.busy || model.needsNewPreview)
                        Spacer()
                        Text("\(model.selected.count) of \(list.videos.count) selected")
                            .font(.system(size: 13)).foregroundStyle(Brand.muted)
                    }
                    .padding(.horizontal, 15).frame(height: 45).background(Brand.rule.opacity(0.32))
                    ScrollView {
                        LazyVStack(spacing: 0) {
                            ForEach(list.videos) { video in
                                HStack(spacing: 14) {
                                    Toggle(video.title, isOn: Binding(
                                        get: { model.selected.contains(video.id) },
                                        set: { checked in
                                            if checked { model.selected.insert(video.id) }
                                            else { model.selected.remove(video.id) }
                                        }
                                    ))
                                    .lineLimit(1).help(video.title)
                                    .disabled(model.busy || model.needsNewPreview)
                                    Spacer()
                                    Text(video.duration).monospacedDigit().foregroundStyle(Brand.muted)
                                    status(model.statuses[video.id])
                                        .frame(minWidth: 66, maxWidth: 170, alignment: .trailing)
                                        .lineLimit(1).truncationMode(.middle)
                                }
                                .font(.system(size: 13)).frame(height: 41)
                                Divider()
                            }
                        }
                        .padding(.horizontal, 15)
                    }
                    .frame(height: 192)
                }
                .toggleStyle(.checkbox)
                .clipShape(RoundedRectangle(cornerRadius: 11))
                .panel()
            } else {
                VStack(spacing: 10) {
                    Image(systemName: "list.triangle").font(.system(size: 30)).foregroundStyle(Brand.violet)
                    Text("Preview a collection").font(.title3.bold())
                    Text("Choose a YouTube channel or playlist, a TikTok profile or collection, or a Vimeo channel or showcase.")
                        .frame(maxWidth: 410).foregroundStyle(Brand.muted)
                        .font(.system(size: 14)).multilineTextAlignment(.center)
                }
                .padding().frame(maxWidth: .infinity, minHeight: 228).panel()
            }
        }
    }

    @ViewBuilder private func status(_ value: BatchStatus?) -> some View {
        switch value {
        case .working(let text):
            Text(text).foregroundStyle(Brand.mint).help(text)
        case .saved: Text("Saved").foregroundStyle(Brand.mint)
        case .skipped: Text("On disk").foregroundStyle(Brand.muted)
        case .failed(let error): Text("Failed").foregroundStyle(Brand.warning).help(error).accessibilityHint(error)
        case nil: Text("Ready").foregroundStyle(Brand.muted)
        }
    }
}
