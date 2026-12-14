# 小壳工作台 TinyShell

> **2026-12-14 转向**：主线改成 **AI 无头浏览器**——同一个 exe **不带参数双击就进 AI 模式**，不开界面，起 CDP + 本地 HTTP + MCP，专门给 AI 干活用；要原来的界面加 `--ui`。工作台形态不再加新功能，最后一个版本仍是 3.0.1。

[![最新版本](https://img.shields.io/github/v/release/wj5666619/TinyShell?label=release&color=2dd4bf)](https://github.com/wj5666619/TinyShell/releases/latest)
[![Windows](https://img.shields.io/badge/Windows-4.0.0-2dd4bf)](docs/release-4.0.0.md)
[![Android](https://img.shields.io/badge/Android-1.0.0-2dd4bf)](docs/android-1.0-verification.md)
[![iOS](https://img.shields.io/badge/iOS-1.0%20source-2dd4bf)](ios/README.md)
[![下载量](https://img.shields.io/github/downloads/wj5666619/TinyShell/total?color=2dd4bf)](https://github.com/wj5666619/TinyShell/releases)
[![许可证](https://img.shields.io/badge/license-MIT-2dd4bf)](LICENSE)
[![CI](https://github.com/wj5666619/TinyShell/actions/workflows/ci.yml/badge.svg)](https://github.com/wj5666619/TinyShell/actions/workflows/ci.yml)

> Windows 4.0.0 是当前版本：**默认启动就是 AI 无头浏览器**——隐藏窗口、托盘常驻，CDP `127.0.0.1:9222`、本地 HTTP `127.0.0.1:9333`、MCP stdio 三条通道同时开，截图和 PDF 走 DevTools 协议，所以窗口不可见也能出图；`--ui` 打开原来的工作台。工作台形态封版在 3.0.1（3.0 的补丁，只修 Bug）：**浅色主题**、**动效 token**、**快捷键一览**、**从浏览器导入书签**、全字段搜索、视觉打磨、页内查找、空间管理、未读角标、卡片缩放与 CSS / JS 注入全部保留；24 个商店工具、四个场景、按站点权限与 60 条审计、WebDAV 冲突检测与快照回滚、离线正文、扫码互传、双工具分屏、统一下载中心都在，**单文件 5.28 MB**。3.0.1 修掉了「缩放被写成 2.1–3.0 的卡片能打开却改不了」的老问题，加载时统一夹回 0.5–2.0；4.0.0 顺手修掉了「本地版本高于清单时误报所有更新源不可用」。手机上是 2.88 MB 的 Android 1.0.0 应用；macOS / Linux 用 Tauri 2 0.7.4 接入；iOS 1.0 源码用 SwiftUI + WKWebView 接入。

![小壳工作台首页](docs/windows-2.6-home.png)

[在线主页](https://wj5666619.github.io/TinyShell/) · [下载最新版（4.0.0）](https://github.com/wj5666619/TinyShell/releases/latest) · [4.0.0 发布说明](docs/release-4.0.0.md) · [Windows 3.0.1（工作台终版）](https://github.com/wj5666619/TinyShell/releases/tag/v3.0.1) · [同类项目对比](docs/comparison.md) · [常见问题](docs/faq.md) · [安全说明](SECURITY.md) · [工具包示例](examples/tool-packs/)

## AI 浏览器模式（4.0）

同一个 exe，加 `--ai` 就变成一台给 AI 用的无头浏览器：窗口藏起来、后台常驻，同时开三条通道。

- **CDP** `127.0.0.1:9222`：Playwright 用 `chromium.connectOverCDP('http://127.0.0.1:9222')`、Puppeteer 用 `browserURL` 直连，能力与标准 Chromium 一致。
- **本地 HTTP** `127.0.0.1:9333`：`/navigate`、`/click`、`/type`、`/press`、`/eval`、`/text`、`/html`、`/screenshot`、`/pdf`、`/wait`、`/viewport`、`/cookies`，一条请求一个动作，截图回 PNG、PDF 回二进制。
- **MCP** `TinyShell.exe --mcp`：stdio 服务，16 个工具，截图直接回图片内容，配进客户端就能用。

```powershell
TinyShell.exe --ai
curl.exe -s -X POST http://127.0.0.1:9333/navigate -H "Content-Type: application/json" -d "{\"url\":\"https://www.baidu.com\"}"
curl.exe -s http://127.0.0.1:9333/screenshot -o shot.png
```

只绑 `127.0.0.1`；`--api-token` 可加令牌校验。细节与参数见 [AI 浏览器模式](docs/ai-browser.md)。不带参数启动仍是原来的工具工作台。

小壳工作台是一个极小的跨平台网页工具容器：**首页是工具工作台，点开就是网页**。在线网站（草料二维码、TinyPNG、Excalidraw……）和自己写的本地 HTML 页面可以放在同一份工具列表里。Windows 2.1 补齐了同类项目里常见的「单站点定制」：每张卡片可以单独设缩放（70%–200%），也可以注入自己的 CSS / JS，用来隐藏广告位、切深色或补一段自动化脚本，图形界面改完即写入 `tools.json`；外观面板提供 6 种强调色、舒适 / 紧凑两种卡片密度和「减少动效」开关。商店扩到 24 个条目，覆盖图像、设计、开发、效率、AI 和影音六类。2.0 的权限按站点覆盖、同步冲突与历史回滚、离线副本、扫码互传，1.9 的一键建卡、权限中心和扫码添加，1.8 的分组/收藏/最近使用、双工具并排与独立窗口、统一下载中心，1.7 的工具包、工作区、便携模式、离线收藏、多账号、备份迁移与剪贴板捕获全部保留。

打包出来是 **5.21 MB 的单文件 exe**。工具可以在首页直接添加、编辑、删除，也可以继续用 exe 旁边的 `tools.json` 批量维护；发现新版本后可以一键下载、校验并重启安装。不需要 Node，不需要 Electron，用户也不用额外安装 .NET。

1.4.4 起在进程启动时启用 TLS 1.2，检查更新和下载更新不再依赖系统默认协议；1.4.5 起检查更新在 Pages 不通时自动再试 jsDelivr 与 raw；1.4.6 起下载更新包也按 `downloadUrls` 顺序回退，单个镜像超时后删除半成品再换下一个；1.4.7 起清单源改为并行竞速，并给手动更新加上下载进度窗；1.4.8 起忽略低于当前版本的过期清单，避免 CDN 分支缓存抢先返回旧版本；1.5.0 起加入命令面板、阅读模式与在线工具状态点；1.5.1 修复 WebView 数据目录被占用时启动报 0x800700AA 的问题，自动更新会等旧 WebView2 进程退出后再重启；1.6.0 加入 8 个实验室功能，并把旧工具库自动补齐到 14 张卡片；1.7.0 补齐工具包、工作区、便携模式、离线收藏、多账号、备份迁移与剪贴板捕获；1.8.0 增加分组/收藏/最近使用、双工具并排与独立窗口、统一下载中心与文件拖出；1.9.0 增加一键建卡自动识别、权限与隐私中心与手机扫码添加；2.0.0 增加工具商店与场景、按站点权限与审计、扫码互传、同步冲突与历史回滚、离线工作台，并把 Android 升到 1.0.0、补上系统分享与 `tinyshell://` 入口；2.1.0 增加卡片级缩放与 CSS / JS 注入、外观面板与 24 条商店目录；2.2.0 增加标题未读角标与「打开即清零」；2.3.0 把分组升级成可管理的空间（改名、换色、删除、空空间、拖拽归档），2.3.1 补上空间拖动排序与「未分组」入口收起，2.4.0 加网格 / 列表双视图与空间「打开这一组」，2.5.0 加工具页 `Ctrl+F` 页内查找与空间悬停直开，2.6.0 做视觉与交互打磨（图标底色、悬停浮起、吸顶分组、视图过渡），2.7.0 把搜索扩到全字段（域名 / 路径 / id / 空间名）并支持多词与商店搜索。实测见 [Windows 1.4.7 校验](docs/windows-1.4.7-verification.md)、[Windows 1.4.8 校验](docs/windows-1.4.8-verification.md)、[Windows 1.5.0 校验](docs/windows-1.5.0-verification.md)、[Windows 1.5.1 校验](docs/windows-1.5.1-verification.md)、[Windows 1.6.0 校验](docs/windows-1.6.0-verification.md)、[Windows 1.7.0 校验](docs/windows-1.7.0-verification.md) 与 [Windows 1.9.0 校验](docs/windows-1.9.0-verification.md)、[Windows 2.5.0 校验](docs/windows-2.5-verification.md)、[Windows 2.7.0 校验](docs/windows-2.7-verification.md)。

```
home.html + tools.json + app/  →  build.ps1  →  dist/TinyShell.exe (5.21 MB) + tools.json + app.json
```

## 界面

- **工作台布局**：左侧分类导航（全部 / 在线 / 本地），右侧是两列工具卡片；顶部搜索、`+ 添加工具`、`+ 新标签` 与状态统计在同一视线内。
- **首页宫格**：按「在线工具 / 本地页面」分组，卡片显示图标、说明和来源角标；在线工具带连通状态点（绿=可访问，黄=需登录，红=无法连接），启动后检查一次、之后每 5 分钟复检。
- **命令面板**：任意页面按 `Ctrl+K` 打开，实时搜索工具或执行「添加工具 / 检查更新 / 配置同步 / 刷新工具状态」，上下键选择、Enter 执行。
- **阅读模式**：在线工具页按 `Ctrl+Alt+R`，用 Mozilla Readability 提取正文并切成深色阅读视图；再按一次恢复网页。
- **开启动画设置**：页脚「启动动画」可选「每次启动 / 每天一次 / 仅首次 / 关闭」，默认静音；支持立即预览，配置保存在本机 `intro.json`。启动覆盖层是独立无边框窗口，动画自然播完或点「跳过」都不会把工作台留成白屏。
- **卡片管理**：顶栏「添加工具」打开表单；卡片右键「编辑卡片 / 删除卡片」。保存后立即重绘首页，并写入本机工具库。
- **一键建卡**：1.9.0 起添加工具时可只填网页地址，点「自动识别」抓取标题、说明、图标和主题色；网络失败时保留域名与 `favicon.ico` 回退。
- **权限与隐私**：1.9.0 起把摄像头、麦克风、剪贴板、通知、定位、传感器和其他权限统一设为「询问 / 允许 / 拒绝」，WebView2 请求时按策略放行或弹原生确认。
- **手机扫码添加**：1.9.0 起在线卡片右键可生成 `tinyshell.tool` 二维码；Android 1.0.0 与 iOS 1.0 源码用相机扫码，按地址新建或更新卡片。
- **工具商店与场景（2.0）**：顶栏「商店」打开 24 个常用网页工具，按图像 / 设计 / 开发 / 效率 / AI / 影音分类筛选，一键加入工作台；首页场景条可一次打开「设计草图」「专注写作」「图片快修」「开发调试」中的一组工具。
- **卡片定制（2.1）**：编辑卡片时可单独设页面缩放（70%–200%）与注入时机；展开「高级定制」写 CSS / JS，保存后写进 `tools.json` 的 `zoom` 与 `inject` 字段，重新打开卡片即生效。首页卡片带「定制」或百分比角标，一眼看出哪些站点被改过。
- **外观设置（2.1）**：顶栏「外观」或命令面板打开，提供 6 种强调色、舒适 / 紧凑两种密度和减少动效开关，选择存在本机 WebView 配置里，换卡片、换工具都不影响。
- **未读角标（2.2）**：工具页标题里带 `(3)`、`[5]` 这类数字时，首页卡片右侧显示同色角标，超过 99 显示 `99+`；打开这张卡片（或分屏选中）立即清零，关掉工具页角标自然消失。外观面板可一键关闭，`window.tiny.getUnread()` 也能给自定义面板取数。
- **空间分组（2.3）**：侧栏「空间」可以新建、改名、换色、删除，空空间也留着；把卡片拖到空间项、或右键「移动到空间…」即可归档，改名会连带改掉名下卡片的归属，删空间只把卡片变成「未分组」。空间项可直接拖动排序（写回 `spaces` 数组），「未分组」入口可在外观面板收起；空间清单存在 `tools.json` 的 `spaces` 字段，卡片仍是原来的 `group`，同步与旧客户端不受影响。
- **浅色主题（3.0）**：外观面板的「主题」给深色 / 浅色 / 跟随系统三档，选跟随系统时监听 `prefers-color-scheme` 实时切换。浅色不是简单反色——`html[data-theme="light"]` 一套变量（底 `#f4f6f9`、面板纯白、描边 `#dce2e9`、正文 `#161c24`），强调色换成深一档（青 `#0f9d8c`）以便在白底上看得清，同时同步 `<meta name="color-scheme">` 让滚动条、表单控件跟着变；选择存在本机 `tinyshell.look.theme`，重启保持。
- **动效统一（3.0）**：原先 7 种过渡时长（120–340ms）与 5 条缓动收敛成 `--dur-fast` / `--dur` / `--dur-slow`（140 / 190 / 240ms）加一条 `cubic-bezier(.2,.7,.2,1)`，59 处 `transition` 全部改走变量，以后调手感只改一处；「减少动效」开关仍然一关全关。
- **快捷键一览（3.0）**：任意界面按 `?` 弹出 9 条键位（`Ctrl+K` 命令面板、`Ctrl+F` 页内查找、`Ctrl+Alt+R` 阅读模式、`Ctrl+Shift+Alt+T` 置顶、`Esc`、`Enter`、`↑ ↓`、右键菜单），`Esc` 关闭；命令面板里搜「快捷键」也能打开。
- **从浏览器导入书签（3.0）**：Chrome / Edge / Firefox 导出的书签文件（Netscape HTML 或 Chromium 的 JSON）拖进弹窗即可预览——按 `type==='url'` 递归取节点、去 `www.`、去 `#锚点`、去尾部斜杠后与现有卡片比对去重，`javascript:`、`chrome://`、`file://` 等非 http(s) 跳过并计入「跳过 N 个」，单次上限 120 张，确认后逐张建卡并显示进度与结果汇总。
- **全字段搜索（2.7）**：卡片索引含名称、说明、id、空间名、在线/本地类型与 URL（域名、去 `www.`、路径），输 `tinypng.com` 或空间名都能命中；查询按空格分词，每个词都要命中同一张卡；`Ctrl+K` 同规则；工具商店顶部搜索框按名称、说明、分类、标签过滤并显示「命中 5 / 24」。
- **视觉打磨（2.6）**：图标格按工具自身颜色混出深色底（`color-mix` 14%），卡片悬停抬 2px + 柔和投影 + 强调色外圈，分组标题滚动时吸顶成 88% 不透明 + 10px 模糊的玻璃条，网格 / 列表切换淡入 200ms；命令面板选中项有 2px 强调色竖条，搜索无结果时给「清空搜索 / 查看全部工具」，侧栏没有空间时给一句引导。全部动画都跟随「减少动效」开关。
- **页内查找（2.5）**：工具页按 `Ctrl+F`，右上角浮出查找栏，输入即高亮全部命中，`Enter` / `Shift+Enter` 前后跳，计数「1/42」，`Esc` 关闭并清掉高亮。高亮走 CSS Custom Highlight API，不往页面塞 `<mark>`，单页应用重绘后自动重算；首页按 `Ctrl+F` 则聚焦顶部搜索框。
- **空间悬停直开（2.5）**：侧栏空间项悬停（或键盘聚焦）时右侧出现小箭头，点一下打开整组，不用再进编辑弹窗；空空间不显示箭头。`Ctrl+K` 命令面板里也能按空间批量打开。
- **网格 / 列表双视图（2.4）**：顶栏搜索框右侧一键切换。列表模式一行一个工具，图标 30px、说明收成单行，右侧保留置顶、状态点、未读角标和来源标签，一屏能看十几个；选择记在本机 `tinyshell.look` 的 `view` 字段，重启保持。卡片结构不变，拖拽排序、右键菜单在两种视图里都照常可用。
- **空间一次开一组（2.4）**：右键空间 →「编辑空间」，弹窗底部「打开这一组」直接显示这一组有几张卡片，点一下按侧栏顺序逐个打开（最多 8 个，超出会提示），打开后进入最近使用；空空间按钮为禁用态「这一组还没有卡片」。
- **按站点权限与审计（2.0）**：权限中心新增站点规则，支持 `example.com` 与 `*.example.com`，站点规则优先于全局策略；每次放行/拒绝写入最近 60 条审计，显示来源与结果。
- **同步冲突与历史回滚（2.0）**：WebDAV 同步会检测双端同时修改的卡片，按较新时间合并并在完成时提示；每次同步保留合并后与远端快照，最多 20 条，可在同步面板一键恢复。
- **扫码互传（2.0）**：在线卡片右键「手机打开链接」生成 `tinyshell.link` 二维码，手机扫码或通过系统分享/`tinyshell://` 链接即可建卡；已有同地址卡片会提示直接打开。
- **离线工作台（2.0）**：在线工具加载成功后自动用 Readability 抽取正文，保存到本机 `offline/cache`；断网时右键「离线副本」可打开最近一次快照。
- **拖入网址**：从浏览器把 `http/https` 链接拖到首页，会直接预填「添加工具」表单，名称取域名；文件拖放仍请拖到具体工具页。
- **标签页**：顶部标签栏，`+` 新建任意网页标签，中键或 `×` 关闭，标签过多时自动横向滚动；退出时保存打开的标签，下次启动恢复（`rememberTabs`，可用 `--open` 跳过）。
- **工具快捷键**：`Ctrl+1`…`Ctrl+9` 按首页顺序直达前 9 张卡片，`Ctrl+0` 回首页。
- **卡片排序与置顶**：卡片可直接拖动排序；悬停图钉或右键「置顶卡片」把常用工具固定到分组前面。
- **一个工具一个会话**：每个在线工具独立 WebView2 profile，Cookie、登录、缓存互不干扰；本地页面也各自独立存储。
- **弹窗留在应用内**：网页里的 `window.open` 会变成新标签，而不是丢给系统浏览器。
- **独立桌面快捷方式**：卡片右键即可为单个工具生成带自己图标的 `.lnk`，双击直接进入该工具。
- **配置同步**：在页脚「配置同步」里填 WebDAV 文件地址、用户名和密码，工具卡片会按 id 合并到两台电脑；密码用 Windows DPAPI 加密，只存本机。Cookie、登录态、窗口位置不会上传。
- **单页 EXE**：在线工具和本地页面右键「导出为单页 EXE」，会生成一个只打开该工具的独立 Windows 程序，旁边同时写一份 `.sha256`。1.3 起也可以不开界面，用 `TinyShell.exe pack` 命令行打包；1.4 起本地 HTML 目录会整包内嵌，断网也能用。
- **检查与自动更新**：页脚版本号、托盘菜单都能手动检查；配置 `updateUrl` 和 `autoUpdate` 后，启动时自动检查、下载、做 SHA-256 校验并重启安装。
- **桌面能力照旧**：单实例、托盘、全局热键、开机启动、关闭到托盘、窗口位置记忆、退出恢复标签、深色标题栏。

## 1.6 实验室（Windows）

8 个功能共用 `app/tools/lab/index.html`，每张卡片打开自己的分区；能在本机完成的走宿主 C# API，必须依赖外部程序的只做检测、启动和调用，不把大模型或二进制塞进 exe。

1. **局域网快传**：选一个文件夹，宿主用 `TcpListener` 起一个带 8 位 token 的轻量 HTTP 页；同一 Wi-Fi 下手机浏览器打开地址即可浏览、下载和 `PUT` 上传。端口 8765 被占用时自动换空闲端口。属于 dufs / LocalSend 思路的自有实现，暂未做 LocalSend 协议互通。
2. **语音转文字**：检测 `whisper.cpp` 的 `whisper-cli.exe` / `main.exe` 与 `ggml-*.bin` 模型，调用 CLI 输出 txt；未安装时页面给安装路径提示，不自动下载。
3. **硬件监控**：WMI 读 CPU 名称与占用、内存、显卡、开机时长，`DriveInfo` 枚举固定磁盘；已在本机实测 i5-14600KF / RTX 5060 Ti / C、D 盘。
4. **扫码识别**：`ZXing.Net` 解码图片中的 QR、Data Matrix、Code128/39、EAN/UPC；只支持选图片，不含摄像头实时扫描。
5. **API 调试**：宿主 `HttpClient` 代理请求，绕过网页 CORS；支持方法、URL、请求头、请求体和状态码 / 耗时 / 响应头 / 响应体，2 MB 截断。
6. **Syncthing**：检测 `lab\syncthing\syncthing.exe`、数据目录、Program Files 与 LocalAppData，启动 `serve --gui-address=127.0.0.1:8384 --no-browser`，可停止并打开 Web UI。
7. **朗读**：Windows SAPI，列出本机声音，支持声音、语速 -10..10、音量 0..100 与停止；Piper 只作为可选替换方向，当前代码走 SAPI。
8. **本地 AI**：连接本机 Ollama，读 `/api/tags` 模型列表、调 `/api/chat` 非流式对话；未安装或未启动时给安装入口，不自动拉模型。

首次从 1.5.x 升级时，启动会一次性把 8 张卡片补进旧工具库；补完后写标记，之后手动删除不会每次启动又出现。

![1.6.0 首页：14 张卡片](docs/windows-1.6.0.png)

![1.6.0 朗读页](docs/windows-1.6.0-tts.png)

![1.6.0 本地 AI 页](docs/windows-1.6.0-ai.png)

![内置工具图标](docs/tool-icons.png)

![本地页面：便签](docs/tool-notes.png)

## 1.7 桌面增强（Windows）

1. **工具包 `.tinytools`**：把若干卡片和图标打成 zip，导入时按 id 合并；也能直接填订阅 URL 导入，并在 `toolpackages.json` 记录来源、最近同步时间和数量，下次一键同步。
2. **文件拖到卡片/工具**：文件拖到首页卡片会打开对应工具并交接文件；拖到工具页则交给当前工具。资源管理器「打开方式」注册为 `TinyShell.<id>`，只写 HKCU，不抢默认程序。
3. **工作区快照**：把当前标签组合保存成命名工作区（`workspaces.json`），可从命令面板或首页恢复；工具缺失时跳过并提示。
4. **便携模式**：exe 旁放一个 `portable.flag`，数据改写到 `exe\data`；适合 U 盘和绿色版，不碰 `%LOCALAPPDATA%`。
5. **单页 EXE 增强**：导出前可选窗口宽高、置顶、开机启动、PNG/JPG 图标、启动图和下载目录；命令行 `pack` 同步支持 `--icon/--splash/--topmost/--autostart/--download-dir`。
6. **离线收藏**：在工具页按 `Ctrl+Shift+S`，宿主抓正文生成静态 HTML，写入 `offline/<id>/index.html` 并新增一张本地卡片，断网可读。
7. **同站点多账号**：卡片右键「打开新会话」生成 `tool-<id>-s2` 独立 WebView2 profile，同一站点可以同时登录两个账号，标签标题带「· 会话」。
8. **一键备份/迁移**：备份为 `.tinyshell-backup.zip`（`manifest.json` + `data/`），可选是否带登录态；恢复前校验 appId，跳过缓存与锁文件，覆盖后提示重启。
9. **剪贴板快速捕获**：后台每 1.2 秒检查一次文本剪贴板，识别 `http/https` 后在托盘提示，点气泡可直接打开；可在页脚「更多」里关闭。

这九项共用 `ShellWindow` 的 JSON 桥接，页面侧只有 `bridge.js` 和 `home.html` 的按钮/命令面板入口；没有把 Node、数据库或 WebDAV 客户端塞进 exe。

## 1.8 工作台增强（Windows）

1. **分组、收藏与最近使用**：卡片右键「设置分组」把工具放进自定义分组（写入 `tools.json` 的 `group` 字段），左侧导航自动出现分组入口；「收藏」复用已有置顶字段，「最近使用」由宿主写入 `ui.json`，最多保留 12 条，重启仍在。
2. **双工具并排**：右键「并排打开（右侧）」或 `openTool(id, profile, true)`，同一窗口左右各占一半；点击右侧标签会交换主次，关闭一侧自动回到单页。适合便签对照网页、文档对照表格。
3. **独立新窗口**：右键「在独立窗口打开」把工具放进独立顶层窗口，共用同一 WebView2 profile 与登录态；主窗口标签不受影响，可拖到第二块屏幕。
4. **统一下载中心**：所有在线/本地工具触发的 WebView2 下载都改写到 `downloads`（可在 `ui.json` 的 `downloadDir` 指定），重名自动追加 ` (2)`；下载中心显示文件、状态、进度、大小和来源，支持打开文件、取消下载、清除已完成。
5. **文件直接拖出**：下载列表条目可直接拖到资源管理器或其他应用，不需要再点「打开目录」找文件；状态栏与托盘会在开始/完成时提示。

下载与拖出走的是 WebView2 `DownloadStarting` 和原生 `DataFormats.FileDrop`，独立窗口目前不接入统一下载列表。

## 快速开始

**直接用**：双击 `TinyShell.exe`。首次启动用内置的 14 张卡片；需要加自己的工具时，点顶栏「添加工具」即可，不必先准备 `tools.json`。

**从源码构建**：

```powershell
git clone https://github.com/wj5666619/TinyShell.git
cd TinyShell
pwsh -File .\build.ps1
```

需要：Windows 10/11、.NET SDK 10（仅构建时需要）、WebView2 运行时（Windows 11 自带；Windows 10 若缺失会提示下载）。

## Android 客户端（1.0.0）

Android 版是同一套产品模型的手机实现：**卡片工作台 + WebView 工具页 + WebDAV 配置同步**。它不引入 React Native / Flutter / Compose，直接用 Kotlin + 原生 View，把安装包控制在 2.88 MB 左右。

- **安装**：从[站点下载页](https://wj5666619.github.io/TinyShell/downloads/TinyShell-1.0.0.apk)下载 `TinyShell-1.0.0.apk`（历史 Release v3.0.1 里也有同一份资产）。最低 Android 9（API 28），目标 Android 15（API 35）。
- **卡片工作台**：首页单列卡片，显示图标、名称、说明和来源；点按打开，长按编辑或删除，右上角「添加工具」新建，底部「同步」配置 WebDAV。
- **扫码添加**：首页顶部「扫」或命令面板「扫码添加」启动 ZXing 扫码页；读取电脑生成的 `tinyshell.tool` 二维码，地址已存在时更新卡片，否则新建。
- **启动图标**：0.6.3 起使用 `@mipmap/ic_launcher` 自适应图标，深色圆角底 + 小壳 logo；Android 8 以下回退到 5 个密度的 legacy PNG，圆形图标与自适应图标共用同一套前景。

<img src="docs/app-icon-android.png" width="128" alt="Android 启动图标">

Android 15 模拟器实际界面：首页页脚显示 `v1.0.0`，4 个在线工具状态点为绿色；TinyPNG 页点 `Aa` 进入深色阅读视图。

<img src="docs/android-1.0-share.png" width="180" alt="Android 1.0.0 分享添加"> <img src="docs/android-1.0-link.png" width="180" alt="Android 1.0.0 链接识别">

Android 15（API 35）模拟器的四种遮罩实测：圆形用 Pixel Launcher，其余三种用 Lawnchair 15 的 Icon shape 设置。

![小壳图标在圆形、圆角方形、方形和 Squircle 遮罩下的实际截图](docs/android-icon-masks-actual.png)

四格图标遮罩为 0.6.4 实际截图（图标资源未变），应用首页与阅读模式截图来自 0.8.1。
- **卡片图标**：内置卡片使用 `assets/tool-icons/*.png` 的 256×256 彩色图标；旧本地工具库缺少 `icon` 时按工具 id 自动补齐。自定义卡片仍优先显示 `icon` 字段；没有时自动读取站点 apple-touch-icon、favicon 或首页 `<link rel="icon">` 声明的 PNG，最后回退首字母色块。
- **添加工具**：在线网站填 `http(s)://` 地址，本地页面填 `tools/…`；名称 ≤40 字、说明 ≤160 字、颜色 `#RRGGBB`。保存后立即写入本机 `tools.json`。
- **命令面板**：点首页「⌕」，5 个动作（扫码添加、添加工具、检查更新、配置同步、刷新工具状态）和全部卡片一屏列出；输入实时过滤，点行执行。
- **在线状态点**：卡片右侧 8dp 圆点，灰=检查中、绿=可访问、黄=需登录、红=连接失败；启动与每 5 分钟检查，底部「刷新状态」可手动触发，长按显示 HTTP 码与耗时。
- **阅读模式**：工具页右上角 `Aa`，在线页用 Mozilla Readability 抽正文并换成深色阅读视图；再点一次恢复原网页。
- **三个独立进程槽**：工具页运行在 `:tool0` / `:tool1` / `:tool2`，每个槽初始化自己的 WebView 数据目录，Cookie、缓存和登录态互不串号。
- **多工具页**：首页和工具页都有横向标签栏，最多同时开 3 个工具；空槽优先，满 3 个按最久未用替换并 Toast 提示；标签写入 `open-tabs.json`，强停重启后恢复，返回首页不杀进程。
- **配置同步**：WebDAV 地址、用户名、密码在「同步」弹层配置；密码用 Android Keystore AES/GCM 加密，只存本机。同步协议与 Windows 共用 `schema: 2`、按 id 合并、`updatedAt` 新者胜、墓碑 30 天、ETag/`If-Match` 与 412 重试。
- **应用内更新**：底部「检查更新」和启动静默检查按 Pages → jsDelivr → raw 顺序读取 1.0 清单的 `platforms.android-arm64`，单源失败自动回退，全部失败逐项说明；下载 APK 时按 jsDelivr → Pages → ghfast → GitHub 直链回退，每个源都校验大小与 SHA-256，再交给系统安装器。清单主地址也放在 jsDelivr，旧版 0.6.5 可走同一快源升级。Android 8+ 首次需要在系统里允许「安装未知应用」。
- **网页行为**：启用 JavaScript、DOM Storage 和第三方 Cookie；`http` 页面允许打开（兼容内网工具），混合内容禁止；下载交给系统浏览器；非 http(s) 链接也会交给外部应用。
- **本地页面**：内置便签、番茄钟两个页面，地址形如 `file:///android_asset/webapp/tools/notes/index.html`。

安装包签名、模拟器命令面板 / 状态点 / 阅读模式结果见 [Android 1.0.0 分享与链接实测](docs/android-1.0-verification.md)。

源码在 `android/`，构建需要 JDK 17、Android SDK 35 和 Gradle 8.9：

```powershell
cd android
.\gradlew.bat assembleRelease
```

本地发布签名配置放在 `android/keystore.properties` 和 `android/keystore/`，两者都已加入 `.gitignore`，不会进入公开仓库。首次构建如果提示缺少签名配置，请先按 `android/README.md` 生成自己的 keystore。

## macOS / Linux 客户端（0.7.4，桌面预览）

0.7 没有重写界面，而是把 0.5 的 `app/home.html` 接到 **Tauri 2 + Rust** 宿主上：同一套卡片、搜索、编辑弹层，换一个跨平台 WebView 外壳。源码在 `desktop/`。0.7.4 源码已补 `Ctrl+K` 命令面板、`Ctrl+Alt+R` 阅读模式和在线工具状态点，并保留单实例、托盘、`Ctrl+Shift+Alt+T` 全局热键、退出恢复与桌面快捷方式；已发布安装包仍是 [`v0.7.2-desktop`](https://github.com/wj5666619/TinyShell/releases/tag/v0.7.2-desktop)，0.7.4 的 NSIS / DMG / deb / AppImage 由 `desktop.yml` 构建。

- **工具窗口**：每张卡打开一个独立窗口；在线网页用 `WebviewUrl::External`，本地页用 `WebviewUrl::App`；再次点同一张卡会聚焦原窗口。
- **工具库**：写入系统应用数据目录的 `tools.json`，临时文件 + `.bak` 后替换；仍兼容 Windows / Android 的 `url`、`path`、`color`、`partition` 字段。
- **WebDAV 同步**：继续用 `schema: 2`、按 id 合并、`updatedAt` 新者胜、30 天墓碑、`If-Match` 与 412 重试；密码进系统密钥库（Windows Credential Manager / macOS Keychain / Linux Secret Service）。
- **命令面板与阅读模式**：`Ctrl+K` 打开命令面板，支持搜索与键盘执行；在线工具页 `Ctrl+Alt+R` 用 Readability 进入阅读视图，再按一次恢复。
- **在线状态点**：首页启动时检查一次在线工具，之后每 5 分钟复检；绿=可访问，黄=需要登录或拒绝访问，红=无法连接；提示框显示 HTTP 码与耗时。
- **平台边界**：0.7.4 仍是跨平台预览，**没有**每工具独立 Cookie 仓、顶部标签栏和单页 EXE；已有单实例、托盘、全局热键、退出恢复、命令面板、阅读模式和状态点。Windows 安装版无写权限、Linux deb 与 macOS 仍走下载页或 DMG 手动安装；macOS/Linux 的 0.7.4 包尚未在真机验证。详细说明与构建命令见 [`desktop/README.md`](desktop/README.md)。

源码构建：

```powershell
cd desktop\src-tauri
cargo build --release
```

macOS / Linux 的安装包由 [`.github/workflows/desktop.yml`](.github/workflows/desktop.yml) 在三个 runner 上构建（Windows NSIS、Linux deb/AppImage、macOS Intel DMG，macOS runner 使用 `macos-15-intel`）。

## iOS 客户端（1.0，源码阶段）

iOS 用 **SwiftUI + WKWebView** 单独实现，不把桌面 HTML 外壳硬搬过去。源码在 [`ios/`](ios/README.md)，由 XcodeGen 生成工程；GitHub Actions 已在 iPhone 模拟器里完成构建、安装、启动和截图。

![iOS 0.8 模拟器截图](docs/ios-0.8.png)

0.8.0 模拟器包（`v0.8.0-ios` Release）已替换为带 6 张内置图标的新构建；包内 `tools.json`、6 张 PNG 哈希与截图见 [iOS 0.8.0 构建校验](docs/ios-0.8.0-verification.md)。

- **卡片工作台**：单列卡片、搜索、长按编辑/删除、右上角添加工具；iOS / Android 的 6 张种子卡片与 Windows 前 6 张共用同一套彩色图标。
- **网站图标**：优先 `icon`；`assets/...` 从应用内置 `WebApp/` 读取，其他地址按 URL 抓 apple-touch-icon、favicon 和 Google favicon，失败回退首字母色块。
- **WebDAV 同步**：`schema: 2`、按 id 合并、`updatedAt` 新者胜、30 天墓碑、`If-Match` 与 412 重试；密码只进 iOS Keychain。
- **扫码添加**：1.0 源码内置 VisionKit 扫码页，读取同一套 `tinyshell.tool` 二维码，按地址更新或新建卡片；同时新增 `tinyshell://` URL Scheme，系统分享或二维码里的链接都能拉起应用。本机没有 macOS / Xcode，这一版尚未重新出包。
- **边界**：在线工具只接受 `https`；iOS 首版是应用级 WKWebView 数据存储，不承诺每工具独立 Cookie 仓；不导出 EXE。
- **签名**：仓库没有 Apple Developer 证书，因此目前没有 `.ipa` / TestFlight 包。需要真机或 TestFlight 时，用自己的 Team 在 Xcode 里重签名，步骤见 [`ios/README.md`](ios/README.md)。

## 在界面里管理工具

首页顶栏的「添加工具」会打开一张表单：

- **名称**：必填，最多 40 个字符；没有图标时用首字母色块。
- **类型**：在线网站填 `https://…`，本地页面填网页目录内的相对路径（如 `tools/notes/index.html`）。
- **说明**：可选，最多 160 个字符。
- **图标 / 颜色**：图标可填图片地址，留空自动生成；颜色可自动，也可以选一个主题色。
- **保存**：宿主先校验、再写入 `%LOCALAPPDATA%\TinyShell\apps\<appId>\tools.json`，首页立即重绘。
- **编辑 / 删除**：卡片右键选择「编辑卡片」或「删除卡片」；删除只移除卡片，不清除该网站的登录数据。
- **恢复内置列表**：把卡片全部删完后，空状态会出现「恢复内置列表」，确认后回到内置的 14 张卡片。

自己的工具库优先于 exe 旁边的 `tools.json`；如果本机工具库损坏，启动时会记日志并回退到内置列表，避免应用直接打不开。

![添加工具](docs/tool-editor-0.4.0.png)

## 用 tools.json 批量维护

`tools.json` 仍在，适合批量导入、版本管理和脚本生成。改完在托盘菜单点「重新加载工具列表」即可，不需要重启；之后在界面里的增删改会写进本机工具库。

注意：本机工具库一旦存在，就以它为准。想重新用 exe 旁边的 `tools.json` 接管，先删除 `%LOCALAPPDATA%\TinyShell\apps\<name>\tools.json`，或用 `--tools` 指定另一份列表。

想直接换一套卡片，可以先用 [工具包示例](examples/tool-packs/) 里的 `office.json`、`image.json`、`dev.json` 试一下。

```json
{
  "tools": [
    {
      "id": "tinypng",
      "name": "TinyPNG",
      "description": "在线压缩 PNG / JPG",
      "url": "https://tinypng.com/",
      "color": "#3DBE8B",
      "partition": "tinypng"
    },
    {
      "id": "notes",
      "name": "便签",
      "description": "随手记，自动保存在本机",
      "path": "tools/notes/index.html",
      "color": "#E8B84B",
      "partition": "notes"
    }
  ]
}
```

- `url` 和 `path` 二选一：前者是在线网站，后者是网页目录里的本地页面。
- `partition` 决定登录状态跟谁共享：同一个 `partition` 的工具共用 Cookie，不写则按 `id` 隔离。
- `icon` 可选，相对 `tools.json` 或网页目录；没有图标就用首字母色块。
- `inject` 可选，给这个工具单独注入 CSS / JS，用来去广告、改深色、补快捷键；只在本机生效。
- 完整字段与校验规则见 [docs/tools.md](docs/tools.md)。

## 桌面快捷方式

在首页卡片上右键 →「创建桌面快捷方式」，会在桌面生成 `便签.lnk` 这样的入口：

- 图标取该工具的 `icon`；没有图片就按名字和主题色画一个首字母色块，256×256。
- 目标是 `TinyShell.exe --open <id>`，双击直接进入那个工具，不再停在首页。
- 小壳已经在运行时，双击快捷方式只会切到对应标签，不会再多开一个进程。
- 自定义 `--config` / `--app` / `--tools` 启动的实例，快捷方式会把这些路径一并写进去。

也可以手动执行：

```powershell
TinyShell.exe --open notes
```

## 配置同步（0.5）

页脚「配置同步」使用 WebDAV，在几台 Windows 电脑之间同步**工具卡片**：

- 填 WebDAV 的完整文件地址，例如 `https://dav.jianguoyun.com/dav/tinyshell/sync.json`。
- 用户名 / 密码用 Windows DPAPI（CurrentUser）加密，保存到 `%LOCALAPPDATA%\TinyShell\apps\<appId>\sync-secret.bin`，不会上传明文。
- 同步包只包含卡片字段和工具级更新时间；删除会写墓碑并保留 30 天，不会因为另一台电脑没更新就把卡片“复活”。
- 工具按 `id` 合并，时间新的胜出；写入带 ETag / `If-Match`，遇到 412 会重新拉取并重试。
- 不上传 Cookie、登录态、窗口位置；本机绝对图标路径会被丢弃，远端回退首字母色块。本地页面的 HTML 文件本身也不会同步，只同步路径。

首次同步以远端已有卡片为准；没有远端文件时会先把本机卡片写上去。同步成功后首页会按返回的工具列表重绘，已打开的工具标签会关闭，避免旧配置残留。

## 导出单页 EXE（0.5 / 1.4）

工具卡片右键 →「导出为单页 EXE」：

- 选择保存位置后，会把当前 `TinyShell.exe` 复制一份，在文件尾部追加带 SHA-256 的网页说明；启动时读到自己有单页尾部，就直接进入单页窗口，不再显示工作台。
- 在线工具只带网址；本地页面会把所在目录压成 zip 一起内嵌，断网也能打开，但 CSS/JS/图片必须放在同一目录。
- 生成的 exe 旁边同时写一份同名 `.sha256`；默认窗口 1100×800，标题取工具名。
- 单页 exe 不包含 Cookie、登录态和本机路径；图标暂用宿主默认图标。
- 生成的是**未签名 exe**，首次运行可能出现 SmartScreen 提示；请只导出你有权打包的网页。目标电脑仍需要 WebView2 运行时（Windows 10/11 通常已有）。

### 命令行打包（1.3 / 1.4）

不开界面，直接复用当前 exe 作为宿主：

```powershell
.\TinyShell.exe pack https://example.com --out Example.exe
.\TinyShell.exe pack https://example.com/docs --out Docs.exe --title "内部文档" --width 1280 --height 900
.\TinyShell.exe pack --dir .\site --out Site.exe --title "离线站点"
```

- `--out` 不填时，用标题在当前目录生成 `<标题>.exe`。
- `--dir` 自动找 `index.html`、`index.htm` 或目录里唯一的 html；也可以 `--entry docs/start.html`。
- 离线目录压缩后上限 64 MB；整包节点放在 exe 尾部，运行时解到 `%LOCALAPPDATA%\TinyShell\single\<key>\web`。
- 默认拒绝覆盖已有文件；确认覆盖加 `--force`。
- 输出旁写 `.sha256`；`pack --help` 列出全部参数。
- 仍是 http/https 在线外壳或静态离线包，不包含 Cookie、登录态和本机路径；依赖后端 API 的网站离线打不开。

> 小壳是 GUI 子系统程序，PowerShell 直接调用不会等待进程结束。脚本里要拿退出码或等文件写完，请用 `Start-Process .\TinyShell.exe -ArgumentList 'pack',... -Wait -PassThru`。

## 检查与自动更新

更新是配置驱动的：没有 `updateUrl` 时，页脚「检查更新」和托盘菜单仍可点，但只会提示“还没有配置更新地址”。

1.4.3 在部分 Windows 上仍会因缺少 TLS 1.2 无法检查更新，需要手动下载 1.4.4 覆盖一次；1.4.4 起自动检查与下载恢复正常。1.4.5 起即使主清单地址 DNS 或网络异常，也会继续尝试备用镜像；1.4.6 起下载更新包也会逐个换源；1.4.7 起多个清单源并行请求，不再等第一个源超时 12 秒；1.4.8 起低于当前版本的过期清单会被忽略。

**更新通道**：`latest.json` 现在指向 4.0.0，3.0.1 及更早版本点「检查更新」会看到 4.0.0。工作台形态停在 3.0.1，装上新版后默认进 AI 模式，要回工作台加 `--ui`。清单只保留「有合法清单且不比本地旧即视为最新」的判定，因此镜像超时不会再把已经是最新的机器报成「更新失败」。Page 与 Release 资产长期可下载，源码与历史版本都保留。

在 exe 旁边放一份 `app.json`：

```json
{
  "updateUrl": "https://example.com/tinyshell/latest.json",
  "updateUrls": [
    "https://example.com/tinyshell/latest.json",
    "https://cdn.jsdelivr.net/gh/owner/repo@main/latest.json",
    "https://raw.githubusercontent.com/owner/repo/main/latest.json"
  ],
  "autoUpdate": true
}
```

`updateUrl` 是主地址；`updateUrls` 可选。1.4.7 起会并行请求数组里的所有清单地址，第一个返回合法清单的源直接采用；1.4.8 起，版本低于当前版本的清单会被忽略，避免 CDN 分支缓存返回旧清单后提前结束检查。全部失败才会报错并列出每个地址的原因。只写 `updateUrl` 且它是 GitHub Pages 地址时，程序会自动补 jsDelivr 和 raw 两个镜像。

下载走清单里的 `downloadUrls`，按顺序回退并逐源校验大小与 SHA-256。2.5.0 起 Windows 的第二跳从 jsDelivr 换成 `raw.githubusercontent.com`，因为 jsDelivr 对 `.exe` 返回 403（`.zip` 与 `.apk` 不受影响）；官方清单因此把 `raw` 排在 CDN 之前。

清单里必须有新版本号和文件地址；自动安装还要求 `sha256` 与 `size` 对得上：

```json
{
  "version": "3.0.1",
  "url": "https://example.com/tinyshell/TinyShell-3.0.1.exe",
  "sha256": "64 位小写十六进制",
  "size": 5458944,
  "notes": "本次更新说明"
}
```

1.0 起客户端还会优先读跨平台条目；旧清单继续可用：

```json
{
  "schema": 3,
  "version": "3.0.1",
  "platforms": {
    "windows-x64": {
      "version": "3.0.1",
      "url": "https://example.com/tinyshell/TinyShell-3.0.1.exe",
      "downloadUrls": [
        "https://cdn.example.com/tinyshell/TinyShell-3.0.1.bin",
        "https://example.org/tinyshell/TinyShell-3.0.1.exe"
      ],
      "sha256": "64 位小写十六进制",
      "size": 5458944
    },
    "android-arm64": { "version": "1.0.0", "url": "https://…apk", "sha256": "…", "size": 3017744 }
  }
}
```

平台条目缺 `sha256` 或 `size` 会被拒绝，不会拿旧 Windows 哈希去配新地址。完整格式见 [`docs/update-manifest.md`](docs/update-manifest.md)，机器校验用 [`manifest.schema.json`](manifest.schema.json)。

- 下载与清单地址只允许 `https`；本机调试可用 `http://127.0.0.1` 或 `http://localhost`。
- `autoUpdate: true`：下载到 `%LOCALAPPDATA%\TinyShell\apps\<name>\updates\`，校验通过后弹窗询问是否重启安装；替换前备份 `.bak`，失败会回滚。手动检查更新时会显示下载进度窗，自动后台检查不弹窗。
- `autoUpdate: false`：只弹窗询问是否打开下载页，不自动替换 exe。
- 程序目录不可写（例如放在 `Program Files`）时会退回手动下载提示；`--dev` 启动会跳过更新检查。
- 页脚版本号、托盘「检查更新」和启动后台检查走同一套逻辑。

清单托管、发版时生成 `latest.json` 的写法见 [docs/packaging.md](docs/packaging.md)，字段细节见 [docs/app-config.md](docs/app-config.md)。

## 页面 API

页面（包括本地工具页）通过 `window.tiny` 与外壳通信，全部返回 Promise：

| 方法 | 说明 |
| --- | --- |
| `setTitle(title)` | 修改当前标签标题 |
| `getVersion()` | 当前外壳版本，如 `0.5.0` |
| `getConfig()` | 应用名、网页目录、数据目录、工具列表来源/保存路径、自动更新状态等 |
| `listTools()` | 工具数组：`id`、`name`、`description`、`kind`、`badge`、`color`、`colorValue`、`icon`、`iconRaw`、`location`、`group`、`pinned` |
| `saveTool(tool)` | 新增或更新卡片，返回 `{ id, created, tools }` |
| `probeUrl(url)` | 读取网页标题、说明、图标和主题色，返回 `{ ok, name, description, icon, color, error }` |
| `setPinned(id, pinned)` | 收藏或取消收藏，返回 `{ tools }` |
| `setToolGroup(id, group)` | 设置卡片分组（空间名），空字符串表示移出分组，返回 `{ tools }` |
| `listSpaces()` | 空间清单与未分组数量：`{ spaces: [{ id, name, color, count }], loose }` |
| `saveSpace({ name, color, oldName? })` | 新建空间；带 `oldName` 时为改名，名下卡片一并改，返回 `{ tools, spaces, loose }` |
| `deleteSpace(name)` | 删除空间，空间里的卡片变回未分组，返回 `{ tools, spaces, loose }` |
| `reorderSpaces(names)` | 按给定顺序重排空间，返回 `{ spaces }` |
| `reorderTools(ids)` | 按给定 id 顺序重排卡片，返回 `{ tools }` |
| `deleteTool(id)` | 删除卡片，返回 `{ tools }` |
| `resetTools()` | 恢复内置列表（仅未使用 `--tools` 时），返回 `{ tools }` |
| `checkUpdate()` | 触发一次更新检查，由宿主用原生提示展示结果 |
| `openTool(id, profile?, split?)` | 打开某个工具，已打开则切过去；`split=true` 时并排到右侧 |
| `openDetached(id)` | 把工具放进独立顶层窗口 |
| `openDownloadCenter()` | 打开统一下载中心 |
| `getFeatureState()` | `{ recent, downloads, downloadDir, clipboardCapture, portable, dataDir, workspaces }` |
| `toolQr(id)` | 为在线卡片生成手机扫码用的二维码，返回 `{ name, payload, dataUri }` |
| `getPermissions()` | 网页权限策略：`camera`、`microphone`、`clipboard`、`notifications`、`geolocation`、`sensors`、`other`，值为 `ask` / `allow` / `deny` |
| `setPermissions(policy)` | 保存权限策略，返回更新后的策略对象 |
| `createShortcut(id)` | 给该工具创建桌面快捷方式，返回 `{ path }` |
| `getSyncConfig()` | 读取 WebDAV 同步设置，返回 `{ url, userName, hasPassword, lastSyncAt }` |
| `saveSyncConfig(url, userName, password)` | 保存同步设置；`password` 留空表示保留本机已加密的旧密码 |
| `syncNow()` | 立即同步，返回 `{ added, updated, deleted, total, lastSyncAt, tools }` |
| `exportExe(id)` | 把在线工具或本地页面导出为单页 exe，返回 `{ canceled, path, sha256 }` |
| `openUrl(url, title?)` | 用新标签打开任意 http/https 网址 |
| `openUrlDialog()` | 弹出输入框让用户填网址 |
| `getTool()` | 当前标签的工具信息，首页返回 `kind: "home"` |
| `closeTab()` | 关闭当前标签（首页不可关） |
| `openExternal(url)` | 用系统浏览器打开链接，只接受 http / https / mailto |
| `minimize()` / `toggleMaximize()` | 窗口最小化 / 最大化还原 |
| `setAlwaysOnTop(bool)` | 切换置顶 |
| `reload()` / `quit()` | 重新加载当前标签 / 退出应用 |

```js
const tools = await window.tiny.listTools();
await window.tiny.openTool('notes');
await window.tiny.openUrl('https://example.com', '示例');
```

调用失败会抛出带中文原因的 `Error`，宿主同时写一行日志。

## 配置

`app.json` 放在 exe 旁边即可，全部字段可省略。常用几项：

| 字段 | 默认 | 说明 |
| --- | --- | --- |
| `name` | `小壳` | 应用名，同时决定数据目录与注册表启动项 |
| `title` | `小壳工作台` | 窗口标题 |
| `entry` | `home.html` | 首页文件，相对网页根目录 |
| `width` / `height` | `1040` / `720` | 初始窗口尺寸 |
| `resizable` | `true` | 是否允许缩放 |
| `alwaysOnTop` | `false` | 窗口置顶 |
| `hideOnClose` | `false` | 点关闭按钮缩到托盘 |
| `tray` | `true` | 显示托盘图标 |
| `singleInstance` | `true` | 只允许一个进程，重复双击会唤回已有窗口 |
| `rememberWindow` | `true` | 记住位置、大小与最大化状态 |
| `autoStart` | `false` | 写入当前用户的开机启动项 |
| `hotkey` | 空 | 全局热键，如 `Ctrl+Alt+T` |
| `zoom` | `1.0` | 页面缩放 |
| `backgroundColor` | `#0A0C0F` | 窗口底色，避免加载白闪 |
| `updateUrl` | 空 | 版本清单地址；为空时只能手动检查，不能自动更新 |
| `autoUpdate` | `true` | 发现新版且清单带 `sha256` 时，自动下载并在用户确认后重启安装 |

完整字段、热键写法和更新清单格式见 [docs/app-config.md](docs/app-config.md)。

## 外壳能力

- **单实例**：命名互斥量判重，命名管道把“show”传给已运行实例，并借助 `AllowSetForegroundWindow` 把窗口提到前台。
- **托盘与热键**：关闭到托盘、双击唤回、全局热键；被占用时只跳过，不报错。
- **工具列表热加载**：托盘菜单「重新加载工具列表」不用重启；优先读本机工具库，没有时才读 `--tools` / exe 旁边的 `tools.json`。
- **界面内卡片管理**：添加、编辑、删除都会先校验再原子写入本机工具库；改名或换地址后，已打开的旧标签会关闭并按新配置重建。
- **检查与自动更新**：静态 JSON 清单支持 `version / url / sha256 / size / notes`。手动检查可从页脚或托盘触发；`autoUpdate` 开启时自动下载到 `updates` 目录，校验大小与 SHA-256，再由隐藏的 PowerShell 助手等主进程退出后替换 exe、保留 `.bak` 并重启。替换失败会回滚。
- **窗口记忆**：位置大小存本地，换显示器时自动校正，不会把窗口丢到屏幕外。
- **导航边界**：在线工具只在 http/https 内跳转；本地页面的外链交给系统浏览器，`file:` 只能读网页目录内的文件。
- **内置网页包**：首页与示例工具被打进 exe；旁边放 `app/` 目录又能直接覆盖，方便改。
- **深色标题栏**：按窗口底色自动切换，Windows 11 下不会出现白条。

## 体积是怎么来的

| 组成 | 处理方式 |
| --- | --- |
| .NET 运行时 | 用 Windows 自带的 .NET Framework 4.8，不随包分发 |
| 浏览器内核 | 用系统 WebView2 运行时，不随包分发 |
| WebView2 托管封装、Newtonsoft.Json | Costura 压缩织入 exe |
| 原生 `WebView2Loader.dll` | 作为资源内置，启动时释放到数据目录并加入 DLL 搜索路径 |
| 首页与示例工具 | 压成 zip 作为资源内置 |

代价也要说清楚：只支持 Windows；依赖 .NET Framework 4.8 与 WebView2 运行时（Win10 1809+ / Win11 都自带）；没有 ARM64 原生构建。

## 已知限制

- 未做代码签名，首次运行可能触发 SmartScreen 提示；自动更新也没有签名校验，只校验 SHA-256。
- 每个在线工具一个 profile，首次打开会多占一点磁盘与内存；同时开十几个重站点仍会吃内存。
- 自动替换要求 exe 所在目录可写；放在 `Program Files` 时会退回“打开下载页”的提示。
- 同步只覆盖工具卡片，不同步 Cookie、登录态、本地 HTML 文件和窗口位置；本地路径跨机器需要自己拷贝对应文件。
- 单页 exe 支持在线外壳与本地目录整包；未做图标替换，生成物未签名，SmartScreen 可能拦截。
- Android 1.0 最多同时开 3 个工具页，固定 3 个进程槽；第 4 个按最久未用替换，APK 需要手动覆盖安装。iOS 1.0 仍是源码阶段，没有 `.ipa`，只做过模拟器构建。
- macOS / Linux 0.7.4 是跨平台预览：多窗口共享应用级 WebView 会话，不做每工具独立 Cookie 仓；已有单实例、托盘、全局热键、退出恢复、命令面板、阅读模式和状态点，但没有顶部标签栏和单页 EXE；安装包未在真机验证。
- 卡片可以在界面里增删改、右键管理并拖拽排序；首页拖放目前只接受网址，文件拖放仍需打开具体工具页。
- 独立窗口共用工具的 WebView2 profile，因此不会得到第二套登录态；从独立窗口触发的下载暂不进入统一下载中心。
- 分屏固定为左右两页，暂不支持上下分屏或三页；重启不会自动恢复分屏状态。
- 托盘菜单文字目前是中文，尚未做多语言。

## 路线图

3.0.1 之后工作台路线图冻结（4.0 转成 AI 无头浏览器方向），下列未勾选项不再推进，保留作为历史记录。

- [x] 3.0：浅色主题、动效 token、快捷键一览、书签导入（最终版本）
- [x] 2.7：全字段搜索
- [x] 2.3：空间分组　[x] 2.2：未读角标　[x] 2.1：卡片缩放与 CSS 注入
- [x] 0.5：WebDAV 配置同步 + 在线网页单页 EXE
- [x] 0.6：Android 客户端（Kotlin + WebView）
- [x] 0.7：macOS / Linux 客户端（Tauri 2，源码与 CI 已落地）
- [x] 0.7.1：桌面端接入统一更新清单
- [x] 0.7.2：桌面端下载校验与 Windows/Linux 自动替换
- [x] 0.7.3：桌面单实例、托盘、全局热键、退出恢复与桌面快捷方式
- [x] 0.7.4：桌面命令面板、阅读模式与在线工具状态点
- [ ] 0.7.4：macOS / Linux 安装包构建与真机验证
- [x] 0.8：iOS 客户端（SwiftUI + WKWebView，模拟器构建）
- [x] 1.0：Windows 稳定版 1.6.0 + 多平台统一更新清单
- [x] 1.1：工具快捷键、退出恢复标签
- [x] 1.2：卡片拖动排序与置顶
- [x] 1.3：`TinyShell.exe pack` 命令行单页 EXE
- [x] 1.4：本地 HTML 目录整包离线单页 EXE
- [x] 1.0 收尾：桌面自动替换、全平台发布流水线与 Windows 端到端升级
- [x] 1.8：工具分组/收藏/最近使用、双工具并排、独立窗口、统一下载中心与文件拖出
- [x] Android 应用内更新
- [ ] Android 多工具页
- [x] 界面内拖拽排序、置顶常用工具
- [x] 工具级快捷键（`Ctrl+1` 直达某个工具）
- [x] 启动时恢复上次打开的标签
- [x] `tinyshell pack` CLI：把任意 HTML 目录打成离线单页 EXE
- [ ] 给更新清单增加代码签名校验
- [ ] 更多本地示例：剪贴板历史、下载器、颜色取色器

## 目录结构

```
app/                    首页与示例工具（也是你的起点）
  home.html             工具宫格首页
  tools/notes/          本地便签
  tools/timer/          番茄钟
src/TinyShell/          C# 外壳
  Program.cs            启动、运行时检查、单实例
  ShellWindow.cs        窗口、标签栏、托盘、热键、WebView2、JS 桥
  TabStrip.cs           自绘标签栏
  ToolCatalog.cs        tools.json 映射、校验、内置默认列表、保存
  SyncService.cs        WebDAV 同步、ETag/412、墓碑合并、DPAPI 凭据
  SinglePageMode.cs     单页 exe 尾部读写与单页窗口
  PackCommand.cs        命令行 pack：网址、标题、尺寸、覆盖保护
  AppConfig.cs          app.json 映射与校验
  UpdateChecker.cs      版本清单读取与 URL / SHA-256 校验
  UpdateService.cs      下载、校验、替换 exe、回滚与重启助手
  ShellPaths.cs         路径约定、内置包解压
  SingleInstance.cs     互斥量 + 命名管道
  NativeBootstrap.cs    原生 loader 释放
  bridge.js             注入页面的 window.tiny
  UrlPrompt.cs          “新建网页标签”对话框
tools.json              默认工具列表（构建时复制到 dist）
android/                Android 0.6 工程（Kotlin + 原生 View + WebView）
  app/src/main/         卡片工作台、工具页、同步、Keystore、布局与内置页面
desktop/                macOS / Linux 0.7 工程（Tauri 2 + Rust）
  src-tauri/src/main.rs 工具库、窗口、WebDAV 与 tiny_call 分发
  README.md             跨平台构建、数据目录与边界
docs/                   截图与文档
build.ps1               打包脚本
```

## 文档导航

| 想了解 | 看这里 |
| --- | --- |
| 逐条改动与发布日期 | [CHANGELOG.md](CHANGELOG.md) · [跨平台时间线](docs/changelog.md) |
| 每个版本发了什么 | [docs/release-4.0.0.md](docs/release-4.0.0.md)、[docs/release-3.0.1.md](docs/release-3.0.1.md)（3.0 → 1.9 各版同目录） |
| 本机实测记录 | [docs/windows-3.0.1-verification.md](docs/windows-3.0.1-verification.md) 等同目录 `*-verification.md` |
| 和同类项目差在哪 | [docs/comparison.md](docs/comparison.md) |
| 常见问题 | [docs/faq.md](docs/faq.md) |
| 工具清单格式 | [docs/tools.md](docs/tools.md) · [examples/tool-packs/](examples/tool-packs/) |
| 架构与消息协议 | [docs/architecture.md](docs/architecture.md) |
| 打包、体积与发版 | [docs/packaging.md](docs/packaging.md) |
| 更新清单格式 | [docs/update-manifest.md](docs/update-manifest.md) |
| 配置项 | [docs/app-config.md](docs/app-config.md) |
| 签名与证书边界 | [docs/signing.md](docs/signing.md) · [SECURITY.md](SECURITY.md) |
| 参与开发 | [CONTRIBUTING.md](CONTRIBUTING.md) · [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) |

## 开发

```powershell
.\dist\TinyShell.exe --dev --app .\app
```

`--dev` 会打开开发者工具、右键菜单，并监听 `app/` 目录，改完保存页面自动刷新（首页与本地工具会一起重新加载）。

架构、消息协议与安全边界见 [docs/architecture.md](docs/architecture.md)；
打包、体积拆解与发布流程见 [docs/packaging.md](docs/packaging.md)。

## 许可

[MIT](LICENSE)


















