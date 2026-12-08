# Windows 2.0.0 验证记录

日期：2026-12-08
构建：`pwsh -NoProfile -ExecutionPolicy Bypass -File build.ps1`
产物：`dist/TinyShell.exe`，5,433,344 B，内置 `webapp.zip` 约 3774.4 KB。
SHA-256：`4aad8a8f45a9b7bcf814bca471f199a1f7a723e4d9a810ea916842739c0299e2`。

UI 验证使用隔离实例 `D:\myq\TinyShell\tmp-20-test`，带 `portable.flag` 与 `--no-single-instance`，通过 `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9333` 暴露 CDP，再用 Node 内置 WebSocket 调 `Runtime.evaluate` / `Page.captureScreenshot`。

## 工具商店

- 打开商店：12 张卡、5 个分类。
- 安装第一项：工具数 14→15，按钮从「加入工作台」变为「已在工作台」。
- 写回 `tools.json`，新卡带 `Badge="商店"`。
- 截图：`windows-2.0-store.png`、`windows-2.0-install.png`。

## 场景

- `openScene('scene-focus')` 返回 `opened=2, missing=[]`。
- 首页场景条四项可点击。

## 按站点权限与审计

- 保存 `example.com geolocation=deny`。
- 在 `https://example.com/` 调用 `navigator.geolocation.getCurrentPosition`，返回 `denied:1`。
- 审计记录：`host=example.com`、`key=geolocation`、`policy=deny`、`result=deny`、`source=site:example.com`。
- 截图：`windows-2.0-permissions.png`。

## 同步历史

- 放入 `sh-test` 快照后，`listSyncHistory` 返回 1 条。
- `restoreSyncHistory('sh-test')` 返回 `restored=1`，工具列表恢复为快照中的「恢复测试」。
- 截图：`windows-2.0-sync-history.png`。

## 扫码互传

- `api.shareQr('caoliao')` 返回 `name=草料二维码`。
- payload 以 `{"type":"tinyshell.link"...` 开头，包含 `name/url`，不含登录态。
- dataUri 正常，可在弹窗显示。

## 离线工作台

- 打开草料二维码后日志出现 `offline cache: caoliao`。
- `listOfflineCache` 返回 `caoliao / 草料二维码 / 草料二维码生成器 / https://cli.im/ / 22:22 / 9771 bytes`。
- `openOfflineCache('caoliao')` 返回 `cache-caoliao`。

## 首页

- 15 张卡（安装商店第一项后）、商店按钮、四个场景、页脚 `v2.0.0`。
- 截图：`windows-2.0-home.png`。

## 边界

- 同步冲突只用本地快照验证，未用真实 WebDAV 双端并发写入复现。
- 离线缓存依赖 Readability，复杂 Web 应用可能抽不到正文。
- macOS / Linux Tauri 壳未同步 2.0 功能。
