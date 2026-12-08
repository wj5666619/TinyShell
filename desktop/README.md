# 小壳桌面壳（Tauri 0.7.4）

0.7 把 Windows 版的工作台搬到了 **Tauri 2**：同一套 `app/home.html` 界面，Rust 宿主管工具库、窗口、WebDAV 同步。0.7.4 补齐 `Ctrl+K` 命令面板、`Ctrl+Alt+R` 阅读模式和在线工具状态点，并保留 0.7.3 的托盘、全局热键、单实例、退出恢复与桌面快捷方式。

## 现在能做什么

- 复用 0.5 的工作台界面：卡片、搜索、在线/本地分组、添加/编辑/删除。
- 每个工具一个独立窗口，关闭窗口不影响工作台；同一张卡再次点开会聚焦原窗口。
- 本地页面走 `WebviewUrl::App`，在线网页走 `WebviewUrl::External`。
- 工具库写入 Tauri 应用数据目录的 `tools.json`，`.tmp` 写入、`.bak` 备份后替换。
- WebDAV 同步：与 Windows/Android 共用 `schema: 2`，按 `id` + `updatedAt` 合并，删除墓碑保留 30 天；412 重试 3 次。
- 密码存系统密钥库（Windows Credential Manager / macOS Keychain / Linux Secret Service），`sync-config.json` 不写明文。
- 检查更新：读取 1.0 统一清单，按 `windows-tauri-x64` / `macos-x64` / `macos-arm64` / `linux-x64` 取资产。
- 自动更新：下载后校验大小与 SHA-256；Windows 便携版和 Linux AppImage 退出后替换并重启，macOS 打开已校验的 DMG，安装版或不可写目录回退到下载页。
- 单实例：第二次启动不会开第二个进程，只把已有工作台唤到前面。
- 托盘：托盘菜单「显示工作台 / 退出小壳」，左键托盘图标也会显示工作台。
- 全局热键：`Ctrl+Shift+Alt+T` 显示工作台；可在 `main.rs` 的 `SHOW_SHORTCUT` 改。
- 退出恢复：工具窗口 id 写入 `open-windows.json`；下次启动自动重开，`--no-restore` 可跳过。
- 快捷方式：macOS 生成桌面 `.command`，Linux 生成 `~/Desktop/小壳 - 名称.desktop`，都带 `--open-tool id`；Windows 继续用原生版。
- 命令面板：`Ctrl+K` 在首页打开，搜索动作与工具卡片，上下键选择、Enter 执行；工具页触发会先显示主窗口再打开。
- 阅读模式：在线工具页 `Ctrl+Alt+R` 用 Readability 提取正文，替换为深色阅读视图；再按一次恢复原网页。
- 在线状态点：首页启动检查一次，之后每 5 分钟复检；绿=可访问，黄=需要登录或拒绝访问，红=无法连接。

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
  src/reader.js            Tauri 阅读模式注入脚本
  tauri.conf.json          frontendDist 指向 ../../app
  capabilities/default.json    主窗口权限
  capabilities/tool-windows.json  外网工具窗口的最小权限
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

## 0.7.4 的边界

- **没有每工具独立 Cookie 仓**：Tauri 的多窗口共享应用级 WebView 会话；0.7 只做“独立窗口”，不做 Windows 那种每工具 WebView2 profile。需要严格隔离时继续用 Windows 原生版。
- **独立窗口不是标签页**：没有顶部标签栏；本轮补的是退出恢复窗口、单实例、托盘和全局热键。
- **快捷方式是启动器，不是真正的应用包**：macOS 是 `.command`，Linux 是 `.desktop`；没有图标自定义和签名。Windows 原生版的 `.lnk` 仍更完整。
- **没有单页 EXE**：`exportExe` 仍只支持 Windows 原生版；Tauri 版不会假装生成 ELF / Mach-O 单文件。
- **自动更新边界**：Windows 便携版、Linux AppImage 可自动替换；Windows 安装版若不具写权限、Linux deb 与 macOS 仍走下载页或 DMG 手动安装。
- **托盘/热键依赖桌面环境**：Linux 需要 AppIndicator（CI 已装 `libappindicator3-dev`）；无托盘的环境仍可用热键或直接启动。
- **命令只对本地窗口全量开放**：`main` 拿 `core:default` 与 `allow-tiny-call`；外网 `tool-*` 窗口单独拿 `tool-windows` capability，只有 `allow-tiny-call`，且 `tiny_call` 只放行 `toggleReader` 与 `commandPalette`。外网工具页调用 `saveTool` 会被 Rust 侧拒绝。
- **阅读模式只支持在线页面**：本地 `WebviewUrl::App` 页面不显示入口；快捷键是 `Ctrl+Alt+R`，不是被 WebView2 占用的 `Ctrl+Shift+R`。
- **WebDAV 已在本机模拟服务做过端到端测试**：Basic Auth、GET/PUT、ETag 与按 id 合并通过；未接坚果云 / Nextcloud 等真实服务，412 竞态分支也未实际触发。Linux 无 Secret Service 时保存密码会失败并提示。

## 验证记录

- `cargo check`、`cargo test`、`cargo build --release` 通过（Tauri 0.7.4，Windows x64）。
- 13 个单元测试通过：远端较新覆盖、远端较旧不覆盖、30 天墓碑清理、URL/本地路径校验、版本号比较、SHA-256 格式、平台清单优先/旧格式回退/缺平台资产、更新文件名、下载大小/哈希、Windows 替换脚本。
- Windows 实机：单实例启动只保留一个进程；第二实例带 `--open-tool caoliao` 复用首实例并打开草料窗口；强制结束后重启，`open-windows.json` 恢复草料窗口；模拟 `Ctrl+Shift+Alt+T` 后前台窗口切换到小壳主窗口。
- 0.7.4 实机：4 个在线工具状态点 HTTP 200；主窗口命令面板 10 项；TinyPNG 页 `Ctrl+Alt+R` 可进入和退出阅读模式；工具页 `Ctrl+K` 回主窗口打开面板；外网工具页 `saveTool` 被拒绝。详见 `docs/tauri-0.7.4-verification.md`。
- macOS / Linux 由 CI 构建；macOS 任务使用 `macos-15-intel`，Linux 任务使用 `ubuntu-22.04`，不在本机运行。
- 托盘图标与 macOS / Linux 桌面快捷方式尚未在对应真机截图验证；代码路径已通过 Windows 编译。



