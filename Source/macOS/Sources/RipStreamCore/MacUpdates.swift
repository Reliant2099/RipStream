import Foundation

public enum MacUpdates {
    public static let releases = URL(string: "https://github.com/Reliant2099/RipStream/releases")!
    private static let feed = URL(string: "https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json")!
    private static let maxBytes = 16 * 1024

    public enum Status: Equatable {
        case unpublished
        case current
        case available(version: String, page: URL)
        case failed
    }

    public static func shouldCheck(lastAttempt: Date?, now: Date, manual: Bool) -> Bool {
        guard !manual, let lastAttempt else { return true }
        let elapsed = now.timeIntervalSince(lastAttempt)
        return elapsed < 0 || elapsed >= 86400
    }

    // JSONSerialization bridges booleans and floats to NSNumber too.
    private static func positiveInteger(_ value: Any?) -> Int? {
        guard let number = value as? NSNumber,
              ["s", "i", "l", "q"].contains(String(cString: number.objCType)),
              (1...2147483647).contains(number.intValue) else { return nil }
        return number.intValue
    }

    public static func status(for data: Data?, installed: Int) -> Status {
        guard let data, data.count <= maxBytes,
              let root = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              positiveInteger(root["schema"]) == 1 else { return .failed }
        guard let entry = root["macos"], !(entry is NSNull) else { return .unpublished }
        guard let release = entry as? [String: Any],
              let build = positiveInteger(release["build"]),
              let version = release["version"] as? String,
              version.range(of: #"\A[0-9]{1,4}(\.[0-9]{1,4}){1,3}\z"#, options: .regularExpression) != nil,
              let tag = release["tag"] as? String,
              tag.range(of: #"\Amacos-[0-9][a-z0-9.-]{0,62}\z"#, options: .regularExpression) != nil,
              !tag.contains(".."), !tag.hasSuffix(".") else { return .failed }
        guard build > installed else { return .current }
        return .available(version: version, page: releases.appendingPathComponent("tag").appendingPathComponent(tag))
    }

    public static func fetch() async throws -> Data {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.httpCookieStorage = nil
        configuration.urlCredentialStorage = nil
        configuration.urlCache = nil
        configuration.timeoutIntervalForRequest = 5
        configuration.timeoutIntervalForResource = 10
        let session = URLSession(configuration: configuration, delegate: NoRedirects(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        let (bytes, response) = try await session.bytes(from: feed)
        guard let http = response as? HTTPURLResponse, http.statusCode == 200,
              http.url == feed, http.expectedContentLength <= Int64(maxBytes) else {
            throw URLError(.badServerResponse)
        }
        var data = Data()
        for try await byte in bytes {
            guard data.count < maxBytes else { throw URLError(.dataLengthExceedsMaximum) }
            data.append(byte)
        }
        return data
    }
}

private final class NoRedirects: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}
