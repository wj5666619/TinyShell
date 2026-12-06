# 小壳桌面壳（Tauri 0.7.2）

0.7 把 Windows 版的工作台搬到了 **Tauri 2**：同一套 `app/home.html` 界面，Rust 宿主管工具库、窗口、WebDAV 同步。目标是让 macOS 与 Linux 也能用上小壳，而不是重写一套 UI。

## 现在能做什么

- 复用 0.5 的工作台界面：卡片、搜索、在线/本地分组、添加/编辑/删除。
- 每个工具一个独立窗口，关闭窗口不影响工作台；同一张卡再次点开会聚焦原窗口。
- 本地页面走 `WebviewUrl::App`，在线网页走 `WebviewUrl::External`。
- 工具库写入 Tauri 应用数据目录的 `tools.json`，`.tmp` 写入、`.bak` 备份后替换。
- WebDAV 同步：与 Windows/Android 共用 `schema: 2`，按 `id` + `updatedAt` 合并，删除墓碑保留 30 天；412 重试 3 次。
- 密码存系统密钥库（Windows Credential Manager / macOS Keychain / Linux Secret Service），`sync-config.json` 不写明文。
- 检查更新：读取 1.0 统一清单，按 `windows-tauri-x64` / `macos-x64` / `macos-arm64` / `linux-x64` 取资产。
- 自动更新：下载后校验大小与 SHA-256；Windows 便携版和 Linux AppImage 退出后替换并重启，macOS 打开已校验的 DMG，安装版或不可写目录回退到下载页。

## 构建

Windows（需要 VS 2022 Build Tools 与 WebView2）：

```powershell
cd desktop\src-tauri
cargo build --release
# 产物：desktop\src-tauri\target\release\tinyshell-desktop.exe
```

Linux（Ubuntu 22.04 依赖）：

```bash
sudo apt-get install -y libwebkit2gtk-4.1-dev libappindicator3-dev librsvg2-dev patchelf libgtk-3-dev
cd desktop
cargo install tauri-cli --version "^2" --locked
cargo tauri build --bundles deb,appimage
```

macOS：

```bash
cd desktop
cargo install tauri-cli --version "^2" --locked
cargo tauri build --bundles dmg
```

`../.github/workflows/desktop.yml` 提供 GitHub Actions 的 Windows / Linux / macOS Intel 三路构建（macOS 使用 `macos-15-intel`），手动触发或推 `v*-desktop` 标签。

## 结构

```
app/home.html              共用工作台（Windows 0.5 与 Tauri 0.7 共用）
app/bridge-tauri.js        Tauri 的 window.tiny 适配层
desktop/src-tauri/         Rust 宿主
  src/main.rs              tiny_call 分发、工具库、窗口、WebDAV
  tauri.conf.json          frontendDist 指向 ../../app
  capabilities/default.json
desktop/package.json       仅用于本地 Tauri CLI
```

`window.tiny` 在 Tauri 里只做一次 `invoke('tiny_call', { method, args })`，方法名和参数与 Windows 的 `bridge.js` 保持一致：

```js
api.openTool('caoliao');
api.saveTool({ name, kind, location, description, icon, color });
api.syncNow();
```

## 数据目录

- Windows：`%APPDATA%\com.wj5666619.tinyshell`
- macOS：`~/Library/Application Support/com.wj5666619.tinyshell`
- Linux：`~/.local/share/com.wj5666619.tinyshell`

文件：`tools.json`、`tools.json.bak`、`sync-config.json`；密码在系统密钥库。

## 0.7 的边界

这是跨平台第一版，不假装和 Windows 0.5 完全等价：

- **没有每工具独立 Cookie 仓**：Tauri 的多窗口共享应用级 WebView 会话，0.7 只做“独立窗口”，不做 Windows 那种每工具 WebView2 profile。需要严格隔离时继续用 Windows 0.5。
- **独立窗口不是标签页**：0.7 没有顶部标签栏、标签恢复和托盘。
- **没有快捷方式 / 单页 EXE**：`createShortcut` 与 `exportExe` 会明确报“当前平台不支持”，不会假装成功。
- **自动更新边界**：Windows 便携版、Linux AppImage 可自动替换；Windows 安装版若不具写权限、Linux deb 与 macOS 仍走下载页或 DMG 手动安装。
- **没有单实例**：重复启动会开两个进程。
- **0.7 的 Tauri 命令只对本地窗口开放**：capability 只声明 `main`，`tiny_call` 还会校验调用窗口来源；外网工具页直接 `invoke` 会被 ACL 拒绝，避免网页获得本地能力。
- **WebDAV 已在本机模拟服务做过端到端测试**：Basic Auth、GET/PUT、ETag 与按 id 合并通过；未接坚果云 / Nextcloud 等真实服务，412 竞态分支也未实际触发。Linux 无 Secret Service 时保存密码会失败并提示。

## 验证记录

- `cargo check`、`cargo build --release` 通过。
- 13 个单元测试通过：远端较新覆盖、远端较旧不覆盖、30 天墓碑清理、URL/本地路径校验、版本号比较、SHA-256 格式、平台清单优先/旧格式回退/缺平台资产、更新文件名、下载大小/哈希、Windows 替换脚本。
- Windows 实机打开工作台、草料二维码在线页、便签本地页均成功。
- 通过 WebView2 调试端口调用 `window.tiny`，验证新增卡片、重启后持久化、删除卡片、恢复内置列表。
- 本机模拟 WebDAV 服务端到端验证：保存配置、密钥库密码、首次 PUT、远端新增合并、删除墓碑同步均成功。
- macOS/Linux 由 CI 构建；macOS 任务使用 `macos-15-intel`，Linux 任务使用 `ubuntu-22.04`，不在本机运行。



