import Foundation

@MainActor
final class ToolStore: ObservableObject {
    @Published private(set) var tools: [Tool] = []
    @Published var lastError: String?

    private let fileManager = FileManager.default
    private let toolsURL: URL
    private var root: [String: JSONValue] = [:]

    init() {
        let support = fileManager.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        let folder = support.appendingPathComponent("com.wj5666619.tinyshell", isDirectory: true)
        try? fileManager.createDirectory(at: folder, withIntermediateDirectories: true)
        toolsURL = folder.appendingPathComponent("tools.json")
        reload()
    }

    func reload() {
        do {
            if fileManager.fileExists(atPath: toolsURL.path) {
                let data = try Data(contentsOf: toolsURL)
                try load(data: data)
            } else if let seed = Bundle.main.url(forResource: "tools", withExtension: "json"),
                      let data = try? Data(contentsOf: seed) {
                try load(data: data)
                try persist()
            } else {
                tools = []
                root = [:]
            }
        } catch {
            lastError = "工具库读取失败：\(error.localizedDescription)"
        }
    }

    func upsert(_ tool: Tool) {
        if let index = tools.firstIndex(where: { $0.id == tool.id }) {
            tools[index] = tool
        } else {
            tools.append(tool)
        }
        save()
    }

    func delete(_ tool: Tool) {
        guard let index = tools.firstIndex(where: { $0.id == tool.id }) else { return }
        var tombstone = tools[index]
        tombstone.deleted = true
        tombstone.updatedAt = Tool.isoNow()
        tools[index] = tombstone
        save()
    }

    func replaceAll(_ newTools: [Tool]) {
        let cutoff = Calendar.current.date(byAdding: .day, value: -30, to: Date()) ?? Date()
        tools = newTools.filter { tool in
            guard tool.deleted, let date = Tool.parseDate(tool.updatedAt) else { return true }
            return date > cutoff
        }
        save()
    }

    func nextOrder() -> Int {
        (tools.map { $0.order ?? 0 }.max() ?? 0) + 1
    }

    func localURL(for tool: Tool) -> URL? {
        guard tool.kind == Tool.local else { return nil }
        let relative = tool.location.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        guard !relative.isEmpty else { return nil }
        let resourceRoot = Bundle.main.resourceURL
        let candidates: [URL?] = [
            resourceRoot?.appendingPathComponent("WebApp").appendingPathComponent(relative),
            Bundle.main.url(forResource: relative, withExtension: nil),
            Bundle.main.bundleURL.appendingPathComponent("WebApp").appendingPathComponent(relative)
        ]
        for candidate in candidates {
            if let candidate, fileManager.fileExists(atPath: candidate.path) {
                return candidate
            }
        }
        return nil
    }

    var webRoot: URL {
        Bundle.main.resourceURL?.appendingPathComponent("WebApp")
            ?? Bundle.main.bundleURL.appendingPathComponent("WebApp")
    }

    private func load(data: Data) throws {
        let decoded = try JSONDecoder().decode(JSONValue.self, from: data)
        var object: [String: JSONValue]
        if case .object(let value) = decoded {
            object = value
        } else if case .array(let value) = decoded {
            object = ["schema": .number(2), "tools": .array(value)]
        } else {
            throw CocoaError(.fileReadCorruptFile)
        }

        let rawTools = object["tools"]
        guard let rawTools, case .array(let array) = rawTools else {
            throw CocoaError(.fileReadCorruptFile)
        }

        tools = array.compactMap(Tool.init(json:))
        object.removeValue(forKey: "tools")
        root = object
    }

    private func save() {
        do {
            try persist()
        } catch {
            lastError = "工具库写入失败：\(error.localizedDescription)"
        }
    }

    private func persist() throws {
        var object = root
        object["schema"] = .number(2)
        object["updatedAt"] = .string(Tool.isoNow())
        object["tools"] = .array(tools.map { $0.encoded() })

        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        let data = try encoder.encode(JSONValue.object(object))
        let temp = toolsURL.appendingPathExtension("tmp")
        try data.write(to: temp, options: .atomic)
        if fileManager.fileExists(atPath: toolsURL.path) {
            _ = try fileManager.replaceItemAt(toolsURL, withItemAt: temp)
        } else {
            try fileManager.moveItem(at: temp, to: toolsURL)
        }
    }
}
