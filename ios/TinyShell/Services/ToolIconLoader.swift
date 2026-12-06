import Foundation
import UIKit

@MainActor
final class ToolIconLoader: ObservableObject {
    @Published var image: UIImage?

    private static let cache = NSCache<NSString, UIImage>()
    private var requestToken = UUID()
    private var task: Task<Void, Never>?

    deinit { task?.cancel() }

    func load(tool: Tool) {
        requestToken = UUID()
        let token = requestToken
        task?.cancel()

        if let icon = tool.icon.nilIfBlank, let bundled = Self.bundledIcon(icon) {
            Self.cache.setObject(bundled, forKey: icon as NSString)
            image = bundled
            return
        }

        if let icon = tool.icon.nilIfBlank, let cached = Self.cache.object(forKey: icon as NSString) {
            image = cached
            return
        }

        image = nil
        task = Task { [weak self] in
            guard let self else { return }
            let sources = Self.sources(for: tool)
            for source in sources {
                if Task.isCancelled || self.requestToken != token { return }
                if let cached = Self.cache.object(forKey: source as NSString) {
                    self.image = cached
                    return
                }
                guard let image = await Self.fetch(source) else { continue }
                Self.cache.setObject(image, forKey: source as NSString)
                if self.requestToken == token {
                    self.image = image
                }
                return
            }
        }
    }

    private static func bundledIcon(_ path: String) -> UIImage? {
        let trimmed = path.trimmingCharacters(in: .whitespacesAndNewlines)
        guard trimmed.hasPrefix("assets/"), !trimmed.contains("..") else { return nil }
        guard let root = Bundle.main.resourceURL?
            .appendingPathComponent("WebApp", isDirectory: true) else { return nil }
        let file = root.appendingPathComponent(trimmed)
        guard FileManager.default.fileExists(atPath: file.path) else { return nil }
        return UIImage(contentsOfFile: file.path)
    }

    private static func sources(for tool: Tool) -> [String] {
        var sources: [String] = []
        let explicit = tool.icon.trimmingCharacters(in: .whitespacesAndNewlines)
        if !explicit.isEmpty { sources.append(explicit) }

        guard tool.isOnline, let pageURL = URL(string: tool.location), let host = pageURL.host else {
            return sources
        }
        var components = URLComponents()
        components.scheme = pageURL.scheme == "http" ? "http" : "https"
        components.host = host
        components.port = pageURL.port
        components.path = "/apple-touch-icon.png"
        if let url = components.url { sources.append(url.absoluteString) }
        components.path = "/favicon.ico"
        if let url = components.url { sources.append(url.absoluteString) }
        sources.append("https://www.google.com/s2/favicons?domain=\(host)&sz=128")
        return sources
    }

    private static func fetch(_ source: String) async -> UIImage? {
        if source.hasPrefix("data:image/") {
            guard let comma = source.firstIndex(of: ",") else { return nil }
            let encoded = String(source[source.index(after: comma)...])
            guard let data = Data(base64Encoded: encoded) else { return nil }
            return UIImage(data: data)
        }
        guard let url = URL(string: source) else { return nil }
        var request = URLRequest(url: url)
        request.timeoutInterval = 10
        request.setValue("Mozilla/5.0 (iPhone) TinyShell/0.8", forHTTPHeaderField: "User-Agent")
        do {
            let (data, response) = try await URLSession.shared.data(for: request)
            guard let http = response as? HTTPURLResponse, (200..<300).contains(http.statusCode),
                  data.count <= 1_000_000 else { return nil }
            return UIImage(data: data)
        } catch {
            return nil
        }
    }
}

private extension String {
    var nilIfBlank: String? {
        let trimmed = trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.isEmpty ? nil : trimmed
    }
}
