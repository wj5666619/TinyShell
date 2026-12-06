import Foundation

struct SyncConfig {
    var address: String = ""
    var username: String = ""
}

enum WebDavError: LocalizedError {
    case invalidAddress
    case unauthorized
    case conflict
    case status(Int)
    case badPayload

    var errorDescription: String? {
        switch self {
        case .invalidAddress:
            return "WebDAV 地址必须是 https，或本机 http://localhost 调试地址。"
        case .unauthorized:
            return "WebDAV 认证失败，请检查用户名和密码。"
        case .conflict:
            return "远端文件已被其他设备修改，正在重新合并。"
        case .status(let code):
            return "WebDAV 返回 HTTP \(code)。"
        case .badPayload:
            return "远端同步包不是有效的 tools.json。"
        }
    }
}

struct WebDavClient {
    let address: String
    let username: String
    let password: String

    private var url: URL? {
        guard let url = URL(string: address),
              let scheme = url.scheme?.lowercased(),
              scheme == "https" || (scheme == "http" && (url.host == "localhost" || url.host == "127.0.0.1")) else {
            return nil
        }
        return url
    }

    func fetch() async throws -> (data: Data, etag: String?)? {
        guard let url else { throw WebDavError.invalidAddress }
        var request = URLRequest(url: url)
        request.httpMethod = "GET"
        request.timeoutInterval = 15
        applyHeaders(to: &request)

        let (data, response) = try await URLSession.shared.data(for: request)
        guard let http = response as? HTTPURLResponse else { throw WebDavError.status(0) }
        if http.statusCode == 404 { return nil }
        if http.statusCode == 401 { throw WebDavError.unauthorized }
        guard (200..<300).contains(http.statusCode) else {
            throw WebDavError.status(http.statusCode)
        }
        return (data, http.value(forHTTPHeaderField: "ETag"))
    }

    func put(data: Data, etag: String?) async throws -> String? {
        guard let url else { throw WebDavError.invalidAddress }
        var request = URLRequest(url: url)
        request.httpMethod = "PUT"
        request.timeoutInterval = 30
        request.httpBody = data
        request.setValue("application/json; charset=utf-8", forHTTPHeaderField: "Content-Type")
        if let etag { request.setValue(etag, forHTTPHeaderField: "If-Match") }
        applyHeaders(to: &request)

        let (_, response) = try await URLSession.shared.data(for: request)
        guard let http = response as? HTTPURLResponse else { throw WebDavError.status(0) }
        if http.statusCode == 401 { throw WebDavError.unauthorized }
        if http.statusCode == 412 { throw WebDavError.conflict }
        guard (200..<300).contains(http.statusCode) else {
            throw WebDavError.status(http.statusCode)
        }
        return http.value(forHTTPHeaderField: "ETag")
    }

    private func applyHeaders(to request: inout URLRequest) {
        request.setValue("TinyShell/0.8 iOS", forHTTPHeaderField: "User-Agent")
        if !username.isEmpty || !password.isEmpty {
            let token = Data("\(username):\(password)".utf8).base64EncodedString()
            request.setValue("Basic \(token)", forHTTPHeaderField: "Authorization")
        }
    }
}
