# 同类开源项目对比

> 数据截至 2026-12-10。Star 数取自 GitHub API；功能优先依据各项目 README、官网和实际发布物。对比范围是「把网页变成桌面/移动应用」和「多服务工作台」，不把 Electron、Tauri 这类底层框架本身算作同类产品。

## 先说结论

| 你的需求 | 更合适的选择 |
| --- | --- |
| 只把一个网站变成独立的桌面窗口，越小越好 | Pake |
| 想要图形界面、云端打包，同时出桌面和手机安装包 | PakePlus |
| 在 Linux 上用系统已有浏览器做零体积网页应用 | WebApp Manager |
| 把消息、邮箱、待办等服务收进一个工作台 | Ferdium |
| 多个网页工具 + 本地 HTML 页面 + 独立登录态 + 单站点定制 + 配置同步 | TinyShell |
| 想研究老式 Electron 打包参数 | Nativefier，但只建议作为历史参考 |

## 对比矩阵

| 项目 | 产品形态 | 运行时 | 平台 | 典型体积 | 多工具工作台 | 本地 HTML | 配置同步 | 移动端 | 维护状态 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **TinyShell** | 卡片工作台 + AI 无头浏览器（CDP / HTTP / MCP） | WebView2 / Android WebView / WKWebView / Tauri | Windows、Android、iOS；macOS/Linux 走 Tauri | Windows exe 5.28 MB；Android APK 2.88 MB | 是 | 是 | WebDAV | Android、iOS | 维护中（工作台 3.0.1 冻结，4.0 转向 AI 浏览器） |
| **Pake** | 单站点打包 CLI | 系统 WebView（Tauri） | macOS、Windows、Linux | 通常小于 10 MB | 否 | 支持本地静态构建 | 无 | 无 | 活跃，社区大 |
| **PakePlus** | 单站点打包 GUI | Tauri 2 + 原生移动壳 | 桌面三平台 + Android/iOS | 声称小于 5 MB | 否 | 支持静态 dist | 无 | Android、iOS | 活跃 |
| **Nativefier** | 单站点打包 CLI | Electron / Chromium | macOS、Windows、Linux | 常见 100 MB 以上 | 否 | 非主要场景 | 无 | 无 | 2023-09 归档 |
| **WebApp Manager** | 单站点启动器 | 系统已安装的浏览器 | Linux | 接近 0，不含浏览器 | 否 | 否 | 无 | 无 | 活跃，Linux Mint 维护 |
| **Ferdium** | 服务聚合工作台 | Electron / Chromium | macOS、Windows、Linux | Electron 级，通常上百 MB | 是，按服务组织 | 否 | 官方云或自托管 | 无原生移动端 | 活跃 |
| **Rambox CE** | 服务聚合工作台 | Electron / Chromium | macOS、Windows、Linux | Electron 级 | 是 | 否 | 云同步 | 无 | 2022-04 归档 |
| **marcStar** | 单站点 macOS 外壳 | Swift + WebKit | macOS | 很小，无自带引擎 | 否 | 否 | 无 | 无 | 活跃，个人维护 |
| **WebCatalog Desktop**（闭源，仅作参照） | 应用目录 + Spaces 工作台 | Chromium | macOS、Windows、Linux | 未公开 | 是，Spaces 分组 | 否 | 账号内同步 | 无 | 商业产品 |

## 一眼看优点与不足

| 项目 | 主要优点 | 主要不足 | 更适合谁 |
| --- | --- | --- | --- |
| **Pake** | 复用系统 WebView，包体常小于 10 MB；一条命令出桌面三平台；图标、快捷键、注入、代理、多窗口等定制齐全；社区大，GPL-3.0 带输出例外 | 一个网站一个应用、一个会话；没有卡片工作台和配置同步；在线 URL 无离线缓存；扩展不跟随；OAuth 可能被站点拒绝 | 只想要一个网站、一个独立小窗口 |
| **PakePlus** | 图形界面 + GitHub Actions 云打包，不用本地装 Rust/Node；桌面和 Android/iOS 同配置输出；中文支持好；体积控制到 5 MB 级 | 仍是单站点单应用；不做签名，产物只建议个人使用；依赖 GitHub Token 和 Actions；iOS 仍要 Apple 证书；源码范围受滥用限制 | 不想碰命令行、要手机包的个人用户 |
| **Nativefier** | 参数最全，图标、UA、注入、托盘、链接规则都能调；MIT；历史资料和 Docker 构建多 | 2023-09 已归档，不再跟进 Electron/Chromium 安全更新；每个应用捆绑 Chromium，常见 100 MB 以上；无工作台、同步、移动端和统一更新 | 研究老式 Electron 打包或复现旧项目 |
| **WebApp Manager** | 几乎零安装体积，直接复用系统浏览器；每个应用独立 profile，登录态隔离；自动抓图标、生成菜单入口；Linux Mint 维护 | 仅 Linux；依赖用户浏览器，浏览器升级或配置损坏会直接影响应用；无工作台、同步、自动更新、单文件导出；只适合 URL，不是本地 HTML 工作台 | Linux 桌面上的轻量网页应用 |
| **Ferdium** | 一个窗口聚合消息、邮箱、待办；工作区、多账号、未读角标、勿扰、服务休眠齐全；可匿名或自托管同步；Apache-2.0，社区活跃 | Electron 体积和内存开销大；定位偏消息/邮箱，不是通用网页工具工作台；无原生移动端；服务兼容性依赖 recipe/UA，个别站点异常 | 多消息服务、多账号聚合 |
| **Rambox CE** | 早期最完整的开源多服务 workspace 之一；工作区、多账号、扩展、Focus Mode 概念齐全；GPL-3.0，文档有历史价值 | 2022-04 归档；Electron 体积大且不再跟进浏览器安全更新；商业版转闭源，社区版停更；无本地 HTML、单页 EXE、跨端统一更新 | 研究早期工作台产品结构 |
| **TinyShell** | 多工具卡片 + 在线/本地页面混排；每个工具独立会话；Windows exe 5.28 MB；Windows/Android/iOS 原生壳；WebDAV 同步、单工具快捷方式、单页 EXE；1.8 增加工具分组/收藏/最近使用、双工具左右并排、独立窗口、统一下载中心与文件拖出；1.9 增加一键建卡自动识别、权限与隐私中心、手机扫码；2.0 增加工具商店与场景、按站点权限与审计、扫码互传、同步冲突与历史回滚、离线工作台；2.1 增加卡片级缩放与 CSS / JS 注入、外观面板（强调色 / 密度 / 动效）与 24 条商店目录；2.2 增加标题未读角标；2.3 增加可管理空间（新建 / 改名 / 换色 / 删除、空空间保留、拖拽归档）；2.4 增加网格 / 列表双视图与空间批量打开，2.5 增加工具页页内查找（`Ctrl+F`）与空间悬停直开，2.6 做视觉与交互打磨（图标底色、悬停浮起、吸顶分组、视图过渡）；SHA-256 校验 + 多源更新 + 过期清单过滤；3.0.1 起工作台冻结，4.0 把同一个 exe 转成 AI 无头浏览器（CDP / 本地 HTTP / MCP） | 社区小、单维护者；Windows 未做 Authenticode 签名；iOS 只有模拟器包；Android 最多 3 个工具页；8 个实验室功能目前只在 Windows 宿主实现；macOS/Linux 能力弱于 Windows；注入需重开卡片生效，外观设置不参与同步 | 个人或小团队的常用网页工具工作台 |

## Pake

**优点**

- 极轻：复用系统 WebView，不捆绑 Chromium，安装包通常不到 10 MB。
- 一条命令产出 macOS、Windows、Linux 安装包，也支持 GitHub Actions 云端构建。
- 定制项实用：图标、窗口、全局快捷键、沉浸式标题栏、拖拽、CSS/JS 注入、去广告、代理、多窗口。
- 既能打包在线 URL，也能打包本地 HTML 或静态目录；CLI 免费，图形版是付费产品，提供现成站点配方和一键更新。
- 社区规模大，活跃度高，GPL-3.0 带有「输出例外」，用 Pake 生成的应用可以自由分发。

**不足**

- 一个网站一个应用，没有多工具工作台，也没有统一的工具库和配置同步。
- 单个应用只有一个会话；同一服务要同时登两个账号，通常得做两个应用。
- 浏览器扩展不会跟着走；macOS/Linux 用 WebKit，和 Chromium 偶有渲染差异。
- 打包在线 URL 时没有离线缓存；断网就打不开，除非改成本地静态构建。
- 本地从源码打包需要 Node.js 和 Rust；Google 等登录方也可能拒绝内嵌 WebView 的 OAuth。

**对 TinyShell 的参照**：Pake 把「单站点、极小、跨平台」做到了很高完成度；TinyShell 没必要在这一层重复竞争，价值应放在工作台、独立会话和跨端配置同步上。

## PakePlus

**优点**

- 图形界面，不用本地装 Rust/Node，云端 GitHub Actions 打包，适合不想碰命令行的人。
- 同一套配置能出桌面三平台和 Android/iOS，覆盖比 Pake 更广。
- 支持静态 dist、本地打包、JS 注入和系统级 API 调用，做内部工具或轻客户端很方便。
- 体积控制得很好，官方口径是生成应用小于 5 MB。
- 中文界面和中文应用名支持较完整，对国内用户友好。

**不足**

- 仍然是一个网站一个应用，没有多工具工作台、统一卡片库或配置同步。
- 官方明确说明打包工具不做签名，生成应用只建议个人使用，不适合直接商用分发。
- 云端构建依赖 GitHub Token、Actions 和模板仓库；GitHub 不可用或被限流时，打包链路会受影响。
- iOS 最终安装仍要 Apple 证书和描述文件，工具本身不能替代签名流程。
- 仓库虽标 MIT，但 README 已说明因滥用问题「前端代码不再开源」，并把产物限定为个人使用；把它当作完全开源方案前需要确认当前源码范围。

**对 TinyShell 的参照**：PakePlus 证明了「GUI + 云打包 + 桌面/手机一起出」的需求真实存在；TinyShell 已经用自己的原生壳覆盖同类场景，但发布工程（签名、iOS 安装包）仍是短板。

## Nativefier

**优点**

- 老牌、成熟，MIT 许可证，参数非常全：图标、名称、User-Agent、JS/CSS 注入、托盘、内部/外部链接规则等。
- 一条命令把任意网页包成 Electron 应用，macOS、Windows、Linux 都能出。
- 有 Docker 镜像，跨平台构建和 CI 集成曾经很方便。
- 大量项目用过，遇到问题时历史资料多。

**不足**

- 仓库自 2023-09 起归档，README 明确写「unmaintained」，不再跟进 Electron/Chromium 安全更新。
- 每个应用都捆绑完整 Chromium，体积常见 100 MB 以上，内存占用也高。
- 生成的应用停留在打包时的 Electron 版本，浏览器漏洞不会自动修复。
- 一个网站一个应用，没有工作台、同步、移动端或统一更新链路。
- 本地构建依赖 Node.js；在非 Windows 平台构建 Windows 包还要 Wine。

**对 TinyShell 的参照**：Nativefier 是「不要重复造 Electron 壳」的反面教材；TinyShell 用系统 WebView 和原生壳，体积和维护成本都更低。

## WebApp Manager

**优点**

- 几乎不增加安装体积，直接复用系统里已装的 Firefox、Chromium、Chrome 或 Vivaldi。
- 每个网页应用可以选独立浏览器 profile，登录态互不干扰。
- 自动抓取图标、选择分类、生成应用菜单入口，使用路径非常短。
- Linux Mint 维护，GPL-3.0，和桌面环境结合自然。
- 没有自带浏览器引擎，启动和内存表现接近「另开一个浏览器窗口」。

**不足**

- 只支持 Linux，没有 Windows、macOS 或移动端。
- 依赖用户已安装的浏览器；浏览器升级、配置损坏会直接影响应用。
- 没有多工具工作台、配置同步、自动更新或单文件导出。
- 只适合网页 URL，不是本地 HTML 工作台。
- 不同浏览器对「独立窗口」的支持不一致，行为会随浏览器变化。

**对 TinyShell 的参照**：WebApp Manager 是「零体积」的极限方案，但它把运行时完全交给浏览器；TinyShell 选择自带壳，换来了跨平台和可控的会话隔离。

## Ferdium

**优点**

- 一个窗口聚合大量消息、邮箱和生产力服务，支持工作区、多个账号、未读角标、勿扰和 Todo。
- 支持自定义服务，找不到现成 recipe 也能自己加 URL。
- 可以匿名使用，也可以官方云同步或自托管 Ferdium Server。
- 服务 hibernation 能降低长期开着多个服务时的资源占用。
- Apache-2.0，社区活跃，桌面三平台都有包。

**不足**

- Electron 架构，安装包和内存占用都明显高于系统 WebView 方案。
- 产品定位偏消息/邮箱聚合，不是通用网页工具工作台；本地 HTML、单页 EXE、卡片快捷方式不是它的能力。
- 没有原生移动端，手机端仍需各服务自己的 App。
- 服务兼容性依赖 recipe 和 User-Agent，个别站点会显示异常。
- 多服务长期开启时，资源开销仍然存在，hibernation 只是缓解。

**对 TinyShell 的参照**：Ferdium 证明了「工作台 + 多账号 + 同步」的产品价值，但也说明 Electron 聚合方案的体积代价；TinyShell 的卡片模型更轻，但服务深度和生态远不如 Ferdium。

## Rambox Community Edition

**优点**

- 早期最知名的开源多服务 workspace 之一，工作区、多账号、扩展、Focus Mode 等概念完整。
- GPL-3.0，社区曾积累大量用户和文档。
- 对理解「把多个 Web 服务收进一个桌面窗口」的产品结构有参考价值。

**不足**

- 仓库 2022-04 归档，已停止维护；继续使用会积累 Electron 和浏览器安全风险。
- Electron 体积和内存开销大。
- 商业版转向闭源/付费，社区版没有后续更新。
- 没有本地 HTML 工作台、单页 EXE 或跨端统一更新。

**对 TinyShell 的参照**：Rambox CE 说明「工作台」不是新概念，难的是长期维护、跨端一致和更新安全；这正好是 TinyShell 需要持续补的工程能力。

## marcStar

**优点**

- 用 Swift + WebKit 写原生壳，只做「把网站放进一个干净窗口」这一件事，体积和内存都很轻。
- 隐私取向明确：不做跟踪、不加多余入口，窗口里只有那个站点。
- 开源、代码量小，适合当作 macOS 原生外壳的实现参考。
- 对「每天在几个 Web 应用之间切换」的人，独立窗口能明显减少标签干扰。

**不足**

- 只有 macOS，没有 Windows / Linux / 移动端。
- 一个网站一个应用，没有工作台、卡片库、独立会话管理或配置同步。
- 不做注入、缩放、去广告这类站点级定制，站点什么样就什么样。
- 个人项目，功能面和长期维护强度都有限。

**对 TinyShell 的参照**：marcStar 说明「少即是多」也有市场；TinyShell 保留工作台的同时，用 2.1 的外观面板把界面收敛得更安静（减少动效、紧凑密度），是同一诉求的不同解法。

## WebCatalog Desktop（闭源，仅作参照）

**优点**

- 目录规模是同类里最大的，官方口径 65,000+ 应用，名称和图标都配好，点安装就能用。
- 一个应用里可以同时登多个账号，各自独立会话，侧栏切换。
- Spaces 把应用和账号按项目分组，一个窗口一套上下文，还带独立图标和快捷键。
- 链接规则、菜单栏/托盘常驻、自定义 CSS / JS 都能在应用内改，不用重新打包。
- 未读角标在 macOS、Windows、Linux 都支持，而不只是 Mac。

**不足**

- 闭源商业产品，不能自己改、不能自托管，长期依赖厂商。
- 基于 Chromium，体积和内存都在 Electron 量级。
- 目录越大，应用质量越参差，个别站点仍要手动调 UA 或注入。
- 没有本地 HTML 工作台、单页 EXE 导出这类「自己做工具」的能力。

**对 TinyShell 的参照**：2.1 吸收了它三点——应用内改 CSS / JS（不用重新打包）、按卡片调缩放、以及更大的目录（商店 12 → 24 条）；2.2 补上未读角标；2.3 把「工具分组」升级成 Spaces 式的空间（新建 / 改名 / 换色 / 删除、空空间保留、拖拽归档），但仍是单账号模型，Spaces 里「一套空间配一套账号」那层没有跟进。

## 这一轮补了什么

按上面对比里 TinyShell 明显缺的项，2.1.0 做了三件事：

1. **卡片级注入与缩放**（对标 Pake 的 `--inject`、WebCatalog 的应用内自定义）：编辑卡片即可写 CSS / JS、选注入时机、设 70%–200% 缩放，写进 `tools.json` 的 `inject` 与 `zoom`，打开卡片时由 `Injection.Build` 与 `ZoomFactor` 生效。
2. **外观面板**（对标 marcStar 的「安静界面」与 WebCatalog 的视觉完成度）：6 种强调色、舒适 / 紧凑密度、减少动效，全部走 CSS 变量，切换即时生效。
3. **商店扩到 24 条**（对标 WebCatalog 的目录思路）：补 AI、影音两类，覆盖 ChatGPT、Claude、DeepSeek、Figma、Excalidraw、Photopea、Notion、飞书、哔哩哔哩等常用站点。

2.2.0 又补上一项：

4. **卡片未读角标**（对标 WebCatalog / Ferdium 的 badges）：解析工具页标题开头或结尾的 `(3)`、`[5]`，画成卡片角标，超过 99 显示 `99+`，打开即清零，外观面板可关；提供 `window.tiny.getUnread()` 给自定义面板。只认标题首尾括号，实测正文里的年份不会被误判。

2.3.0 再补一项：

5. **空间分组**（对标 WebCatalog Spaces，取「可管理容器」这层）：`tools.json` 新增 `spaces` 清单，侧栏可新建、改名（级联改卡片 `group`）、换色、删除（卡片退回未分组），空空间保留，卡片可拖进侧栏或右键「移动到空间…」；老库按已有分组名自动补齐。

2.4.0 再补两项：

6. **网格 / 列表双视图**（对标 WebApp Manager、Tangram、WebCatalog 的紧凑列表）：顶栏一键切换，列表模式一行一个工具、图标 30px、说明单行，右侧保留置顶、状态点、未读角标与来源标签；纯 CSS 换布局，复用同一份卡片 DOM，所以拖拽排序、右键菜单、快捷键在两种视图里行为一致，选择写在本机 `tinyshell.look` 的 `view` 字段。
7. **空间一次开一组**（对标 WebCatalog Spaces 的 launch all）：编辑空间弹窗底部「打开这一组」显示卡片数，按侧栏顺序逐个 `openTool`，上限 8 个并给出提示，打开后进入最近使用；空空间为禁用态。

2.5.0 再补三项（参照 Webspace、Ferdium 与浏览器自带能力）：`find-in-page` 是浏览器级基础动作，同类里目前只有 Webspace 把它写进卖点，Ferdium / Rambox 都靠网页自身；小壳的工具页此前完全没有查找，这轮补上——页内查找用 CSS Custom Highlight API（`CSS.highlights` + `::highlight()`）直接画在文本上，不插入 `<mark>`、不动站点 DOM，所以 React / Vue 站点重绘也不会被改坏，并用 `MutationObserver` 在 SPA 重绘后重算命中、保留序号；老内核退化成 `window.find` 逐个跳。空间项悬停直接给出「打开这一组」箭头，命令面板也会列出各空间的批量打开项，把 2.4 埋在弹窗里的动作提到一层可达。

2.6.0 不加功能，只把观感补齐：图标格按工具自身颜色混出深色底（`color-mix`）、卡片悬停抬 2px 并带柔和投影、分组标题滚动时吸顶成玻璃条、网格 / 列表切换淡入 200ms、命令面板选中项加 2px 强调色竖条、搜索无结果时直接给「清空搜索」。这类「设计完成度」正是 WebCatalog（闭源）长期领先同类开源项目的地方——Ferdium、Rambox CE 的功能不缺，缺的是细节层级与动效节奏；小壳这轮用纯 CSS + 几行渲染逻辑补上，没有引入任何依赖，exe 只涨了 1.5 KB。

2.7.0 补的是「找得到」：卡片索引从名称 + 说明扩到 id、空间名、在线 / 本地类型、URL 原文与域名、去 `www.` 的域名、路径，`tinypng.com` 这类输入可直接定位；查询按空格分词做 AND，命令面板同规则；商店加了按名称 / 说明 / 分类 / 标签过滤的搜索框与命中计数。WebCatalog、Rambox 的搜索通常只覆盖标题，Ferdium 按服务名匹配；卡片一多，「记得域名但记不住名字」是最常见的找法，这轮把它补齐。

3.0.0 收的是「看得久」，四项都对得上同类项目的长期短板：**浅色主题**——Ferdium、Rambox CE、Pake 默认都是深色或跟随系统单套配色，WebCatalog 有浅色但闭源；小壳这次把 176 处硬编码深色表面收成变量，浅色不是反相而是另一套取值，强调色自动换深一档，浅色正文对比度实测 6.3–17.1（AA）。**动效 token**——同类项目普遍把时长散落在各处（`.12s`、`.2s`、`.3s` 混用），改一次手感要全局搜索；这里收成 140 / 190 / 240ms 三档加一条 `cubic-bezier(.2,.7,.2,1)`，59 处过渡统一走变量。**快捷键一览**——Ferdium 有 `Ctrl+?` 的快捷键表，Rambox、Pake 只有文档；小壳按 `?` 直接弹 9 条键位，命令面板也能搜到。**书签导入**——Ferdium 与 WebCatalog 都支持导入浏览器书签，Pake / PakePlus 完全不做；小壳补上 HTML / JSON 双格式、域名归一化去重、跳过非 http(s)、单次 120 张与逐张进度。做完这版即封版，`latest.json` 冻结在 3.0.0，仓库仍公开可 star / fork。

仍不跟进的部分：Ferdium 的**服务休眠 / 勿扰模式**要宿主侧冻结或丢弃 WebView 进程、并接管通知，属于运行时改造，不做「半成品开关」；**卡片标签 tags** 会新增数据字段，牵动 Android 1.0.0 与 Tauri 旧客户端的兼容承诺，暂缓；Spaces 里「每个空间一套账号、独立图标与快捷键」同样要重做 profile 模型，成本高于收益。

## TinyShell 自身

**优势**

- 一个窗口管理多张工具卡，在线网站和本地 HTML 页面可以混排，不需要在浏览器标签里翻找。
- 每个工具独立 WebView2 profile / Android partition，登录态、Cookie、缓存互不串。
- Windows exe 约 5.28 MB，Android APK 约 2.88 MB，不捆绑 Chromium，也不要求用户装 Node 或 .NET。
- 2.3 起分组升级成空间：可新建、改名、换色、删除，空空间保留，卡片拖进侧栏即归档，删空间只把卡片退回未分组；2.4 起可在网格 / 列表之间切换密度，并能一键打开整个空间的卡片；2.5 起工具页按 `Ctrl+F` 就地查找、命中高亮可前后跳，空间项悬停即可整组打开；2.6 起图标按工具上色、卡片悬停浮起、分组标题吸顶、视图切换有过渡。
- 1.8 起可以收藏常用项、保留最近使用，两个工具能在同一窗口左右并排或拆成独立顶层窗口，网页下载统一进入下载中心并可直接拖到资源管理器。
- 单工具桌面快捷方式、单页 EXE 导出、WebDAV 配置同步、托盘/全局热键/开机启动，都是围绕「常用工具」做的。
- 2.1 起每张卡片能单独缩放和注入 CSS / JS，等价于把 Pake 的 `--inject` 做进了图形界面，而且不用重新打包；外观面板提供强调色、密度与动效三档。
- 更新清单带版本、大小和 SHA-256，下载后校验再安装；1.4.4 起补了 TLS 1.2，1.4.5 起支持 Pages / jsDelivr / raw 三源回退，1.4.7 起清单并行竞速，1.4.8 起忽略低于当前版本的过期清单，并把下载顺序改为 Pages 优先。
- Windows、Android、iOS 三端都有自己的原生壳，macOS/Linux 用 Tauri 接入，不依赖一套 Electron 打天下。
- 1.6.0 在 Windows 宿主内加入 8 个实验室：局域网快传、Whisper 转写、硬件监控、ZXing 扫码、API 调试、Syncthing、SAPI 朗读与 Ollama 对话；大二进制和模型不塞进 exe，只做检测与调用。

**不足**

- 社区规模小，基本是单维护者项目，bus factor 明显低于 Pake、Ferdium。
- Windows 发布 exe 目前没有 Authenticode 签名，SmartScreen 可能提示未知发布者；`scripts/sign-windows.ps1` 与 Release CI 的签名步骤已就绪，等证书。
- iOS 只有 Simulator 构建，没有 `.ipa`、TestFlight 或 App Store 包；`.github/workflows/ios-release.yml` 已写好，等 Apple 证书与描述文件。
- Android 1.0.0 起支持系统分享、`tinyshell://` 与扫码导入，仍有 3 个工具标签和 3 个独立进程槽，上限固定为 3，不能像桌面版一样无限开；第 4 个会按最久未用替换。
- macOS/Linux 的 Tauri 0.7.4 已补命令面板、阅读模式、状态点、单实例、托盘、全局热键、退出恢复，但仍共享应用级 WebView 会话，没有每工具独立 Cookie 仓，也没有单页 EXE；包由 CI 构建，未在真机验证。
- 更新仍依赖 GitHub Pages / raw / jsDelivr / Release 这一套生态；jsDelivr 分支缓存可能长期返回旧清单，1.4.8 只能忽略它，不能强制刷新。
- 已安装的 1.4.7 客户端没有过期清单过滤；如果 jsDelivr 先返回 1.4.5，可能误判为「已是最新」。1.4.8 起才稳定。
- 没有浏览器扩展生态、没有应用目录/配方市场、没有国际化、没有崩溃上报；工具库仍以手动添加为主。
- 没有 Ferdium 那种服务休眠 / 勿扰模式：卡片常驻会话把内存留在那里，通知也仍由各站点自己弹。
- 2.5 的页内查找只查主文档，不进入 iframe 与跨域子页；高亮依赖 Chromium 105+ 的 `CSS.highlights`，老内核只做跳转不画底色；首页 `Ctrl+F` 是卡片搜索，不是页内查找。
- 卡片只能归入一个空间，没有多标签分类；列表视图也不支持点表头排序。
- 1.8 的分屏固定为左右两页，不支持上下分屏、三页或重启自动恢复；独立窗口共用工具 profile，且从独立窗口触发的下载不进入统一下载中心。
- 8 个实验室功能只在 Windows 宿主实现：Android / iOS / Tauri 没有对应桥接；局域网是自有 HTTP 服务，不是 LocalSend 协议；桌面实验室扫码只支持图片，手机扫码走 ZXing 相机；Whisper / Syncthing / Ollama 依赖用户自行安装；TTS 走 SAPI，不是 Piper 神经语音。

**边界**

TinyShell 不适合「只想要一个网站、一个独立窗口」的极简需求，那种场景 Pake 更直接；它也不适合需要代码签名、商用分发和完整售后的团队。它的位置是「个人或小团队的常用网页工具工作台」。

## 选型建议

1. **单站点、桌面、极致小体积**：选 Pake。CLI 免费，功能成熟，社区大。
2. **单站点、要 GUI、要手机包**：选 PakePlus，但接受「不签名、个人使用」的限制。
3. **Linux、零安装体积、用现有浏览器**：选 WebApp Manager。
4. **消息/邮箱/待办聚合**：选 Ferdium；Rambox CE 已归档，不建议新装。
5. **多工具卡片、本地页面、独立会话、WebDAV 同步、Windows/Android/iOS**：TinyShell 是目前少数同时覆盖这些点的开源方案。
6. **需要商用签名和正式分发**：以上项目都不直接解决，应该走 Tauri/Electron 自建并配 Windows Authenticode、Apple Developer 和 Google Play 签名。

## 对 TinyShell 的维护建议

按现有产品策略，以下只作为维护、发布和兼容性工作，不作为新增功能承诺：

- 补 Windows Authenticode 签名和 iOS `.ipa`/TestFlight 流水线，降低「未知发布者」和「只有模拟器包」带来的信任成本。
- 更新源已做 Pages 优先，jsDelivr / GitHub Release 作为回退；下一步是评估是否把 jsDelivr 从检查源降级，避免 1.4.7 旧客户端继续被分支缓存误导。
- 建立兼容矩阵：WebView2 版本、Android OEM 启动器遮罩、iOS 系统版本、Tauri 桌面三平台各跑一遍冒烟。
- 定期跟进 Tauri、WebView2、Android SDK/Kotlin 和依赖库的安全更新；清单签名与 SHA-256 校验继续保持。
- 补可复现构建说明、发布 runbook、issue 模板和故障排查文档，降低单维护者风险。

## 参考

- [Pake GitHub](https://github.com/tw93/Pake) · [Pake 官方说明](https://pake.run/zh)
- [PakePlus GitHub](https://github.com/Sjj1024/PakePlus) · [PakePlus 文档](https://sjj1024.github.io/PakePlus/zh/guide/)
- [Nativefier GitHub（已归档）](https://github.com/nativefier/nativefier)
- [WebApp Manager GitHub](https://github.com/linuxmint/webapp-manager)
- [Ferdium GitHub](https://github.com/ferdium/ferdium-app) · [Ferdium 官网](https://ferdium.org/)
- [Rambox Community Edition（已归档）](https://github.com/ramboxapp/community-edition)
- [marcStar（Product Hunt 发布页）](https://www.producthunt.com/products/marcstar)
- [WebCatalog Desktop 与 Pake 对比](https://webcatalog.io/en/blog/webcatalog-vs-pake) · [WebCatalog 与 Nativefier 对比](https://webcatalog.io/nl/blog/webcatalog-desktop-vs-nativefier)
- [TinyShell 仓库](https://github.com/wj5666619/TinyShell) · [Windows 2.1.0 校验](windows-2.1.0-verification.md) · [Windows 2.0.0 校验](windows-2.0.0-verification.md) · [Android 1.0.0 校验](android-1.0-verification.md) · [iOS 0.8.0 校验](ios-0.8.0-verification.md)






