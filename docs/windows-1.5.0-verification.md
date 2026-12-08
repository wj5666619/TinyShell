# Windows 1.5.0 校验记录

日期：2026-12-07

## 构建

- 命令：`.\build.ps1`
- 产物：`dist/TinyShell.exe`，1,359,360 B
- 内置网页包：209.3 KB，已包含 `Readability.js` 与 `Readability.LICENSE.txt`
- SHA-256：`8475a8fa7213a420e6e63c155b62bfc2a6853ea8c845e7a1bcbc9a4a75d438e3`

## 实测

| 项目 | 结果 |
| --- | --- |
| 首页状态点 | 启动后出现 4 个在线工具的状态点，本地页面不显示状态点 |
| 手动刷新状态 | 命令面板执行「刷新工具状态」后，草料二维码、TinyPNG、Excalidraw、Photopea 均变为绿色 |
| Ctrl+K（首页） | 命令面板打开，显示 4 个动作 + 6 个工具，共 10 项 |
| 命令面板搜索 | 输入 `tiny` 后只剩 TinyPNG；按 Enter 成功打开 TinyPNG 标签 |
| Ctrl+K（工具页） | 在 TinyPNG 页按 `Ctrl+K` 回到首页并打开命令面板 |
| 阅读模式进入 | TinyPNG 页按 `Ctrl+Alt+R`，进入深色正文视图，标题与熊猫图片保留 |
| 阅读模式退出 | 再按 `Ctrl+Alt+R`，恢复原网页与顶部导航 |
| 版本号 | 首页页脚显示 `v1.5.0` |

## 已知边界

- 阅读模式只有 `Ctrl+Alt+R` 快捷键，没有工具栏按钮或右键菜单入口。
- 本地页面没有状态点；当前只检查在线工具的 HTTP 可达性。
- Android 0.8.1 与 Tauri 0.7.4 尚未补 `checkTools` / `toggleReader` 原生桥，共享首页的新 UI 在这两端暂不可用。
- 本包没有 Authenticode 签名；首次运行可能触发 SmartScreen。
- 更新清单在本记录生成时已切到 1.5.0；旧版本需等清单 CDN 刷新后才能检查到 1.5.0。
