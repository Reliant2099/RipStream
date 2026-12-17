import SwiftUI

@MainActor
struct FormatView: View {
    @ObservedObject var model: Workspace

    var body: some View {
        VStack(alignment: .leading, spacing: model.trim ? 14 : 20) {
            VStack(alignment: .leading, spacing: 10) {
                Text("Format").fontWeight(.medium)
                HStack(spacing: 14) {
                    card(.mp4)
                    card(.mp3)
                    if model.page == .file { card(.m4a) }
                }
            }
            VStack(alignment: .leading, spacing: 10) {
                HStack {
                    Text(model.native ? "Apple conversion" : (model.format == .mp4 ? "Resolution" : "Audio quality"))
                        .fontWeight(.medium)
                    Spacer()
                    Toggle("Trim clip", isOn: $model.trim)
                        .labelsHidden().toggleStyle(.switch).controlSize(.small)
                        .help("For links, RipStream downloads the recording before trimming.")
                    Text("Trim clip").onTapGesture { if !model.busy { model.trim.toggle() } }
                        .accessibilityHidden(true)
                }
                if model.native {
                    Text(model.format == .mp4 ? "Highest quality available on this Mac" : "AAC audio in an M4A file")
                        .font(.system(size: 14)).foregroundStyle(Brand.muted)
                        .frame(maxWidth: .infinity, minHeight: 45).panel()
                } else if model.format == .mp4 {
                    ChoiceBar(selection: $model.resolution, items: [(720, "720p"), (1080, "1080p"), (2160, "4K"), (0, "Highest")])
                        .help("Limit the short edge of the video or keep its original size. Smaller videos stay at their original resolution.")
                } else {
                    ChoiceBar(selection: $model.bitrate, items: [128, 192, 256, 320].map { ($0, "\($0) kbps") })
                        .help("Choose 128 kbps for small files, 192 kbps for speech and music, or 256–320 kbps for higher quality.")
                }
                if model.trim {
                    HStack(spacing: 14) {
                        timeField("Start", "0:00", $model.start)
                        timeField("End", "End of recording", $model.end)
                    }
                }
            }
        }
    }

    private func timeField(_ title: String, _ hint: String, _ time: Binding<String>) -> some View {
        HStack(spacing: 14) {
            Text(title).fontWeight(.medium)
            TextField(hint, text: time).textFieldStyle(.plain).accessibilityLabel(title)
        }
        .padding(.horizontal, 15).frame(height: 44).panel().help("Enter seconds, M:SS or H:MM:SS")
    }

    private func card(_ format: Format) -> some View {
        let active = model.format == format
        let video = format == .mp4
        let color = video ? Brand.mint : Brand.violet
        return Button {
            model.format = format
            model.reset()
        } label: {
            HStack(spacing: 11) {
                Image(systemName: video ? "play.rectangle" : "waveform")
                    .font(.system(size: 22, weight: .medium)).foregroundStyle(color)
                    .frame(width: 42, height: 42)
                    .background(color.opacity(0.13), in: RoundedRectangle(cornerRadius: 10))
                VStack(alignment: .leading, spacing: 4) {
                    Text(format.rawValue).font(.system(size: 20, weight: .semibold))
                    Text(video ? "Video" : "Audio only").font(.system(size: 13)).foregroundStyle(Brand.muted)
                }
                Spacer(minLength: 0)
                Image(systemName: active ? "checkmark.circle.fill" : "circle")
                    .foregroundStyle(active ? Brand.mint : Brand.muted).font(.system(size: 18))
            }
            .padding(.horizontal, model.page == .file ? 11 : 17)
            .frame(maxWidth: .infinity, minHeight: 84).panel(selected: active).contentShape(Rectangle())
        }
        .buttonStyle(.plain).accessibilityAddTraits(active ? .isSelected : [])
    }
}
