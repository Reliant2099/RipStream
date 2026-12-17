import CryptoKit
import Foundation

/// Download only the selected release set. Never evaluate a remote manifest,
/// reuse an unauthenticated cache, or install to a shared system directory.
public enum ToolInstaller {
    struct Asset: Sendable {
        let name: String
        let size: Int
        let address: String
        let digest: String
        let executable: String
    }

    static let downloader =
        Asset(name: "yt-dlp", size: 37929376,
              address: "https://github.com/yt-dlp/yt-dlp/releases/download/2026.12.12/yt-dlp_macos",
              digest: "1f5896e8d8f6a29c97ce1b9831923284cbe852d086a52b9d7286065e5bbed619",
              executable: "1f5896e8d8f6a29c97ce1b9831923284cbe852d086a52b9d7286065e5bbed619")
    #if arch(arm64)
    static let platform = "arm64"
    static let assets = [downloader,
        Asset(name: "deno", size: 39730351,
              address: "https://github.com/denoland/deno/releases/download/v2.9.9/deno-aarch64-apple-darwin.zip",
              digest: "09a92f9c78ae8f6215631156dd5585f038aa81f9e20d185d6f8a7dcfe925e17f",
              executable: "ae2721a7c8ab143131475fe3c28f36ac8b8a0fc0570821cb441e39e2f9e7f98d"),
        Asset(name: "ffmpeg", size: 28623086,
              address: "https://ffmpeg.martin-riedl.de/download/macos/arm64/1795207104_9.1/ffmpeg.zip",
              digest: "1f66e9a690a7f1c9e60b012379f8869c11818d1797f45b21dbb2f2564ba61ae1",
              executable: "bc18dd239c4e699e080f0d92d3707004a160da54e12f8d4946e4145080143d40"),
        Asset(name: "ffprobe", size: 28541295,
              address: "https://ffmpeg.martin-riedl.de/download/macos/arm64/1795207104_9.1/ffprobe.zip",
              digest: "6ef2df5f575042923a28537ab37adf936f28bf3e7b85de23a1447ed447ec1dbd",
              executable: "9f0f5582b5d59c26279309b71fa8d7e2cec23910a2dfb0212e6724f2e18a521d")
    ]
    #else
    static let platform = "x86_64"
    static let assets = [downloader,
        Asset(name: "deno", size: 44261942,
              address: "https://github.com/denoland/deno/releases/download/v2.9.9/deno-x86_64-apple-darwin.zip",
              digest: "a9b39ef1fb1839eb3a5c37573f3967ce43be4ea0cc0592cacec7a924b2f9e6cb",
              executable: "020cfa102189d8da4f8d4f0b74490edec1d8211033a55af2eba144740b51a9f1"),
        Asset(name: "ffmpeg", size: 34064287,
              address: "https://ffmpeg.martin-riedl.de/download/macos/amd64/1795212433_9.1/ffmpeg.zip",
              digest: "35b3d82cccc2c1d644d49d15f5e57eb913a08ef68f798042c90eecec62c51f1e",
              executable: "1d6e304464619a50c36dfc9a6a2f08bc124cef7f7901fa66158b9d5df1da9be2"),
        Asset(name: "ffprobe", size: 33959464,
              address: "https://ffmpeg.martin-riedl.de/download/macos/amd64/1795212433_9.1/ffprobe.zip",
              digest: "41ca7b7cba7992e33f1da3f1bf54db8ec103a4d387b1bfac3162062e8b1074ad",
              executable: "08628babfba2b69c83f5071586d75207feb698594304e4bee0c5c134a258f1d1")
    ]
    #endif

    public static var downloadSize: String {
        ByteCountFormatter.string(fromByteCount: Int64(assets.reduce(0) { $0 + $1.size }), countStyle: .file)
    }

    static var root: URL {
        FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("RipStream/Tools", isDirectory: true)
    }

    static func directory(in root: URL) -> URL {
        let version = assets.map { $0.digest.prefix(8) }.joined(separator: "-")
        return root.appendingPathComponent(platform + "-" + version, isDirectory: true)
    }

    private enum Failure: LocalizedError {
        case download(String), integrity(String), unsupported(String), directory

        var errorDescription: String? {
            switch self {
            case .download(let name): return "Couldn’t download \(name). Check your connection and try again."
            case .integrity(let name): return "\(name) didn’t match the expected SHA-256. Setup stopped."
            case .unsupported(let name): return "This Mac couldn’t run \(name). Try a compatible installation with Homebrew."
            case .directory: return "Check the permissions on your RipStream tools folder."
            }
        }
    }

    public static func install(progress: @escaping @Sendable (String) -> Void) async throws {
        try await install(in: root, progress: progress)
    }

    static func install(in root: URL, progress: @escaping @Sendable (String) -> Void) async throws {
        let files = FileManager.default
        let target = directory(in: root)
        try files.createDirectory(at: root, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        let info = try root.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey])
        guard info.isDirectory == true, info.isSymbolicLink == false else { throw Failure.directory }
        let stage = try MediaTools.staging(in: root)
        defer { try? files.removeItem(at: stage) }
        let config = URLSessionConfiguration.ephemeral
        config.httpShouldSetCookies = false
        config.urlCache = nil
        config.urlCredentialStorage = nil
        config.timeoutIntervalForResource = 600
        let session = URLSession(configuration: config)
        defer { session.invalidateAndCancel() }

        for (index, asset) in assets.enumerated() {
            try Task.checkCancellation()
            progress("Downloading \(asset.name) (\(index + 1) of \(assets.count))…")
            let url = URL(string: asset.address)!
            var request = URLRequest(url: url)
            request.setValue("RipStream/0.4.0 (https://github.com/Reliant2099/RipStream)", forHTTPHeaderField: "User-Agent")
            let (file, reply) = try await session.download(for: request)
            defer { try? files.removeItem(at: file) }
            guard let response = reply as? HTTPURLResponse, response.statusCode == 200,
                  response.url?.scheme == "https" else { throw Failure.download(asset.name) }
            progress("Verifying \(asset.name)…")
            let tool = stage.appendingPathComponent(asset.name)
            try verify(file, name: asset.name, digest: asset.digest, size: asset.size)
            if url.pathExtension == "zip" {
                // Extract only the expected top-level executable from a verified archive.
                let unzip = try await MediaProcess.run(URL(fileURLWithPath: "/usr/bin/unzip"),
                                                       ["-qq", file.path, asset.name], in: stage)
                guard unzip.status == 0 else { throw Failure.integrity(asset.name) }
            } else {
                try files.copyItem(at: file, to: tool)
            }
            try verify(tool, name: asset.name, digest: asset.executable)
            try files.setAttributes([.posixPermissions: 0o700], ofItemAtPath: tool.path)
            let args: [String]
            switch asset.name {
            case "yt-dlp": args = ["--ignore-config", "--no-plugin-dirs", "--version"]
            case "deno": args = ["--version"]
            default: args = ["-version"]
            }
            let version = try await MediaProcess.run(tool, args, in: stage)
            guard version.status == 0, !version.output.isEmpty else { throw Failure.unsupported(asset.name) }
        }
        try Task.checkCancellation()
        if files.fileExists(atPath: target.path) {
            let values = try target.resourceValues(forKeys: [.isSymbolicLinkKey, .isDirectoryKey])
            guard values.isSymbolicLink == false, values.isDirectory == true else { throw Failure.directory }
            _ = try files.replaceItemAt(target, withItemAt: stage)
        } else {
            try files.moveItem(at: stage, to: target)
        }
    }

    static func verify(_ url: URL, name: String, digest: String, size: Int? = nil) throws {
        guard MediaTools.isRegularOutput(url) else { throw Failure.integrity(name) }
        let data = try Data(contentsOf: url, options: .mappedIfSafe)
        guard size == nil || size == data.count,
              SHA256.hash(data: data).map({ String(format: "%02x", $0) }).joined() == digest
        else { throw Failure.integrity(name) }
    }
}
