# Tauri 0.7.4 验证记录

日期：2026-12-07
版本：Tauri 桌面壳 0.7.4
环境：Windows 11，WebView2，Release 构建

## 本版目标

把 Windows 1.5.0 的三项能力同步到 Tauri 桌面壳：`Ctrl+K` 命令面板、在线工具阅读模式、工具卡片连通状态点。

## 实现内容

- `main.rs` 新增 `checkTools`、`toggleReader`、`commandPalette` 三个 `tiny_call` 方法。
- 状态检查：阻塞 `reqwest` 客户端，10 秒超时，HEAD 遇 403/405/501 回退 GET，线程并发；返回 `{id,status,code,ms,error}`。
- 阅读模式：仅允许 `tool-*` 窗口和 http/https 页面；首次注入 `Readability.js + reader.js`，再次切换调用 `webview.reload()` 恢复。
- 工具窗口通过 `initialization_script` 注入 `Ctrl+Alt+R` 与 `Ctrl+K` 键盘处理。
- `app/bridge-tauri.js` 增加 `checkTools`、`toggleReader`、`commandPalette`。
- 新增 `desktop/src-tauri/src/reader.js`。

## ACL 修复

此前工具窗口调用 `tiny_call` 返回 `Command tiny_call not allowed by ACL`。原因是外网页面属于 remote origin，默认 capability 只覆盖 local 页面，并且自定义命令没有显式 app 权限。

最终权限拆成两份：

- `capabilities/default.json`：只覆盖 `main` 本地窗口，保留 `core:default` 和 `allow-tiny-call`。
- `capabilities/tool-windows.json`：只覆盖 `tool-*` 外网窗口，`local: false`，`remote.urls` 为 `https://*` 与 `http://*`，权限只有 `allow-tiny-call`。
- 新增 `permissions/tiny-call.toml`，只允许 `tiny_call` 一个命令。

这样外网工具页不能直接使用 `core:default` 里的窗口、菜单、托盘等命令；`tiny_call` 内部仍按窗口来源二次限制，只放行 `toggleReader` 与 `commandPalette`。

## 实测结果

用 WebView2 远程调试端口 9223，通过 CDP 执行页面脚本。

- 主窗口 4 个在线工具状态点全部 `is-ok`，HTTP 200，耗时 166 / 1758 / 300 / 921 ms。
- 主窗口命令面板：`window.tinyPalette.open()` 返回 `{"open":true,"items":10}`。
- 工具窗口注入状态：`{"keys":true,"tauri":true,"reader":false}`。
- `toggleReader` 首次返回 `{"on":true}`，页面出现 `#tinyshell-reader`，标题为 `TinyPNG – Image Compressor: AVIF, JPEG XL, WebP, PNG, JPEG`。
- 再次 `toggleReader` 返回 `{"on":false}`，4 秒后 `#tinyshell-reader` 消失，原网页导航恢复。
- 合成 `KeyboardEvent` 触发 `Ctrl+Alt+R` 可进入和退出阅读模式。
- 工具页合成 `Ctrl+K` 后，主窗口命令面板打开，10 项可执行项。
- 外网工具页调用 `saveTool` 被拒绝，返回「外部网页不能调用小壳桌面接口」。

## 构建与产物

- `cargo test`：13 项全部通过。
- `cargo build --release`：通过。
- 可执行文件：`desktop/src-tauri/target/release/tinyshell-desktop.exe`
- 大小：15,234,048 B
- SHA-256：`06fd1aceeda8107e3570dac8df1edff9a916959b809a6b9e98622abe853c6e9b`
- 截图：`docs/tauri-0.7.4.png`、`docs/tauri-0.7.4-palette.png`

## 尚未完成

- 0.7.4 的 NSIS / DMG / deb / AppImage 尚未构建和上传。
- 键盘测试使用合成事件，未做物理按键测试。
- macOS / Linux 未在真机验证。
- Android 0.8.1 的 `checkTools`、`toggleReader` 和命令入口尚未实现。
