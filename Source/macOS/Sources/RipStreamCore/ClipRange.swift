import Foundation

public struct ClipRange: Equatable, Sendable {
    public let start: Double
    public let end: Double?

    enum Invalid: LocalizedError {
        case time, order, outsideRecording

        var errorDescription: String? {
            switch self {
            case .time: return "Enter seconds, M:SS or H:MM:SS with up to three decimal places. Leave End empty to keep the rest."
            case .order: return "End must be later than Start."
            case .outsideRecording: return "Start must be within the recording."
            }
        }
    }

    public init(start: String, end: String) throws {
        let from = try Self.seconds(start) ?? 0
        let to = try Self.seconds(end)
        if let to, to <= from { throw Invalid.order }
        self.start = from
        self.end = to
    }

    private static func seconds(_ text: String) throws -> Double? {
        let value = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !value.isEmpty else { return nil }
        let fields = value.split(separator: ":", omittingEmptySubsequences: false)
        guard fields.count <= 3 else { throw Invalid.time }
        var total = 0.0
        for (i, field) in fields.enumerated() {
            let pieces = field.split(separator: ".", omittingEmptySubsequences: false)
            guard pieces.count == 1 || (i == fields.count - 1 && pieces.count == 2 && pieces[1].count <= 3),
                  pieces[0].count <= 7,
                  pieces.allSatisfy({ !$0.isEmpty && $0.allSatisfy { $0.isASCII && $0.isNumber } }),
                  let number = Double(field), number.isFinite,
                  i == 0 || number < 60 else { throw Invalid.time }
            total = total * 60 + number
        }
        guard total < 10_000_000 else { throw Invalid.time }
        return total
    }
}
