import Foundation
import Combine

@MainActor
final class SyncController: ObservableObject {
    @Published var config: SyncConfig
    @Published var password: String
    @Published var isSyncing = false
    @Published var status = ""
    @Published var error: String?
    @Published var lastSync: Date?

    private let defaults = UserDefaults.standard
    private let deviceKey = "sync.deviceId"

    init() {
        config = SyncConfig(
            address: defaults.string(forKey: "sync.address") ?? "",
            username: defaults.string(forKey: "sync.username") ?? ""
        )
        password = Keychain.readPassword() ?? ""
        if let timestamp = defaults.object(forKey: "sync.lastSync") as? Date {
            lastSync = timestamp
        }
        refreshStatus()
    }

    var deviceId: String {
        if let existing = defaults.string(forKey: deviceKey) { return existing }
        let created = UUID().uuidString.lowercased()
        defaults.set(created, forKey: deviceKey)
        return created
    }

    func save(address: String, username: String, password: String) {
        config = SyncConfig(address: address.trimmingCharacters(in: .whitespacesAndNewlines),
                            username: username.trimmingCharacters(in: .whitespacesAndNewlines))
        self.password = password
        defaults.set(config.address, forKey: "sync.address")
        defaults.set(config.username, forKey: "sync.username")
        do {
            if password.isEmpty {
                try? Keychain.save(password: "")
            } else {
                try Keychain.save(password: password)
            }
            error = nil
        } catch {
            self.error = error.localizedDescription
        }
        refreshStatus()
    }

    func sync(store: ToolStore, password overridePassword: String? = nil) async {
        guard !isSyncing else { return }
        let address = config.address.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !address.isEmpty else {
            error = "请先填写 WebDAV 文件地址。"
            return
        }
        let secret = overridePassword ?? password
        let client = WebDavClient(address: address, username: config.username, password: secret)
        isSyncing = true
        error = nil
        status = "正在同步…"

        do {
            var attempt = 0
            while attempt < 3 {
                let remote = try await client.fetch()
                let remoteTools: [Tool]
                if let remote {
                    remoteTools = try decodeTools(remote.data)
                } else {
                    remoteTools = []
                }

                let merged = ToolMerge.merge(local: store.tools, remote: remoteTools)
                store.replaceAll(merged)
                let payload = try encodePackage(tools: merged)

                do {
                    _ = try await client.put(data: payload, etag: remote?.etag)
                    let now = Date()
                    lastSync = now
                    defaults.set(now, forKey: "sync.lastSync")
                    status = "已同步 \(merged.filter { !$0.deleted }.count) 张卡片"
                    isSyncing = false
                    return
                } catch WebDavError.conflict {
                    attempt += 1
                    continue
                }
            }
            throw WebDavError.conflict
        } catch {
            self.error = error.localizedDescription
            status = "同步失败"
        }
        isSyncing = false
    }

    func refreshStatus() {
        if let lastSync {
            let formatter = DateFormatter()
            formatter.dateStyle = .short
            formatter.timeStyle = .short
            status = "上次同步 \(formatter.string(from: lastSync))"
        } else if config.address.isEmpty {
            status = "未配置"
        } else {
            status = "已配置，尚未同步"
        }
    }

    private func decodeTools(_ data: Data) throws -> [Tool] {
        let root = try JSONDecoder().decode(JSONValue.self, from: data)
        guard case .object(let object) = root,
              let raw = object["tools"],
              case .array(let array) = raw else {
            throw WebDavError.badPayload
        }
        return array.compactMap(Tool.init(json:))
    }

    private func encodePackage(tools: [Tool]) throws -> Data {
        let object: [String: JSONValue] = [
            "schema": .number(2),
            "deviceId": .string(deviceId),
            "updatedAt": .string(Tool.isoNow()),
            "tools": .array(tools.map { $0.encoded() })
        ]
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        return try encoder.encode(JSONValue.object(object))
    }
}

enum ToolMerge {
    static func merge(local: [Tool], remote: [Tool]) -> [Tool] {
        var map: [String: Tool] = [:]
        for tool in local { map[tool.id] = tool }
        for tool in remote {
            if let existing = map[tool.id] {
                map[tool.id] = tool.isNewer(than: existing) ? tool : existing
            } else {
                map[tool.id] = tool
            }
        }
        return map.values.sorted {
            if $0.deleted != $1.deleted { return !$0.deleted }
            let left = $0.order ?? Int.max
            let right = $1.order ?? Int.max
            if left != right { return left < right }
            return $0.name.localizedStandardCompare($1.name) == .orderedAscending
        }
    }
}
