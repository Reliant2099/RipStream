import Foundation

extension SocialLink {
    /// Called on explicit download only. Short links must resolve to an
    /// individual video on the same service before invoking the downloader.
    public func resolved() async throws -> SocialLink {
        guard isShare else { return self }
        let configuration = URLSessionConfiguration.ephemeral
        configuration.httpCookieStorage = nil
        configuration.urlCredentialStorage = nil
        configuration.urlCache = nil
        configuration.timeoutIntervalForRequest = 12
        configuration.timeoutIntervalForResource = 20
        let session = URLSession(configuration: configuration, delegate: StopRedirects(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }

        return try await resolved { url in
            let (bytes, response) = try await session.bytes(from: url)
            guard let http = response as? HTTPURLResponse, http.url == url else { return nil }
            if (300..<400).contains(http.statusCode), let location = http.value(forHTTPHeaderField: "Location") {
                return .redirect(location)
            }
            guard http.statusCode == 200, http.mimeType == "text/html" else { return nil }
            var head = Data()
            for try await byte in bytes {
                head.append(byte)
                if head.count >= 65_536 { break }
            }
            return .html(String(decoding: head, as: UTF8.self))
        }
    }

    enum ShareResponse {
        case redirect(String)
        case html(String)
    }

    // Keep redirect handling and validation identical in offline tests.
    func resolved(fetch: (URL) async throws -> ShareResponse?) async throws -> SocialLink {
        var visited = Set<URL>()
        var current = self
        for _ in 0..<4 {
            try Task.checkCancellation()
            guard current.isShare else { return current }
            guard visited.insert(current.url).inserted else { break }
            let response: ShareResponse?
            do {
                response = try await fetch(current.url)
            } catch {
                try Task.checkCancellation()
                if error is CancellationError { throw error }
                if let failure = error as? URLError,
                   [URLError.Code.timedOut, .notConnectedToInternet, .cannotFindHost, .cannotConnectToHost,
                    .dnsLookupFailed, .networkConnectionLost].contains(failure.code) {
                    throw ShareError.offline(site)
                }
                throw ShareError.invalid(site)
            }
            guard let response else { break }
            let next: SocialLink?
            switch response {
            case .redirect(let location): next = current.destination(location)
            case .html(let head): next = current.canonical(in: head)
            }
            guard let next else { break }
            current = next
        }
        try Task.checkCancellation()
        guard !current.isShare else { throw ShareError.invalid(site) }
        return current
    }

    private func destination(_ location: String) -> SocialLink? {
        guard !location.isEmpty, location.utf8.count <= 8192,
              location.range(of: #"[\s\p{Cc}\p{Cf}\\]"#, options: .regularExpression) == nil,
              let address = URL(string: location, relativeTo: url)?.absoluteURL, address.scheme?.lowercased() == "https",
              let link = SocialLink.parse(address.absoluteString), link.site == site else { return nil }
        return link
    }

    private func canonical(in head: String) -> SocialLink? {
        // Only inspect bounded link/meta tags. Never render or execute markup.
        guard let tags = try? NSRegularExpression(pattern: #"(?i)<(?:link|meta)\b[^>]{1,4096}>"#),
              let field = try? NSRegularExpression(pattern: #"(?i)\s(?:href|content)\s*=\s*["']([^"']+)["']"#) else { return nil }
        let mark = #"(?i)\s(?:rel|property)\s*=\s*["'](?:canonical|og:url)["']"#
        for match in tags.matches(in: head, range: NSRange(head.startIndex..., in: head)) {
            guard let range = Range(match.range, in: head) else { continue }
            let tag = String(head[range])
            guard tag.range(of: mark, options: .regularExpression) != nil,
                  let value = field.firstMatch(in: tag, range: NSRange(tag.startIndex..., in: tag)),
                  let content = Range(value.range(at: 1), in: tag) else { continue }
            let location = String(tag[content]).replacingOccurrences(of: "&amp;", with: "&")
            if let link = destination(location), !link.isShare { return link }
        }
        return nil
    }
}

private enum ShareError: LocalizedError {
    case offline(SocialLink.Site), invalid(SocialLink.Site)

    var errorDescription: String? {
        switch self {
        case .offline(let site):
            return "Couldn’t reach \(site.rawValue). Check your connection and try again."
        case .invalid(let site):
            return "Couldn’t open that \(site.rawValue) share link. Open the video in your browser and paste its full address."
        }
    }
}

private final class StopRedirects: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}
