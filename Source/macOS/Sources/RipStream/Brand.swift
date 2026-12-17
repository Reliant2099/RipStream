import SwiftUI

// The Windows palette and the 99 bar heights from Cutroom.DrawWave (seed 412).
enum Brand {
    static let background = rgb(0x14171c)
    static let text = rgb(0xf5f7fa)
    static let muted = rgb(0xa6afbe)
    static let mint = rgb(0x79f2c2)
    static let violet = rgb(0xc0a6ff)
    static let ink = rgb(0x0c2821)
    static let field = rgb(0x1e222a)
    static let rule = rgb(0x3b4350)
    static let button = rgb(0x343a46)
    static let selected = rgb(0x1c312f)
    static let warning = rgb(0xffbda7)

    static func rgb(_ value: Int) -> Color {
        Color(.sRGB, red: Double(value >> 16) / 255, green: Double(value >> 8 & 255) / 255,
              blue: Double(value & 255) / 255)
    }
}

struct BrandHeader: View {
    private static let bars: [CGFloat] = [
        5.3, 4.4, 4.6, 3.7, 2.8, 4.2, 4, 2.9, 7, 4.4, 10, 6.6, 17.4, 20.8, 16.7, 17.5,
        12.4, 19.1, 24.2, 21.6, 15.5, 19.3, 15.9, 22.8, 11.5, 22.7, 17.9, 42.8, 28.5,
        48.3, 29.6, 52.7, 50.4, 27, 29.1, 27.8, 17.4, 11.9, 19.3, 16.1, 14.1, 8.7,
        20.1, 25.8, 14, 23.9, 20.4, 26.5, 18.1, 26.4, 21.4, 29.3, 21.8, 39.8, 55.9,
        29.6, 33.5, 70.2, 51.1, 63.3, 47.9, 47.9, 52.5, 21.7, 43.7, 36.5, 16.6,
        23.6, 18.1, 27.5, 13.1, 33.7, 26.8, 37, 15.1, 21.9, 14.2, 26.1, 28, 22,
        14.4, 23.6, 37.8, 44.8, 43.2, 49.1, 43.3, 25.4, 19.8, 12, 9.1, 7.3,
        9.2, 6.7, 10.5, 8.6, 8.3, 8.5, 7.2
    ]

    private static func barColor(_ i: Int) -> Color {
        let t = Double(i) / Double(bars.count - 1)
        let fade = min(1, t * 5 + 0.1) * min(1, (1 - t) * 6 + 0.22)
        let n = t < 0.61 ? pow(t / 0.61, 2.3) : (t - 0.61) / 0.39
        let color = t < 0.61
            ? Color(red: (110 - 7 * n) / 255, green: (240 - 48 * n) / 255, blue: (194 + 36 * n) / 255)
            : Color(red: (103 + 76 * n) / 255, green: (192 - 43 * n) / 255, blue: (230 + 16 * n) / 255)
        return color.opacity(fade)
    }

    var body: some View {
        HStack(spacing: 15) {
            ZStack {
                Path { bars in
                    for (x, y) in [(14.0, 26.0), (23.0, 17.0)] {
                        bars.move(to: CGPoint(x: x, y: y))
                        bars.addLine(to: CGPoint(x: x, y: 64 - y))
                    }
                }
                .stroke(Brand.ink, style: StrokeStyle(lineWidth: 5.5, lineCap: .round))
                Path { play in
                    play.move(to: CGPoint(x: 32, y: 16))
                    play.addQuadCurve(to: CGPoint(x: 36, y: 14), control: CGPoint(x: 32, y: 12))
                    play.addLine(to: CGPoint(x: 55, y: 29))
                    play.addQuadCurve(to: CGPoint(x: 55, y: 35), control: CGPoint(x: 59, y: 32))
                    play.addLine(to: CGPoint(x: 36, y: 50))
                    play.addQuadCurve(to: CGPoint(x: 32, y: 48), control: CGPoint(x: 32, y: 52))
                }
                .fill(Brand.ink)
            }
            .frame(width: 64, height: 64)
            .background(Brand.mint, in: RoundedRectangle(cornerRadius: 17))
            .scaleEffect(52 / 64).frame(width: 52, height: 52)
            .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 1) {
                Text("RipStream").font(.system(size: 34, weight: .bold)).tracking(-0.8)
                Text("Download & convert").font(.system(size: 15)).foregroundStyle(Brand.muted)
            }
            .fixedSize()
            // Ordinary shapes also render in virtualized Mac sessions without Metal.
            GeometryReader { proxy in
                let step = proxy.size.width / CGFloat(Self.bars.count)
                HStack(spacing: 0) {
                    ForEach(Self.bars.indices, id: \.self) { i in
                        Capsule()
                            .fill(Self.barColor(i))
                            .frame(width: step * 0.65, height: Self.bars[i])
                            .frame(width: step)
                    }
                }
                .frame(height: proxy.size.height)
            }
            .padding(.leading, 24).accessibilityHidden(true)
        }
        .frame(height: 80)
    }
}

extension View {
    func panel(selected: Bool = false, focused: Bool = false) -> some View {
        let shape = RoundedRectangle(cornerRadius: 11, style: .continuous)
        return background(selected ? Brand.selected : Brand.field, in: shape)
            .overlay(shape.strokeBorder(selected || focused ? Brand.mint : Brand.rule, lineWidth: 1.2))
    }
}

struct ActionStyle: ButtonStyle {
    var primary = false
    @Environment(\.isEnabled) private var enabled

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: primary ? 16 : 14, weight: .semibold))
            .foregroundStyle(primary ? Brand.ink : Brand.text)
            .padding(.horizontal, primary ? 20 : 14)
            .frame(height: primary ? 50 : 33)
            .background(primary ? Brand.mint : Brand.button, in: RoundedRectangle(cornerRadius: 7))
            .opacity(enabled ? (configuration.isPressed ? 0.72 : 1) : 0.52)
    }
}

struct ChoiceBar<Value: Hashable>: View {
    @Binding var selection: Value
    let items: [(Value, String)]

    var body: some View {
        HStack(spacing: 0) {
            ForEach(items.indices, id: \.self) { i in
                let (value, title) = items[i]
                Button { selection = value } label: {
                    Text(title).font(.system(size: 14, weight: .medium))
                        .foregroundStyle(selection == value ? Brand.mint : Brand.muted)
                        .frame(maxWidth: .infinity).frame(height: 33)
                        .contentShape(Rectangle())
                        .background(selection == value ? Brand.rule : .clear, in: RoundedRectangle(cornerRadius: 6))
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(selection == value ? .isSelected : [])
            }
        }
        .padding(6).panel()
    }
}
