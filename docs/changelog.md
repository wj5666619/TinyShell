# 更新日志

小壳的版本按「一次只解决一类问题」推进：先对比同类项目找差距，再实现、实测、发版，最后同步文档与站点。本页是**跨平台时间线索引**，每条只给一句话结论和入口；逐条改动、修复项与验证数据在 [CHANGELOG.md](https://github.com/wj5666619/TinyShell/blob/main/CHANGELOG.md)。

- 官网：<https://wj5666619.github.io/TinyShell/>
- 版本清单：<https://wj5666619.github.io/TinyShell/latest.json>
- 全部发布包：<https://github.com/wj5666619/TinyShell/releases>

![官网「更新日志」区块（截于 2.6.0，时间线条目结构未变）](site-2.6.0-changelog.png)

## 当前版本

| 平台 | 版本 | 形态 | 说明 |
| --- | --- | --- | --- |
| Windows | **4.0.0（AI 无头浏览器）** | `TinyShell.exe` 单文件 5.28 MB / 一键包 zip | 默认启动即无界面：CDP 9222 + 本地 HTTP 9333 + MCP；`--ui` 打开工作台（工作台形态冻结在 3.0.1） |
| Android | **1.0.0** | APK 2.88 MB | Kotlin + 原生 View，最低 Android 9 |
| iOS | **1.0** | SwiftUI 源码 | 仓库不含 `.ipa`，需用自己的 Team 签名 |
| macOS / Linux | **0.7.4** | Tauri 2 源码（已发布安装包为 0.7.2） | 跨平台预览，无单页 EXE |

## Windows 4.0.0（形态转向，2026-12-14）

同一个 exe 变成给 AI 用的无头浏览器，工作台不再加新功能：

- 不带参数启动即隐藏窗口、托盘常驻，同时开 CDP（9222）、本地 HTTP（9333）、MCP stdio 三条通道；`--ui` 回工作台。
- 截图与 PDF 走 DevTools 协议 `Page.captureScreenshot` / `Page.printToPDF`，窗口不可见也能出图；所有 WebView2 调用 `BeginInvoke` 回 UI 线程并串行化。
- 修复「本地版本高于清单」时误报「所有 N 个更新源均不可用」；启动自动检查失败不再弹托盘气泡。
- exe 5,532,160 B（5.28 MB）/ SHA-256 `55fb5879…`，一键包 5,152,281 B。构建记录见 `windows-4.0.0-verification.md`，说明见 `release-4.0.0.md`。

## Windows 3.0.1（补丁，2026-12-12）

只修 Bug，不加功能：

- 修复缩放越界（2.1–3.0）的卡片「能打开、改任何字段都报错」——加载时统一夹到 0.5–2.0，与保存校验、下拉范围对齐。
- 对比文档体积数字与状态纠正；`app/offline/` 加入 `.gitignore`；删除未引用的站点截图。
- exe 5,465,088 B（5.21 MB）/ SHA-256 `3388839b…`，一键包 5,118,046 B。构建记录见 `windows-3.0.1-verification.md`，说明见 `release-3.0.1.md`。

## Windows 3.0（最终功能版本，已封版）

### 3.0.0 — 收官：浅色主题、动效统一、快捷键一览、书签导入（2026-12-10）

`html[data-theme="light"]` 一套独立变量，外观面板给深色 / 浅色 / 跟随系统三档，浅色下强调色换深一档，176 处硬编码深色表面收成 `--panel` / `--rail` / `--line`；过渡时长与缓动收成 `--dur-fast` / `--dur` / `--dur-slow` 与 `--ease`，59 处统一走变量；按 `?` 弹出 9 条快捷键；浏览器导出的书签（HTML / JSON）可导入并按域名归一化去重（单次 120 张）。发布后不再加新功能，`latest.json` 随后停在 3.0.1 补丁，仓库保持公开。

- 发布说明：[release-3.0.0.md](release-3.0.0.md)
- 逐项实测：[windows-3.0-verification.md](windows-3.0-verification.md)


每个版本都有独立的发布说明与本地校验记录，链接指向本目录下的 Markdown。

### 2.7.0 — 搜索认域名了（2026-12-10）

卡片索引从「名称 + 说明」扩到全字段：id、所在空间名、在线 / 本地类型、URL 原文、域名、去掉 `www.` 的域名、路径与首段路径都进索引，输 `tinypng.com` 直接落到那张卡；查询按空格分词，每个词都要命中同一张卡；`Ctrl+K` 命令面板同规则；工具商店顶部新增搜索框，按名称 / 说明 / 分类 / 标签实时过滤，常显「命中 5 / 24」并带空态文案。
[发布说明](release-2.7.0.md) · [逐项实测](windows-2.7-verification.md) · [Release](https://github.com/wj5666619/TinyShell/releases/tag/v2.7.0)

### 2.6.0 — 视觉与交互打磨（2026-12-10）

不加新功能，只把已有界面做细：图标格按工具自身颜色混出深色底、卡片悬停抬 2px 带柔和投影与强调色外圈、分组标题滚动时吸顶成玻璃条、网格 / 列表切换淡入 200ms、命令面板选中项加 2px 强调色竖条、空搜索结果给「清空搜索」、侧栏无空间时给引导。全部动画跟随「减少动效」开关，构建只涨 1.5 KB。
[发布说明](release-2.6.0.md) · [逐项实测](windows-2.6-verification.md) · [Release](https://github.com/wj5666619/TinyShell/releases/tag/v2.6.0)

### 2.5.0 — 页内查找与空间悬停直开（2026-12-10）

工具页 `Ctrl+F` 浮出查找栏，输入即高亮全部命中、`Enter` / `Shift+Enter` 跳转、计数与 `Esc` 关闭，走 CSS Custom Highlight API，不往页面塞 `<mark>`；侧栏空间悬停出现箭头，点一下按顺序打开整组。Windows 下载第二跳从 jsDelivr 换成 raw 镜像，绕开 CDN 对 `.exe` 的 403。
[发布说明](release-2.5.0.md) · [逐项实测](windows-2.5-verification.md) · [Release](https://github.com/wj5666619/TinyShell/releases/tag/v2.5.0)

### 2.4.0 — 双视图与空间批量打开（2026-12-10）

顶栏一键在网格 / 列表间切换，列表一行一个工具、一屏十几个，保留置顶、状态点、未读角标和来源标签，选择记在本机 `tinyshell.look` 重启保持；空间右键「打开这一组」按侧栏顺序逐个打开，最多 8 个，超出给提示。
[发布说明](release-2.4.0.md) · [Release](https://github.com/wj5666619/TinyShell/releases/tag/v2.4.0)

### 2.3.1 — 空间分组修复（2026-12-10）

修掉空间改名后卡片归属不同步、拖动排序偶发错位、「未分组」计数不准；数据结构不变，旧客户端仍可读写同一份 `tools.json`。
[发布说明](release-2.3.1.md) · [Release](https://github.com/wj5666619/TinyShell/releases/tag/v2.3.1)

### 2.3.0 — 空间：给卡片建分组（2026-12-10）

侧栏可新建、改名、换色、删除空间并拖动排序；卡片拖到空间项或右键「移动到空间…」归档，删空间只把卡片变回「未分组」。空间存 `spaces` 字段，卡片仍是原来的 `group`，同步与旧版兼容。
[发布说明](release-2.3.0.md) · [Release](https://github.com/wj5666619/TinyShell/releases/tag/v2.3.0)

### 2.2.0 — 未读角标（2026-12-10）

工具页标题里的 `(3)`、`[5]` 变成首页卡片角标，超过 99 显示 `99+`，打开即清零；外观面板可一键关闭，`window.tiny.getUnread()` 供自定义面板取数。
[发布说明](release-2.2.0.md) · [发布列表](https://github.com/wj5666619/TinyShell/releases)

### 2.1.0 — 卡片定制与外观（2026-12-10）

每张卡单独设 70%–200% 缩放与注入时机，展开「高级定制」写 CSS / JS，存进 `tools.json`；外观面板给 6 种强调色、舒适 / 紧凑两种密度和减少动效；工具商店扩到 24 条。
[发布说明](release-2.1.0.md) · [Release](https://github.com/wj5666619/TinyShell/releases/tag/v2.1.0)

### 2.0.0 — 工具商店、场景与基础设施（2026-12-08）

24 个商店工具按图像 / 设计 / 开发 / 效率 / AI / 影音分类一键加入，四个场景一次打开一组；权限中心支持按站点覆盖并记录最近 60 条审计；同步检测双端冲突、保留 20 条快照可回滚；在线工具自动存离线正文；右键生成手机可扫的 `tinyshell.link` 二维码。
[发布说明](release-2.0.0.md) · [Release](https://github.com/wj5666619/TinyShell/releases/tag/v2.0.0)

### 1.9.0 — 一键建卡、权限中心与扫码（2026-12-08）

添加工具只填网址即可抓标题、说明、图标与主题色，失败回退域名 + favicon；七类权限统一策略；在线卡片可生成 `tinyshell.tool` 二维码给手机扫；同时修 TLS 1.2、过期清单判断和 WebView 目录占用导致的 `0x800700AA`。
[发布说明](release-1.9.0.md) · [1.4.8 实测](windows-1.4.8-verification.md) · [Release](https://github.com/wj5666619/TinyShell/releases/tag/v1.9.0)

## Windows 1.x（摘要）

| 版本 | 日期 | 一句话 |
| --- | --- | --- |
| 1.8.0 | 2026-12-08 | 工具分组 / 收藏 / 最近使用、双工具并排、独立新窗口、统一下载中心 |
| 1.7.0 | 2026-12-08 | 工具包导入导出与订阅、工作区快照、便携模式、离线收藏、多账号、备份迁移、剪贴板捕获 |
| 1.6.0 | 2026-12-07 | 工具实验室 8 个入口与宿主 API、文件拖入与关联、单页 EXE 增强 |
| 1.5.1 | 2026-12-07 | 修 WebView 目录占用导致的 `0x800700AA` |
| 1.5.0 | 2026-12-07 | 命令面板、阅读模式、在线状态点 |
| 1.4.8 | 2026-12-07 | 忽略低于当前版本的过期清单 |
| 1.4.7 | 2026-12-07 | 所有清单源并行请求 |
| 1.4.6 | 2026-12-07 | 更新包按 `downloadUrls` 逐源回退 |
| 1.4.5 | 2026-12-06 | 备用清单源 |
| 1.4.4 | 2026-12-06 | 启用 TLS 1.2，修复部分系统检查不到更新 |
| 1.4.3 及更早 | 2026-12-06 | 卡片工作台、WebDAV 同步、单页 EXE、标签页与独立会话 |

逐条细节见 [CHANGELOG.md](https://github.com/wj5666619/TinyShell/blob/main/CHANGELOG.md)，1.4.8 的清单回退与校验实测见 [windows-1.4.8-verification.md](windows-1.4.8-verification.md)。

## Android

| 版本 | 日期 | 一句话 |
| --- | --- | --- |
| 1.0.0 | 2026-12-10 | 系统分享与 `tinyshell://` 链接可直接建卡，同地址提示「已经在卡片里」；扫码、命令面板、状态点、阅读模式、3 个独立进程槽全部保留 |
| 0.8.1 | 2026-12-07 | 对齐 Windows 1.5.0：命令面板、`Aa` 阅读模式、在线状态点（HEAD 优先，403 回退 GET） |
| 0.6.6 | 2026-12-06 | APK 多源回退下载（jsDelivr / Pages / ghfast / 直链），每源校验大小与 SHA-256 |
| 0.6.5 | 2026-12-06 | 检查更新按 Pages / jsDelivr / raw 逐源；修浅色系统下深色弹窗白底白字 |
| 0.6.4 | 2026-12-06 | 补 TLS 1.2，与 Windows 1.4.3 同一修复，不动界面与工具库 |
| 0.6.3 | 2026-12-06 | 自适应启动图标 + 5 档密度 legacy PNG，圆形图标共用同一前景 |
| 0.6.2 | 2026-12-06 | 应用内更新：读统一清单、下载后校验 SHA-256 与大小、交给系统安装器 |
| 0.6.1 | 2026-12-06 | WebDAV 配置同步（Keystore 加密密码）与卡片工作台首版 |

首版 1.0.0 的分享 / 链接识别实测见 [android-1.0-verification.md](android-1.0-verification.md)。

## iOS

| 版本 | 日期 | 一句话 |
| --- | --- | --- |
| 1.0 | 2026-12-10 | SwiftUI + WKWebView，卡片工作台、WebDAV 同步、VisionKit 扫码与 `tinyshell://` URL Scheme；仍是源码阶段，仓库不含 `.ipa` |
| 0.8.0 | 2026-12-06 | 6 张内置图标与卡片种子数据，GitHub Actions 在模拟器完成构建、安装、启动与截图 |

构建校验与截图见 [ios-0.8.0-verification.md](ios-0.8.0-verification.md)，签名步骤见 [ios/README.md](../ios/README.md)。

## macOS / Linux（Tauri）

| 版本 | 日期 | 一句话 |
| --- | --- | --- |
| 0.7.4 | 2026-12-08 | 源码补 `Ctrl+K` 命令面板、`Ctrl+Alt+R` 阅读模式与状态点；安装包仍待 `desktop.yml` 出 |
| 0.7.2 | 2026-12-06 | 已发布 NSIS 安装包与自动更新 |
| 0.7.1 | 2026-12-06 | 修单实例与托盘退出行为 |
| 0.7.0 | 2026-12-06 | Tauri 2 + Rust 宿主，卡片工作台与 WebDAV 同步 |

平台边界与构建命令见 [desktop/README.md](../desktop/README.md)。

## 约定

- **版本号**：Windows 用 `主.次.修正`，功能批次进次版本号，纯修复进修正号；Android / iOS / 桌面各自独立编号，在同一次发版里一起更新。
- **发版顺序**：改代码 → 构建 → 本机实测（CDP 或模拟器）→ 写 `release-x.y.z.md` 与 `windows-x.y-verification.md` → 更新 `CHANGELOG.md` / README / 官网 / `latest.json` → 打 tag、发 Release、传四份资产 → 等 Pages 构建完成并校验下载镜像。
- **可追溯**：每个发布包都给出文件大小与 SHA-256，站点下载与 `latest.json` 同步；下载校验失败不覆盖旧版本。