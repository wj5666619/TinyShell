import SwiftUI

@MainActor
struct ToolEditorView: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject var store: ToolStore
    let tool: Tool?

    @State private var name: String
    @State private var description: String
    @State private var kind: String
    @State private var location: String
    @State private var icon: String
    @State private var color: String
    @State private var error: String?

    init(store: ToolStore, tool: Tool?) {
        self.store = store
        self.tool = tool
        _name = State(initialValue: tool?.name ?? "")
        _description = State(initialValue: tool?.description ?? "")
        _kind = State(initialValue: tool?.kind ?? Tool.online)
        _location = State(initialValue: tool?.location ?? "")
        _icon = State(initialValue: tool?.icon ?? "")
        _color = State(initialValue: tool?.color ?? "#4F9BFF")
    }

    var body: some View {
        NavigationStack {
            Form {
                Section("基本信息") {
                    TextField("名称，最多 40 字", text: $name)
                        .textInputAutocapitalization(.never)
                    TextField("说明，最多 160 字", text: $description, axis: .vertical)
                        .lineLimit(2...4)
                    Picker("类型", selection: $kind) {
                        Text("在线网页").tag(Tool.online)
                        Text("本地页面").tag(Tool.local)
                    }
                }

                Section {
                    TextField(kind == Tool.online ? "https://example.com" : "tools/notes/index.html", text: $location)
                        .textInputAutocapitalization(.never)
                        .keyboardType(.URL)
                        .autocorrectionDisabled()
                } header: {
                    Text(kind == Tool.online ? "网页地址" : "本地页面路径")
                } footer: {
                    Text(kind == Tool.online ? "iOS 出于系统限制，在线工具只接受 https。"
                                             : "路径相对于应用内置 WebApp 目录，例如 tools/notes/index.html。")
                }

                Section("外观") {
                    TextField("图标地址，留空自动取网站图标", text: $icon)
                        .textInputAutocapitalization(.never)
                        .keyboardType(.URL)
                        .autocorrectionDisabled()
                    TextField("颜色 #RRGGBB", text: $color)
                        .textInputAutocapitalization(.characters)
                        .autocorrectionDisabled()
                    HStack {
                        Text("预览")
                        Spacer()
                        Circle()
                            .fill(Color(hex: validColor ? color : "#4F9BFF"))
                            .frame(width: 22, height: 22)
                    }
                }
            }
            .scrollContentBackground(.hidden)
            .background(Color(hex: "#0A0C0F"))
            .navigationTitle(tool == nil ? "添加工具" : "编辑工具")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("取消") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("保存") { save() }
                }
            }
            .alert("无法保存", isPresented: Binding(
                get: { error != nil },
                set: { if !$0 { error = nil } }
            )) {
                Button("知道了", role: .cancel) {}
            } message: {
                Text(error ?? "")
            }
        }
        .preferredColorScheme(.dark)
    }

    private var validColor: Bool {
        color.range(of: "^#[0-9A-Fa-f]{6}$", options: .regularExpression) != nil
    }

    private func save() {
        let trimmedName = name.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedDescription = description.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedLocation = location.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedIcon = icon.trimmingCharacters(in: .whitespacesAndNewlines)

        guard !trimmedName.isEmpty, trimmedName.count <= 40 else {
            error = "名称不能为空，且最多 40 个字符。"
            return
        }
        guard trimmedDescription.count <= 160 else {
            error = "说明最多 160 个字符。"
            return
        }
        guard !trimmedLocation.isEmpty else {
            error = "请填写网页地址或本地页面路径。"
            return
        }
        if kind == Tool.online {
            guard let url = URL(string: trimmedLocation),
                  url.scheme?.lowercased() == "https",
                  url.host != nil else {
                error = "在线工具必须是完整的 https 地址。"
                return
            }
        } else {
            let draft = Tool(
                name: trimmedName,
                kind: Tool.local,
                location: trimmedLocation,
                color: color
            )
            guard store.localURL(for: draft) != nil else {
                error = "应用内置 WebApp 目录里找不到这个文件。"
                return
            }
        }
        guard validColor else {
            error = "颜色必须是 #RRGGBB 格式。"
            return
        }
        if !trimmedIcon.isEmpty,
           !trimmedIcon.hasPrefix("https://"),
           !trimmedIcon.hasPrefix("data:image/") {
            error = "图标地址必须是 https 或 data:image。iOS 会阻止明文 http 图片。"
            return
        }

        let saved = Tool(
            id: tool?.id ?? UUID().uuidString,
            name: trimmedName,
            description: trimmedDescription,
            kind: kind,
            location: trimmedLocation,
            color: color.uppercased(),
            icon: trimmedIcon,
            updatedAt: Tool.isoNow(),
            deleted: false,
            order: tool?.order ?? store.nextOrder(),
            extras: tool?.extras ?? [:]
        )
        store.upsert(saved)
        dismiss()
    }
}


