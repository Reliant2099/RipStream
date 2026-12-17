import Darwin
import Foundation

// Same UTF-8 format, keys and UTC timestamps as Windows BatchStore. The
// journal is append-only, held exclusively for the lifetime of a single run.
final class BatchJournal {
    static let name = ".cutroom-batch-v1.tsv"
    private static let header = "# Cutroom batch index v1"
    private let folder: URL
    private let file: FileHandle
    private var entries = [String: Entry]()
    private var owners = [String: String]()

    private struct Entry {
        let name: String
        let size: Int64
        let ticks: Int64
    }

    init(folder: URL) throws {
        guard MediaTools.isLocal(folder) else { throw CollectionFailure.folder }
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let directory = open(folder.path, O_RDONLY | O_CLOEXEC | O_DIRECTORY | O_NOFOLLOW)
        guard directory >= 0 else { throw CollectionFailure.folder }
        defer { Darwin.close(directory) }

        let flags = O_RDWR | O_APPEND | O_CREAT | O_NOFOLLOW | O_CLOEXEC | O_NONBLOCK | O_EXLOCK
        let descriptor = openat(directory, Self.name, flags, mode_t(0o600))
        guard descriptor >= 0 else { throw CollectionFailure.index }
        self.folder = folder
        self.file = FileHandle(fileDescriptor: descriptor, closeOnDealloc: true)
        var info = stat()
        guard fstat(descriptor, &info) == 0, info.st_mode & mode_t(S_IFMT) == mode_t(S_IFREG),
              info.st_nlink == 1, info.st_size <= 64 * 1024 * 1024 else { throw CollectionFailure.index }
        if info.st_size == 0 {
            try append(Self.header)
        } else {
            guard let data = try file.readToEnd() else { throw CollectionFailure.index }
            let lines = String(decoding: data, as: UTF8.self).split(omittingEmptySubsequences: false,
                                                                  whereSeparator: \.isNewline)
            guard let first = lines.first, first == Self.header else { throw CollectionFailure.index }
            for line in lines.dropFirst() { read(line) }
            // Do not attach a new completion to a truncated final record.
            if data.last != 10 { try append("") }
        }
    }

    func close() {
        try? file.close()
    }

    func contains(_ key: String) -> Bool {
        guard let saved = entries[key], let current = metadata(saved.name) else { return false }
        return current.size == saved.size && current.ticks == saved.ticks
    }

    func record(_ key: String, output: URL) throws {
        guard Self.validKey(key), MediaTools.isLocal(output),
              output.deletingLastPathComponent().standardizedFileURL.path == folder.standardizedFileURL.path,
              let entry = metadata(output.lastPathComponent) else { throw CollectionFailure.write }
        do {
            try append("\(key)\t\(entry.size)\t\(entry.ticks)\t\(entry.name)")
        } catch {
            throw CollectionFailure.write
        }
        track(key, entry)
    }

    private func append(_ line: String) throws {
        try file.write(contentsOf: Data((line + "\n").utf8))
        try file.synchronize()
    }

    private func read(_ line: Substring) {
        let parts = line.split(separator: "\t", omittingEmptySubsequences: false)
        guard parts.count == 4, Self.validKey(String(parts[0])),
              let size = Int64(parts[1]), size > 0, let ticks = Int64(parts[2]), ticks > 0,
              validName(String(parts[3])) else { return }
        track(String(parts[0]), Entry(name: String(parts[3]), size: size, ticks: ticks))
    }

    private static func validKey(_ key: String) -> Bool {
        key.utf8.count <= 191 &&
        key.range(of: #"\A[A-Za-z][A-Za-z0-9_-]{0,39}:[A-Za-z0-9_.-]{1,150}\z"#, options: .regularExpression) != nil
    }

    private func track(_ key: String, _ entry: Entry) {
        // A deleted title may later be reused for an unrelated video.
        if let previous = entries[key] { owners[previous.name.lowercased()] = nil }
        let name = entry.name.lowercased()
        if let owner = owners[name] { entries[owner] = nil }
        entries[key] = entry
        owners[name] = key
    }

    private func validName(_ name: String) -> Bool {
        guard name.utf8.count <= 255, name.contains("."),
              name.rangeOfCharacter(from: CharacterSet(charactersIn: "/\\:*?\"<>|")) == nil,
              name.rangeOfCharacter(from: .controlCharacters) == nil,
              let ext = name.split(separator: ".", omittingEmptySubsequences: false).last else { return false }
        return ["mp4", "mkv", "webm", "mp3", "m4a", "opus", "mka"].contains(String(ext))
    }

    private func metadata(_ name: String) -> Entry? {
        guard validName(name) else { return nil }
        var info = stat()
        let path = folder.appendingPathComponent(name).path
        guard lstat(path, &info) == 0, info.st_mode & mode_t(S_IFMT) == mode_t(S_IFREG), info.st_size > 0 else {
            return nil
        }
        // DateTime.Ticks uses 100 ns since 0001-01-01. Avoid Double rounding.
        let time = info.st_mtimespec
        let seconds = Int64(time.tv_sec)
        guard (-62_135_596_800...253_402_300_799).contains(seconds) else { return nil }
        let ticks = (seconds + 62_135_596_800) * 10_000_000 + Int64(time.tv_nsec) / 100
        return Entry(name: name, size: info.st_size, ticks: ticks)
    }
}
