# TinyShell 2.1.0

> 发布日期：2026-12-10。Windows 5.19 MB 单文件；Android 继续用 1.0.0。

## 这版做了什么

对照 Pake、PakePlus、WebCatalog、marcStar、Ferdium 等同类项目，把 TinyShell 明显缺的三项补上：

- **卡片级缩放**：每张卡片可单独设 70%–200%，不跟随全局也能用。适合「同一个小工具字号想放大、另一个想缩小」的场景。
- **卡片级注入 CSS / JS**：图形界面写样式和脚本，存进 `tools.json` 的 `inject`，打开卡片时执行。隐藏广告位、切深色、补一段自动化脚本都不用重新打包。
- **外观面板**：6 种强调色、舒适 / 紧凑两种卡片密度、正常 / 减少两档动效。

顺带把商店从 12 条扩到 24 条，补 AI 与影音两类。

## 资产

| 文件 | 大小 | SHA-256 |
| --- | --- | --- |
| TinyShell-2.1.0.exe | 5,438,976 B | `8ce83bda7c3146e909b2ad2c4c250214fa42e72eef626b5a74ca34cbb51d7193` |
| TinyShell-2.1.0.zip | 5,125,701 B | `1bad8410c02887663e2876cf68890276e0f3f52d113c36590e57ad8b7eda658c` |
| TinyShell-1.0.0.apk | 3,017,744 B | `7402bb81d5b41ad8768c6661f0a28e41199f722eec4be544b2abd42630d15c46` |

## 升级说明

- 从 2.0.0 直接覆盖 exe 即可；`tools.json` 里没有 `zoom` / `inject` 字段的旧卡片按「跟随全局、不注入」处理。
- 自动更新清单 `latest.json` 已指向 2.1.0，下载后按 SHA-256 校验。
- 外观设置存在本机 WebView 配置目录，升级后保留；不想保留时点「恢复默认」。

## 已知边界

- 注入在打开卡片时执行，改完要重新打开该卡片。
- 注入不是完整广告拦截器，复杂站点可能被 CSP 限制。
- 外观设置不参与 WebDAV 同步，不随工具包导出。
- Android 1.0.0 与 macOS / Linux 0.7.4 未同步本轮能力。

详见 [Windows 2.1.0 实测记录](windows-2.1.0-verification.md) 与 [同类项目对比](comparison.md)。