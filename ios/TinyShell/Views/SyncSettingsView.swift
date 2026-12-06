import SwiftUI

@MainActor
struct SyncSettingsView: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject var sync: SyncController
    @ObservedObject var store: ToolStore

    @State private var address: String
    @State private var username: String
    @State private var password: String

    init(sync: SyncController, store: ToolStore) {
        self.sync = sync
        self.store = store
        _address = State(initialValue: sync.config.address)
        _username = State(initialValue: sync.config.username)
        _password = State(initialValue: sync.password)
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    TextField("https://dav.example.com/tinyshell.json", text: $address)
                        .textInputAutocapitalization(.never)
                        .keyboardType(.URL)
                        .autocorrectionDisabled()
                    TextField("用户名", text: $username)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                    SecureField("密码", text: $password)
                } header: {
                    Text("WebDAV")
                } footer: {
                    Text("与桌面、Android 共用同一个 tools.json。密码只写入 iOS 钥匙串，不进入配置文件。")
                }

                Section {
                    Button {
                        sync.save(address: address, username: username, password: password)
                        Task { await sync.sync(store: store) }
                    } label: {
                        HStack {
                            if sync.isSyncing {
                                ProgressView().controlSize(.small)
                            }
                            Text(sync.isSyncing ? "正在同步…" : "保存并立即同步")
                        }
                    }
                    .disabled(sync.isSyncing)

                    Button("只保存设置") {
                        sync.save(address: address, username: username, password: password)
                        dismiss()
                    }
                }

                Section("状态") {
                    Text(sync.status)
                        .foregroundStyle(Color(hex: "#8B98A5"))
                    if let error = sync.error {
                        Text(error)
                            .foregroundStyle(Color(hex: "#FF7A6B"))
                    }
                }
            }
            .scrollContentBackground(.hidden)
            .background(Color(hex: "#0A0C0F"))
            .navigationTitle("配置同步")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("关闭") { dismiss() }
                }
            }
        }
        .preferredColorScheme(.dark)
    }
}


