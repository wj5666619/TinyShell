import SwiftUI
import VisionKit

private enum HomeRoute: Identifiable {
    case add
    case edit(Tool)
    case open(Tool)
    case sync

    var id: String {
        switch self {
        case .add: return "add"
        case .edit(let tool): return "edit-\(tool.id)"
        case .open(let tool): return "open-\(tool.id)"
        case .sync: return "sync"
        }
    }
}

@MainActor
struct HomeView: View {
    @ObservedObject var store: ToolStore
    @StateObject private var sync = SyncController()
    @State private var route: HomeRoute?
    @State private var query = ""
    @State private var pendingDelete: Tool?
    @State private var alert: String?
    @State private var scanning = false

    private var visibleTools: [Tool] {
        store.tools
            .filter { !$0.deleted }
            .filter {
                query.isEmpty || ($0.name + " " + $0.description).localizedCaseInsensitiveContains(query)
            }
            .sorted {
                let left = $0.order ?? Int.max
                let right = $1.order ?? Int.max
                if left != right { return left < right }
                return $0.name.localizedStandardCompare($1.name) == .orderedAscending
            }
    }

    var body: some View {
        NavigationStack {
            ZStack {
                Color(hex: "#0A0C0F").ignoresSafeArea()
                if visibleTools.isEmpty {
                    emptyState
                } else {
                    ScrollView {
                        LazyVStack(spacing: 10) {
                            ForEach(visibleTools) { tool in
                                Button {
                                    route = .open(tool)
                                } label: {
                                    ToolCard(tool: tool)
                                }
                                .buttonStyle(.plain)
                                .contextMenu {
                                    Button {
                                        route = .edit(tool)
                                    } label: {
                                        Label("编辑", systemImage: "pencil")
                                    }
                                    Button(role: .destructive) {
                                        pendingDelete = tool
                                    } label: {
                                        Label("删除", systemImage: "trash")
                                    }
                                }
                            }
                        }
                        .padding(.horizontal, 16)
                        .padding(.vertical, 12)
                    }
                }
            }
            .navigationTitle("小壳")
            .navigationBarTitleDisplayMode(.inline)
            .searchable(text: $query, placement: .navigationBarDrawer(displayMode: .always), prompt: "搜索工具")
            .toolbar {
                ToolbarItem(placement: .topBarLeading) {
                    Button {
                        route = .sync
                    } label: {
                        Image(systemName: sync.isSyncing ? "arrow.triangle.2.circlepath" : "icloud")
                    }
                    .accessibilityLabel("配置同步")
                }
                ToolbarItemGroup(placement: .topBarTrailing) {
                    Button {
                        guard DataScannerViewController.isSupported else {
                            alert = "这台设备不支持相机扫码，请改用添加工具手动填写。"
                            return
                        }
                        scanning = true
                    } label: {
                        Image(systemName: "qrcode.viewfinder")
                    }
                    .accessibilityLabel("扫码添加工具")

                    Button {
                        route = .add
                    } label: {
                        Image(systemName: "plus")
                    }
                    .accessibilityLabel("添加工具")
                }
            }
            .safeAreaInset(edge: .bottom) {
                HStack(spacing: 8) {
                    Circle()
                        .fill(sync.error == nil ? Color(hex: "#2DD4BF") : Color(hex: "#FF7A6B"))
                        .frame(width: 6, height: 6)
                    Text(sync.status)
                        .font(.footnote)
                        .foregroundStyle(Color(hex: "#8B98A5"))
                    Spacer()
                    Text("v0.9.0")
                        .font(.caption2.monospacedDigit())
                        .foregroundStyle(Color(hex: "#6D7A87"))
                }
                .padding(.horizontal, 16)
                .padding(.vertical, 10)
                .background(.ultraThinMaterial)
            }
            .sheet(item: $route) { route in
                switch route {
                case .add:
                    ToolEditorView(store: store, tool: nil)
                case .edit(let tool):
                    ToolEditorView(store: store, tool: tool)
                case .open(let tool):
                    ToolWebSheet(tool: tool, store: store)
                case .sync:
                    SyncSettingsView(sync: sync, store: store)
                }
            }
            .sheet(isPresented: $scanning) {
                ToolScannerSheet { payload in
                    scanning = false
                    importQr(payload)
                }
                .ignoresSafeArea()
            }
            .alert("提示", isPresented: Binding(
                get: { alert != nil },
                set: { if !$0 { alert = nil } }
            )) {
                Button("知道了", role: .cancel) {}
            } message: {
                Text(alert ?? "")
            }
            .confirmationDialog(
                "删除“\(pendingDelete?.name ?? "")”？",
                isPresented: Binding(
                    get: { pendingDelete != nil },
                    set: { if !$0 { pendingDelete = nil } }
                ),
                titleVisibility: .visible
            ) {
                Button("删除", role: .destructive) {
                    if let tool = pendingDelete { store.delete(tool) }
                    pendingDelete = nil
                }
                Button("取消", role: .cancel) { pendingDelete = nil }
            } message: {
                Text("会在同步包里保留 30 天墓碑，其他设备不会把它复活。")
            }
        }
        .onOpenURL { url in
            handleOpenURL(url)
        }
        .preferredColorScheme(.dark)
    }

    private func handleOpenURL(_ url: URL) {
        guard url.scheme?.lowercased() == "tinyshell",
              let components = URLComponents(url: url, resolvingAgainstBaseURL: false),
              let raw = components.queryItems?.first(where: { $0.name == "url" })?.value,
              let target = URL(string: raw),
              let scheme = target.scheme?.lowercased(),
              scheme == "http" || scheme == "https" else {
            alert = "这个链接里没有可用的网页地址。"
            return
        }
        let rawName = (components.queryItems?.first(where: { $0.name == "name" })?.value ?? "")
            .trimmingCharacters(in: .whitespacesAndNewlines)
        let name = String((rawName.isEmpty ? (target.host ?? "手机分享") : rawName).prefix(40))
        let existing = store.tools.first(where: {
            $0.kind == Tool.online && $0.location.caseInsensitiveCompare(raw) == .orderedSame && !$0.deleted
        })
        if existing != nil {
            alert = "「\(name)」已经在卡片里了。"
            return
        }
        let tool = Tool(
            name: name,
            description: "从手机分享打开",
            location: raw,
            color: "#2DD4BF",
            icon: "",
            order: store.nextOrder()
        )
        store.upsert(tool)
        alert = "已添加「\(name)」。"
    }

    private func importQr(_ payload: String) {
        guard let data = payload.data(using: .utf8),
              let parsed = try? JSONSerialization.jsonObject(with: data),
              let object = parsed as? [String: Any],
              object["type"] as? String == "tinyshell.tool",
              let rawUrl = object["url"] as? String,
              let url = URL(string: rawUrl),
              let scheme = url.scheme?.lowercased(),
              scheme == "http" || scheme == "https" else {
            alert = "这不是小壳的工具二维码，或二维码里没有可用的网页地址。"
            return
        }

        let rawName = (object["name"] as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        let name = String((rawName.isEmpty ? (url.host ?? "扫码工具") : rawName).prefix(40))
        let description = String((object["description"] as? String ?? "")
            .trimmingCharacters(in: .whitespacesAndNewlines).prefix(160))
        let icon = (object["icon"] as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        let rawColor = (object["color"] as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        let color = rawColor.range(of: "^#[0-9A-Fa-f]{6}$", options: .regularExpression) != nil
            ? rawColor.uppercased()
            : "#4F9BFF"

        if let existing = store.tools.first(where: {
            $0.kind == Tool.online && $0.location.caseInsensitiveCompare(rawUrl) == .orderedSame && !$0.deleted
        }) {
            var tool = existing
            tool.name = name
            tool.description = description
            tool.icon = icon
            tool.color = color
            tool.updatedAt = Tool.isoNow()
            store.upsert(tool)
            alert = "已用二维码里的信息更新「\(name)」。"
            return
        }

        let tool = Tool(
            name: name,
            description: description,
            location: rawUrl,
            color: color,
            icon: icon,
            order: store.nextOrder()
        )
        store.upsert(tool)
        alert = "已添加「\(name)」。"
    }

    private var emptyState: some View {
        VStack(spacing: 12) {
            Image(systemName: "square.grid.2x2")
                .font(.system(size: 30))
                .foregroundStyle(Color(hex: "#2DD4BF"))
            Text(query.isEmpty ? "还没有工具卡片" : "没有匹配的工具")
                .font(.headline)
                .foregroundStyle(.white)
            Text(query.isEmpty ? "点右上角 +，把常用网页收进来。" : "换个关键词试试。")
                .font(.footnote)
                .foregroundStyle(Color(hex: "#8B98A5"))
        }
        .padding(30)
    }
}

private struct ToolCard: View {
    let tool: Tool

    var body: some View {
        HStack(spacing: 14) {
            ToolIconView(tool: tool)
            VStack(alignment: .leading, spacing: 4) {
                Text(tool.name)
                    .font(.system(size: 17, weight: .semibold))
                    .foregroundStyle(.white)
                    .lineLimit(1)
                if !tool.description.isEmpty {
                    Text(tool.description)
                        .font(.system(size: 12))
                        .foregroundStyle(Color(hex: "#8B98A5"))
                        .lineLimit(2)
                }
                Text(tool.subtitle)
                    .font(.system(size: 10))
                    .foregroundStyle(Color(hex: "#2DD4BF"))
            }
            Spacer(minLength: 8)
            Image(systemName: "chevron.right")
                .font(.system(size: 11, weight: .semibold))
                .foregroundStyle(Color(hex: "#4A5663"))
        }
        .padding(14)
        .background(Color(hex: "#11151A"))
        .overlay(
            RoundedRectangle(cornerRadius: 18, style: .continuous)
                .stroke(Color(hex: "#26303A"), lineWidth: 1)
        )
        .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
    }
}


