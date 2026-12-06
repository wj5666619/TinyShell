import Foundation

struct Tool: Identifiable, Equatable {
    var id: String
    var name: String
    var description: String
    var kind: String
    var location: String
    var color: String
    var icon: String
    var updatedAt: String
    var deleted: Bool
    var order: Int?
    var extras: [String: JSONValue]

    static let online = "online"
    static let local = "local"

    private static let knownKeys: Set<String> = [
        "id", "name", "description", "kind", "url", "path", "color",
        "icon", "updatedAt", "deleted", "order"
    ]

    init(
        id: String = UUID().uuidString,
        name: String,
        description: String = "",
        kind: String = Tool.online,
        location: String,
        color: String = "#4F9BFF",
        icon: String = "",
        updatedAt: String = Tool.isoNow(),
        deleted: Bool = false,
        order: Int? = nil,
        extras: [String: JSONValue] = [:]
    ) {
        self.id = id
        self.name = name
        self.description = description
        self.kind = kind
        self.location = location
        self.color = color
        self.icon = icon
        self.updatedAt = updatedAt
        self.deleted = deleted
        self.order = order
        self.extras = extras
    }

    init?(json: JSONValue) {
        guard case .object(let object) = json else { return nil }
        guard let id = object["id"]?.stringValue, !id.isEmpty else { return nil }
        guard let name = object["name"]?.stringValue, !name.isEmpty else { return nil }

        self.id = id
        self.name = name
        self.description = object["description"]?.stringValue ?? ""
        self.location = object["url"]?.stringValue
            ?? object["path"]?.stringValue
            ?? ""
        if let kind = object["kind"]?.stringValue {
            self.kind = kind == Tool.local ? Tool.local : Tool.online
        } else {
            self.kind = object["path"] != nil ? Tool.local : Tool.online
        }
        self.color = object["color"]?.stringValue ?? "#4F9BFF"
        self.icon = object["icon"]?.stringValue ?? ""
        self.updatedAt = object["updatedAt"]?.stringValue ?? Tool.isoNow()
        self.deleted = object["deleted"]?.boolValue ?? false
        self.order = object["order"]?.intValue

        var rest = object
        for key in Tool.knownKeys { rest.removeValue(forKey: key) }
        self.extras = rest
    }

    func encoded() -> JSONValue {
        var object = extras
        object["id"] = .string(id)
        object["name"] = .string(name)
        object["description"] = .string(description)
        object["kind"] = .string(kind)
        object["url"] = kind == Tool.online ? JSONValue.string(location) : nil
        object["path"] = kind == Tool.local ? JSONValue.string(location) : nil
        object["color"] = .string(color)
        object["icon"] = icon.isEmpty ? nil : JSONValue.string(icon)
        object["updatedAt"] = .string(updatedAt)
        object["deleted"] = deleted ? JSONValue.bool(true) : nil
        object["order"] = order.map { JSONValue.number(Double($0)) }
        return .object(object)
    }

    var isOnline: Bool { kind == Tool.online }
    var subtitle: String { isOnline ? "在线网页" : "本地页面" }

    func isNewer(than other: Tool) -> Bool {
        let left = Tool.parseDate(updatedAt)
        let right = Tool.parseDate(other.updatedAt)
        if let left, let right { return left > right }
        return updatedAt > other.updatedAt
    }

    static func isoNow() -> String {
        let formatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return formatter.string(from: Date())
    }

    static func parseDate(_ text: String) -> Date? {
        let withFraction = ISO8601DateFormatter()
        withFraction.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        if let date = withFraction.date(from: text) { return date }
        let plain = ISO8601DateFormatter()
        plain.formatOptions = [.withInternetDateTime]
        return plain.date(from: text)
    }
}
