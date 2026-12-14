# 变更记录

## [4.0.0] - 2026-12-14（形态转向：AI 无头浏览器）

同一份 exe 换了默认形态，工作台功能不再新增。

### 新增

- **AI 无头浏览器模式**：不带参数启动即进入，隐藏窗口 + 托盘常驻，同时开三条通道。
  - CDP：默认 `127.0.0.1:9222`，Playwright `connectOverCDP`、Puppeteer `browserURL` 直连。
  - 本地 HTTP：默认 `127.0.0.1:9333`，`/health`、`/navigate`、`/click`、`/type`、`/press`、`/eval`、`/text`、`/html`、`/screenshot`、`/pdf`、`/wait`、`/viewport`、`/cookies`、`/back`、`/forward`、`/reload`、`/shutdown`；支持 `--api-token` 与 CORS。
  - MCP：`--mcp` 起 stdio JSON-RPC，16 个工具，截图以图片内容返回。
- **`--ui`**：保留原工作台，界面与 3.0.1 一致。
- **托盘图标**：打开工具工作台 / 复制接口地址 / 复制 CDP 地址 / 打开数据目录 / 退出，双击开工作台。
- **新参数**：`--ai`、`--headless`、`--mcp`、`--ui`、`--ai-visible`、`--cdp-port`、`--api-port`、`--profile`、`--ai-url`、`--api-token`、`--nav-timeout`。
- **无界面截图 / PDF**：走 DevTools 协议 `Page.captureScreenshot` / `Page.printToPDF`，不依赖窗口可见性。

### 修复

- **误报「所有更新源均不可用」**：远端清单版本低于本地时（本地跑 4.0.0、`latest.json` 还是 3.0.1）会被记成源失败，全部源都旧就抛异常。现在只要有任意一个源拿到合法清单且版本不比本地新，即判定已是最新，其余源超时或被墙不再算失败。
- **自动检查打扰**：启动时的更新检查失败不再弹托盘气泡，只写日志；手动「检查更新」仍给出明确结果。

### 构建与校验

- exe：5,532,160 B（5.28 MB），FileVersion `4.0.0.0`，SHA-256 `55fb58795af178a955cd14b2de6e49a6242dabfd73bc0327a34d497aa0d77f8b`，本机 `build.ps1 -OutDir dist-ai` 构建并逐项实跑，见 `docs/windows-4.0.0-verification.md`。
- 一键包：`TinyShell-4.0.0.zip` 5,152,281 B。

## [3.0.1] - 2026-12-12（补丁：只修 Bug）

封版后的第一个补丁，只修问题，不加功能。

### 修复

- **卡片缩放越界后无法编辑**：`ToolCatalog` 加载时把 `zoom` 夹到 0.5–3.0，而编辑器保存校验是 0.5–2.0、下拉最大 200%。手改或旧客户端写下的 2.1–3.0 卡片打开正常，但改任何字段都会提示「缩放范围是 0.5 到 2.0」，等于卡死不可编辑。加载时统一夹到 0.5–2.0，三处口径对齐。
- **对比文档数字与状态过期**：`docs/comparison.md` 三处体积仍写 5.20 MB，改为实际值；TinyShell 状态从「活跃，个人维护」改为「封版（3.0.1 后不再更新）」。

### 仓库卫生

- `app/offline/`（离线正文缓存）加入 `.gitignore`，避免运行时数据被误提交。
- 删除未被任何页面引用的 `docs/site-3.0.0-top.png`。

### 构建与校验

- exe：CI `build` 工作流（windows-latest、.NET Framework 4.8 + `build.ps1`）产物，5,465,088 B（5.21 MB），FileVersion `3.0.1.0`，SHA-256 `3388839bc1b248f459328163e4bbd29f401c71aca954792b135a41eb4ee9f253`。
- 一键包：`TinyShell-3.0.1.zip` 5,118,046 B，SHA-256 `c46bfa079c93bf8138353e3562c00f1687a8ea2a9b00cb66e16fba5a5194f473`。
- 源码层面两处改动都有 diff 与文档对照；二进制来自 CI 干净构建，未在本机二次实跑（打包机不可用），细节见 `docs/windows-3.0.1-verification.md`。

## [3.0.0] - 2026-12-10（最终版本，功能封版）

收官版本，不再新增功能。四项补齐长期缺的能力，随后项目封版。

### 浅色主题

- 外观面板新增「主题：深色 / 浅色 / 跟随系统」，选择写入 `tinyshell.look.theme`，重启保持；跟随系统时监听 `prefers-color-scheme` 实时切换。
- `html[data-theme="light"]` 一套独立变量：底 `#f4f6f9`、侧栏 `#eceff4`、面板 `#fff`、描边 `#dce2e9`、正文 `#161c24`、次要文字 `#566172`。
- 浅色下强调色换深一档（`#0f9d8c` / `#2f6fd0` / `#7b4fd0` / `#b5721a` / `#c94f4f` / `#3f9e46`），并同步 `<meta name="color-scheme">`，滚动条与表单控件一起变色。
- 原先 176 处硬编码深色表面（`#12171d`、`#0d1115`、`#0b0f13` 等）改成 `--panel` / `--panel-hover` / `--panel-active` / `--rail`，图标格 `color-mix` 基色改用 `--tile-base`；`.toast` 保持深底浅字。
- 实测对比度：`.name` 17.13、`.nav-item` 14.70、`.desc` 6.27、`.hint` 6.30、`.eyebrow` 5.08、`.badge` 5.03，全部过 WCAG AA。

### 动效统一

- 7 种过渡时长（120–340ms）与 5 条缓动收敛为 `--dur-fast: 140ms` / `--dur: 190ms` / `--dur-slow: 240ms` 加 `--ease: cubic-bezier(.2,.7,.2,1)`。
- 59 处 `transition` 改为 `var(--dur-*) var(--ease)`，仅保留卡片入场 `card-in .34s` 与状态点 `health-pulse 1.2s ease-in-out`（呼吸效果需要原速）。
- 「减少动效」开关不变，一关仍然全关。

### 快捷键一览

- 任意界面按 `?` 打开，列出 9 条键位：`Ctrl+K`、`Ctrl+F`、`Ctrl+Alt+R`、`Ctrl+Shift+Alt+T`、`?`、`Esc`、`Enter`、`↑ ↓`、右键菜单。
- `Esc` 或点遮罩关闭；命令面板新增「快捷键一览」，搜「快捷键」即可打开。

### 从浏览器导入书签

- 接受 Chrome / Edge / Firefox 导出的书签文件（Netscape HTML 或 Chromium JSON），也接受 `.htm` 单页。
- JSON 按 `type === 'url'` 递归取节点；HTML 用 `<a href>` 解析并剥掉标签。
- URL 归一化：只收 `http` / `https`，去掉 `#锚点`、`www.` 前缀与尾部斜杠，再与现有卡片比对去重。
- `javascript:`、`chrome://`、`file://` 等一律跳过并计入「跳过 N 个」，单次上限 120 张。
- 先预览（图标颜色按域名哈希从六色里取），确认后逐张调用 `saveTool` 建卡，实时显示进度与「导入完成：新增 N 张卡片」。

### 封版声明

- 页脚常显「最终版本 3.0.0 · 项目已归档，仅保留源码、文档与历史 Release」。
- 版本号 3.0.0 / FileVersion 3.0.0.0；`latest.json` 停在 3.0.0，备用镜像同版本，3.0.0 检查更新只会提示已是最新。
- 不再发布新版本，`latest.json` 冻结在 3.0.0；仓库保持公开，可 star、fork、提 Issue，源码、文档、Pages 站点与全部历史 Release 长期可访问。

### 兼容与验证

- 只改 `app/home.html` 与版本号，不动 `tools.json`、桥接方法、更新协议；Android 1.0 与 Tauri 0.7.4 客户端读同一份数据结构，不受影响。
- Windows `dist\TinyShell.exe` 5,468,672 B（5.22 MB），FileVersion 3.0.0.0；`TinyShell-3.0.0.zip` 5,129,048 B。
- 实测（CDP 读真实 DOM，dev 与构建后的 exe 各跑一遍）：深色扫描 0 处误留浅色表面；浅色主页与六个弹层扫描只剩强调色元素；`?` 打开后 9 行、`Esc` 关闭；书签样例 5 条 → 可导入 3、跳过 2，端到端导入 14 → 15 张、删卡回 14；主题切换写入 `look.theme` 并回读正确。见 `docs/windows-3.0-verification.md`。

## [2.7.0] - 2026-12-10

一次「找得到」的修正：卡片一多，搜索只认名称和说明就不够用了。

### 搜索

- **索引扩到全字段**：每张卡现在把名称、说明、id、所在空间名、类型（在线 / 本地 / 离线）、URL 原文，以及域名、去掉 `www.` 的域名、路径、首段路径一起编进 `dataset.search`。输入 `tinypng.com`、`github.com/xxx` 或空间名都能直接落到位。
- **多词一起命中**：查询按空格分词，每个词都要命中同一张卡才显示。搜 `在线 压缩` 得到的就是「在线的压缩工具」，不会被一个泛词带偏。
- **命令面板同步**：`Ctrl+K` 里输域名也能定位，不再只认标题和副标题。
- **商店可搜**：商店顶部新增搜索框，按名称、说明、分类、标签实时过滤，右侧常显「命中 5 / 24」；无结果时提示「商店里没有匹配「x」的工具」，Esc 先清空再关窗；打开商店自动聚焦输入框。

### 兼容与验证

- 只改 `app/home.html`，不动 `tools.json`、桥接和更新协议。
- Windows `dist\TinyShell.exe` 5,464,576 B（5.21 MB），FileVersion 2.7.0.0；`TinyShell-2.7.0.zip` 5,125,197 B。
- 实测（CDP 读真实 DOM）：`tinypng.com` → 1 张、`压缩` → 1 张、`excalidraw` → 1 张、`本地` → 10 张、清空 → 14 张；商店 `图` → 10/24、`设计` → 5/24、`压缩` → 4/24、`zzz` → 0。见 `docs/windows-2.7-verification.md`。
- 已知行为：AND 语义下 `在线 设计` 为 0 条（默认工具库里没有含「设计」的卡），如需更宽松可退化为 OR。

## [2.6.0] - 2026-12-10

一次纯体验打磨：不给工作台加新功能，只把「看起来」和「摸起来」补齐。

### 视觉

- **图标底色跟着工具走**：卡片与命令面板的图标格用各工具自己的颜色调出一层深色底（`color-mix` 混 14%），不再是一律的深灰方块；十六个字母图标终于各有各的性格。
- **卡片浮起**：悬停抬 2px、加一层柔和投影和极淡的强调色外圈，图标放大 4.5%，右侧箭头由 50% 淡入到实色；列表视图只加投影不位移，保持一行的稳定感。
- **分组标题吸顶**：滚动长列表时「01 在线工具 / 02 本地页面」贴在顶栏下方，背后是 88% 不透明 + 10px 高斯模糊的玻璃条，滚到哪一段一眼就知道。
- **背景环境光**：整页背后一层极淡的径向渐变（跟随强调色），纯黑不再发闷；强调色换成橙 / 紫时这层光一起变。
- **场景条**：横向滑动时藏掉滚动条，右侧 40px 渐隐提示「还有内容」；悬停时卡片上浮 1px。

### 体验

- **视图切换有过渡**：网格 ⇄ 列表不再瞬间重排，网格淡入并上移 3px（200ms），眼睛跟得上。
- **命令面板**：入场位移更大（-8px + 0.988 缩放），选中项左侧多一条 2px 强调色竖条，图标格跟着变成强调色底。
- **搜索无结果不再是死胡同**：空状态里直接给「清空搜索 / 查看全部工具」按钮，一键回到全量列表；空状态图标改成强调色渐变底。
- **侧栏空间空态**：还没有空间时给一句「点上方「+」新建一组，或把卡片拖到侧栏」，不是一片空白。
- **焦点与滚动条**：侧栏项的焦点环改成内描边（不再被圆角裁掉），主区滚动条悬停变亮，搜索框聚焦光晕从 2px 加到 3px。

### 兼容与验证

- 只改 `app/home.html`（样式 + 少量渲染逻辑），不动 `tools.json` 结构、不动桥接、不动更新协议；旧库、旧空间、旧外观设置直接沿用。
- 「减少动效」开关和系统 `prefers-reduced-motion` 覆盖全部新增动画。
- Windows `dist\TinyShell.exe` 5,458,944 B（5.21 MB），FileVersion 2.6.0.0；`TinyShell-2.6.0.zip` 5,120,993 B。
- 实测：悬停 / 吸顶 / 视图切换 / 空状态按钮 / 命令面板 / 列表视图逐项截图确认，见 `docs/windows-2.6-verification.md`。

## [2.5.0] - 2026-12-10

工具页里按 Ctrl+F 就地查找，空间一眼就能整组打开。

### 新增

- **页内查找**：任意工具页按 `Ctrl+F`（首页则聚焦顶部搜索框），右上角出现深色查找栏：输入即高亮全部命中，`Enter` / `Shift+Enter` 前后跳转，计数显示「3/42」，`Esc` 关闭并清掉高亮。用 CSS Custom Highlight API 画在文本上，不往页面 DOM 里塞 `<mark>`，所以 React / Vue 站点不会被改坏；单页应用重绘正文后会自动重算命中。旧内核退化为 `window.find` 逐个跳转。宿主新增 `findInPage` 桥接与 `assets/FindBar.js`。
- **空间悬停直开**：侧栏空间项悬停（或键盘聚焦）时右侧出现小箭头，点一下就是「打开这一组」，不用再右键进弹窗；空空间不显示箭头。
- **命令面板加空间**：`Ctrl+K` 里多出「打开这一组：设计」这类条目，按空间分组批量打开，配合键盘就够了。

### 验证

- Windows `build.ps1`：`dist\TinyShell.exe` 5,457,408 B（5.20 MB），FileVersion 2.5.0.0；`TinyShell-2.5.0.zip` 5,119,317 B。
- 隔离实例实测：草料二维码页 `Ctrl+F` 输入「生成二维码」，计数 `1/3`、当前命中画成琥珀色、`Enter` → `2/3`、`Shift+Enter` → `1/3`、`Esc` 后查找栏与高亮一起消失；首页 `Ctrl+F` 聚焦搜索框且不弹查找栏；空间悬停出现箭头，点击后打开组内工具；`Ctrl+K` 搜「打开这一组」只留对应空间条目。
- 截图：`docs/windows-2.5-find.png`、`docs/windows-2.5-space.png`。

### 已知边界

- 高亮依赖 `CSS.highlights`（Chromium 105+，当前 WebView2 满足）；老内核只做跳转、不画底色，计数显示「命中」。
- 查找只覆盖主文档，不进入 iframe / 跨域子页；页面用 `background-clip:text` 的透明文字（个别站点头图）底色不明显，但仍能跳转和计数。
- 首页 `Ctrl+F` 走的是卡片搜索，不是页内查找；要看首页源码请用命令面板。

## [2.4.0] - 2026-12-10

工作台两种密度，空间一次开一组。

### 新增

- **列表视图**：顶栏搜索框右侧新增网格 / 列表切换。列表模式一行一个工具，图标 30px、说明收成单行，右侧仍是置顶、状态点、未读角标和来源标签，一屏能看十几个；选择写在 `tinyshell.look` 的 `view` 字段里，重启和同步都不影响，卡片 DOM、拖拽排序、右键菜单完全复用。
- **空间「打开这一组」**：右键空间 →「编辑空间」，弹窗底部新增按钮，直接显示这一组有多少张卡片。点一下按侧栏顺序逐个打开，最多一次开 8 个（超出会提示「本次打开前 8 个」），打开的卡片照常进入「最近使用」。
- **`window.tiny` 不变**：两个功能都只用现有桥接（`openTool`、`saveSpace`），`tools.json` 结构与 2.3 完全一致，Android / Tauri 读到的数据没有变化。

### 验证

- Windows `build.ps1`：`dist\TinyShell.exe` 5,451,776 B（5.20 MB），FileVersion 2.4.0.0；`TinyShell-2.4.0.zip` 5,113,970 B。
- 隔离实例实测：切到列表视图后 14 张卡片单列排布、说明单行省略，重启后仍是列表；建空间「设计」并放入 1 张卡片，弹窗按钮显示「打开这一组」，点击后站点在新标签打开、最近使用 +1；空空间按钮为禁用态「这一组还没有卡片」。
- 截图：`docs/windows-2.4-list.png`、`docs/windows-2.4-space.png`。

### 已知边界

- 列表视图是纯 CSS 换布局，不提供列排序、列宽拖拽。
- 「打开这一组」一次最多 8 个，且不做打开间隔控制；网络差时同时加载多个站点仍会占内存。
- Tauri 端没有列表视图切换的独立实现，跟随同一份 home.html。

## [2.3.1] - 2026-12-10

空间补完：顺序可以拖出来，「未分组」可以收起来。

### 新增

- **空间排序**：侧栏空间项现在可拖动，拖到另一个空间上方即插到它前面，顺序写入 `tools.json` 的 `spaces` 数组，重启后保持；调用 `window.tiny.reorderSpaces([...])` 也能改。拖动时被拖项变半透明、目标项顶部出现强调色细线。
- **隐藏「未分组」**：外观面板新增「未分组入口 显示 / 隐藏」。收起后侧栏不再出现「未分组」，卡片仍可在「全部工具」里找到；如果当时正停在「未分组」，会自动切回全部工具。设置存在本机，不参与同步。

### 修复

- 外观面板「恢复默认」漏了「未读角标」和「未分组入口」两项，重置后分段控件没有任何选中项；现在会一起回到「开启 / 显示」。

### 验证

- Windows `build.ps1`：`dist\TinyShell.exe` 5,450,752 B（5.20 MB），页脚 `v2.3.1`；`TinyShell-2.3.1.zip` 5,112,799 B。
- 隔离实例实测：新建 A / B / C 三个空间后把 A 拖到 C 上，宿主顺序变 `B,C,A` 并落盘，重启后侧栏仍是 `B,C,A`；把卡片拖进 B 后计数 1、未分组回到 13；外观里把「未分组入口」切成隐藏，侧栏只剩三个空间，刷新与重启后仍是隐藏；把设置切回显示后「未分组」立即回来。
- 截图：`docs/windows-2.3-look.png`（外观面板新增「未分组入口」一行）、`docs/windows-2.3-spaces.png`（三个空间 + 拖动后的顺序）。

### 已知边界

- 拖动排序只认「插到目标项前面」，不支持拖到列表末尾的空隙（拖到最后一个空间上即排最后）。
- 隐藏「未分组」只影响侧栏入口，不会阻止把卡片移出空间。
- Tauri 端 `reorderSpaces` 仍是空实现，排序只在 Windows / WebView2 版本生效。

## [2.3.0] - 2026-12-10

空间分组：把「自由文本分组」换成可管理的空间，能新建、改名、换色、删除，空空间也留得住。

### 新增

- **空间清单**：`tools.json` 顶层新增 `spaces: [{ id, name, color }]`，数组顺序就是侧栏顺序；卡片仍用 `group` 存空间名，WebDAV 同步、Android、Tauri 旧客户端读到的数据完全不变。
- **侧栏空间区**：「空间」标题右侧 `+` 新建；每项带色点、卡片数与未读汇总；点一下只看这个空间，右键改名 / 换色 / 删除。
- **空空间**：空间里没有卡片也继续留在侧栏，显示 `0` 时只留名字，方便先建好空间再往里收卡片。
- **改名与删除**：改名会把这个空间下所有卡片的 `group` 一起改；删除只把卡片变成未分组，卡片本身不删，确认框里写明这一点。
- **三种挪卡方式**：把卡片拖到侧栏空间项（拖入时高亮）；右键卡片 →「移动到空间…」二级菜单（当前空间打钩，可现场「新建空间…」或「移出空间」）；编辑卡片时用「所属空间」下拉。
- **未分组**：只有存在未分组卡片时才出现，数量归零自动隐藏。
- **桥接 API**：`window.tiny.listSpaces()` / `saveSpace()` / `deleteSpace()` / `reorderSpaces()`，写操作只允许在首页发起。

### 兼容

- 旧库里只有卡片 `group`、没有 `spaces` 清单时，启动后按出现过的分组名自动补出空间并落盘；颜色缺省为空，侧栏用中性灰点。
- Android / Tauri 端读到的 `tools.json` 结构不变；`SaveTool` 只在调用方显式传 `space` 时才改归属，旧客户端编辑卡片不会误清空间。

### 修复

- 在线卡片右键菜单此前点了没反应：菜单里三处 `icon(...)` 被写成不存在的函数（正确名是 `svgIcon`），构建菜单时抛错导致整块菜单没插入页面。已改为 `svgIcon`，「手机打开链接」「离线副本」恢复可用。
- 右键菜单里这两项的位置原本被插到最前面，现在按「打开会话 → 手机扫码 → 手机打开链接 → 离线副本」的顺序排列。
- 顶部面包屑在筛选空间时被挤成两行，改为单行、超长省略。
- 区块标题的计数改为「当前筛选下可见的数量」，不再显示全库数量。

### 验证

- Windows `build.ps1`：`dist/TinyShell.exe` 5,450,240 B（5.20 MB），页脚 `v2.3.0`；`TinyShell-2.3.0.zip` 5,112,055 B。
- 隔离实例（`--no-single-instance`，CDP 9338）实测：旧 `group:"设计"` 自动升成空间；`saveSpace` 新建「写作」→ 侧栏出现且计数 0；`setToolGroup('notion','写作')` → 计数 1、未分组 9；改名「设计」→「设计稿」后 figma 的 `group` 同步；`deleteSpace('写作')` 后卡片回到未分组；弹窗表单提交后侧栏立即刷新并提示「已新建空间「写作」」；拖拽卡片到空间项提示「已放入空间「设计稿」」；右键「移动到空间…」二级菜单列出 `✓ 设计稿 / 写作 / 新建空间… / 移出空间` 并成功移动；空空间显示「这个空间还是空的」。
- 截图：`docs/windows-2.3-home.png`（侧栏空间 + 只看「设计稿」）、`docs/windows-2.3-space.png`（编辑空间弹窗）。

### 已知边界

- 空间顺序暂时按创建顺序，宿主已有 `reorderSpaces` 接口，前台还没做拖拽排序入口。
- 「未分组」不能手动隐藏，只在没有未分组卡片时自动消失。
- Tauri 端 `listSpaces` 仍返回空数组，空间只在 Windows / WebView2 版本生效；Android 读到空间名但不显示空间侧栏。

## [2.2.0] - 2026-12-10

未读角标：工具页标题里的数字变成卡片上的角标，打开卡片即清零。

### 新增

- **未读角标**：宿主监听每个在线工具页的标题变化，解析开头或结尾的 `(3)`、`[5]`、`(120)` 形式数字，首页卡片右侧显示同色圆角角标，超过 99 显示 `99+`。只认标题首尾括号，正文里的年份、版本号不会被误判。
- **点开清零**：切到该工具页或分屏选中时立即清零；关掉工具页角标自然消失。
- **外观开关**：外观面板新增「未读角标」开启 / 关闭，写入 `tinyshell.look` 的 `unread` 字段，关掉后不再请求宿主，也不显示角标。
- **桥接 API**：`window.tiny.getUnread()` 返回 `{ items: [{ id, count, profile }] }`，首页每 4 秒轮询一次，回到前台时补一次，写自定义面板也能用。

### 验证

- Windows `build.ps1`：`dist/TinyShell.exe` 5,440,512 B（5.19 MB），内置网页包 3779.7 KB，页脚 `v2.2.0`。
- 隔离实例 + 本地测试站（标题可改）实测：标题 `(9) 新消息` → 宿主返回 `{"count":9}`，卡片角标显示 `9`；`收件箱 [5]` → `5`；`(120)` → `120` 显示 `99+`；打开该工具页后 `getUnread` 返回空、角标隐藏；外观面板切「关闭」后角标立即消失且 `localStorage` 写入 `unread:"off"`。
- 截图：`docs/windows-2.2-unread.png`（卡片角标）、`docs/windows-2.2-look.png`（外观面板新增行）。

### 已知边界

- 只解析标题里的数字，站点若把未读数画在页面内而不写进标题（如部分自建站），角标不会出现。
- 独立窗口（`openDetached`）里的站点暂不写入角标；分屏两侧都算「已看」。
- 角标不参与 WebDAV 同步，也不写入 `tools.json`。
- 本机未开桌面通知，角标是唯一提醒方式，系统托盘仍不显示未读总数。

## [2.1.0] - 2026-12-10

定制与外观：每张卡片可单独缩放、注入 CSS / JS；新增外观面板与更大的商店目录。

### 新增

- **卡片级缩放**：工具编辑表单新增「页面缩放」（跟随全局 / 70%–200%），保存为 `tools.json` 的 `zoom`。打开卡片时 `WebView2.ZoomFactor` 按卡片值优先、全局值兜底（实测 125% 下页面 `devicePixelRatio` = 1.25）。
- **卡片级注入**：表单新增「高级定制：注入 CSS / JS」与注入时机（DOM 就绪后 / 文档创建时），保存为 `inject { css, js, runAt }`；沿用 1.x 就有的 `Injection.Build` 通道，单次上限 256 KB，超出时前端与宿主都会拦截。实测注入 `.ad-banner` 样式后页面出现 `style[data-tinyshell=inject]`，注入 JS 能改到 `document.documentElement.dataset.theme`。
- **定制角标**：首页卡片在名称后显示「定制」或缩放百分比，右键编辑即可回头改。
- **外观面板**：顶栏「外观」或命令面板「外观设置」打开。6 种强调色（青绿 / 湖蓝 / 雾紫 / 琥珀 / 珊瑚 / 青柠）、舒适 / 紧凑两种卡片密度、正常 / 减少两档动效；选择写入本机 `localStorage`，启动即恢复。
- **商店扩容**：`app/store.json` 从 12 条扩到 24 条，新增 Photopea、TinyPNG、Figma、Excalidraw、CodePen、StackBlitz、ChatGPT、Claude、DeepSeek、Notion、飞书、哔哩哔哩；分类增加 AI 与影音。

### 验证

- Windows `build.ps1`：`dist/TinyShell.exe` 5,438,976 B（5.19 MB），内置网页包 3778.9 KB，页脚 `v2.1.0`。
- 缩放与注入：隔离实例中新建卡片设 125% + CSS/JS，`tools.json` 写入 `zoom: 1.25` 与 `inject`；打开后日志出现 `inject ready: tool (css 40 字符, js 48 字符, ready)`，页面读到 `devicePixelRatio 1.25`、`dataset.theme = dark`、注入 style 节点存在。
- 外观：切到湖蓝后 `--accent` = `#4f9bff`，`body[data-density]` = `compact`、`body[data-motion]` = `off`；恢复默认后回到青绿 / 舒适 / 正常。
- 截图：`docs/windows-2.1-home.png`、`windows-2.1-appearance.png`、`windows-2.1-appearance-blue.png`、`windows-2.1-compact.png`、`windows-2.1-custom.png`。

### 已知边界

- 注入内容在打开卡片时统一执行，改完需要重新打开该卡片才会生效；保存时会提示。
- 外观设置存在本机 WebView 配置目录，不参与 WebDAV 同步，也不随工具包导出。
- Android 1.0.0 与 macOS / Linux 0.7.4 未同步这次的卡片定制与外观面板。
- 注入只做样式与脚本，不替代真正的广告拦截；复杂站点可能因 CSP 限制注入样式。

## [2.0.0] - 2026-12-08

工作台扩展：工具商店、场景、站点权限、同步历史、离线副本与手机互传。

### 新增

- **工具商店**：`app/store.json` 内置 12 个常用网页工具，分图像 / 开发 / 设计 / 效率四类；首页顶栏「商店」打开网格，可筛选、搜索并一键加入工作台。加入时查重，创建带「商店」角标的卡片并写回 `tools.json`。
- **场景**：`app/scenes.json` 提供「设计草图」「专注写作」「图片快修」「开发调试」四个场景，支持 `store:` 前缀引用商店条目；首页场景条一次打开整组工具，返回打开数量与缺失项。
- **按站点权限与审计**：`UiSettings.SitePermissions` 保存 host → 权限类型 → 策略；`OnPermissionRequested` 先匹配 `example.com` 或 `*.example.com` 站点规则，再回退全局策略。每次 allow / deny / ask 写入 `PermissionAudit`，保留最近 60 条并显示来源。
- **同步冲突与历史回滚**：`SyncService` 在非首次同步时比较本地与远端 `updatedAt`，两边都晚于上次同步且 hash 不同则计入冲突；每次同步保存合并后与同步前远端两份快照，索引 `sync-history.json`，最多 20 条，可在同步面板恢复。
- **扫码互传**：桌面新增 `shareQr(toolId)`，生成只含 `name/url` 的 `tinyshell.link` 二维码；Android 1.0 接受 `ACTION_SEND` 文本与 `tinyshell://link`，解析后提示「添加」或「打开」已有卡片；iOS 源码补 `CFBundleURLTypes` 与 `.onOpenURL`。
- **离线工作台**：在线工具页 `NavigationCompleted` 后自动抽取正文，写入 `offline/cache/<toolId>/index.html` 与 `meta.json`；`listOfflineCache` / `openOfflineCache` 支持查看与打开离线副本，不新增卡片。
- **Android 1.0.0**：版本号 1000 / 1.0.0，release APK 3,017,744 B；模拟器实测系统分享 `https://example.com/` 弹出「从手机分享添加」，`tinyshell://link?url=https://tinypng.com/` 识别为「已经在卡片里」并可打开。
- **iOS 1.0 源码**：`project.yml` 升到 1.0.0 / 1000，加入 `tinyshell` URL Scheme 与 `HomeView.handleOpenURL`；本机无 macOS / Xcode，未编译出包。

### 验证

- Windows `build.ps1`：`dist/TinyShell.exe` 5,433,344 B，SHA-256 `4aad8a8f45a9b7bcf814bca471f199a1f7a723e4d9a810ea916842739c0299e2`。
- 商店：12 张卡、5 个分类；安装第一项后工具数 14→15，按钮变「已在工作台」。
- 场景：`openScene('scene-focus')` 返回 `opened=2, missing=[]`。
- 站点权限：`example.com geolocation=deny` 保存后，页面 `navigator.geolocation` 返回 `denied:1`，审计来源 `site:example.com`。
- 同步历史：`listSyncHistory` 返回 1 条，`restoreSyncHistory('sh-test')` 恢复 1 张卡。
- 扫码互传：`shareQr('caoliao')` 返回 `tinyshell.link` payload 与 dataUri。
- 离线缓存：打开草料二维码后生成 9,771 B 快照，`openOfflineCache('caoliao')` 返回 `cache-caoliao`。
- 截图：`docs/windows-2.0-home.png`、`windows-2.0-store.png`、`windows-2.0-install.png`、`windows-2.0-permissions.png`、`windows-2.0-sync-history.png`、`docs/android-1.0-share.png`、`docs/android-1.0-link.png`。

### 已知边界

- macOS / Linux Tauri 壳仍停在 0.7.4，未补齐 2.0 的商店、站点权限与同步历史。
- iOS 1.0 只有源码与 URL Scheme 配置，没有 macOS / Xcode 环境，未生成 `.ipa`。
- 同步冲突检测已用本地快照验证，尚未用真实 WebDAV 双端并发写入制造冲突。
- 离线缓存只覆盖桌面在线页，复杂 Web 应用可能抽不到正文；Android / iOS 未实现离线快照。

## [1.9.0] - 2026-12-08

添加与权限：一键建卡自动识别、权限与隐私中心、手机扫码添加。

### 新增

- **一键建卡**：`ShellWindow.ProbeToolUrlAsync` 拉取网页并解析 `<title>`、`og:title`、`og:description`、`description`、`icon` / `apple-touch-icon` 与 `theme-color`，返回 `{ ok, url, host, name, title, description, icon, color, error }`；相对图标转绝对地址，`#RGB` / `#RRGGBB` / `rgb()` / `rgba()` 统一为 `#RRGGBB`。网络失败时保留域名与 `/favicon.ico` 回退。
- **自动识别入口**：添加工具弹窗在网页地址旁新增「自动识别」；从首页拖入网址生成的卡片打开后自动识别；识别结果只填充空字段，不覆盖已填写内容。`bridge.js` 新增 `probeUrl(url)`。
- **权限与隐私中心**：`UiSettings` 增加 `Permissions`，覆盖 `camera`、`microphone`、`clipboard`、`notifications`、`geolocation`、`sensors`、`other`，每项可选 `ask` / `allow` / `deny`。`ShellWindow` 订阅 `CoreWebView2.PermissionRequested`，按策略直接允许/拒绝；`ask` 时弹原生是/否框。
- **权限 API**：`getPermissions()` / `setPermissions(policy)`，首页「更多」命令面板新增「权限与隐私」，七行权限各有「询问 / 允许 / 拒绝」三档。
- **手机扫码**：桌面右键在线卡片新增「手机扫码添加」，宿主用 ZXing.Net 生成 360×360 PNG，二维码内容是 `tinyshell.tool` JSON（名称、说明、地址、颜色、图标），返回 `{ name, payload, dataUri }`；`bridge.js` 新增 `toolQr(id)`。
- **Android 扫码导入**：首页顶部新增「扫」，命令面板新增「扫码添加」；接入 `zxing-android-embedded`，扫描二维码后按地址查找已有卡片，存在则更新名称/说明/图标/颜色，不存在则新建；新增 `CAMERA` 权限与可选相机 feature。
- **iOS 扫码源码**：新增 `ToolScannerSheet`（VisionKit `DataScannerViewController`），首页工具栏新增扫码按钮；二维码内容复用同一套 `tinyshell.tool` JSON，按地址更新或新建。iOS 端未在本机出包。
- 版本号、首页页脚、Android 版本号、iOS 工程版本、UA、`latest.json`、`docs` 与下载资产更新为 Windows 1.9.0 / Android 0.9.0 / iOS 0.9.0。

### 验证

- `build.ps1`：发布 exe 5,405,696 B，SHA-256 `593fef494646991bdd25ddf059cf5ed9486b387d9cf95351b3c79518082145ce`。
- 自动识别：`https://example.com` 返回 `Example Domain` 与 `/favicon.ico`；`https://www.bilibili.com` 返回标题、说明与 512px 图标；`https://www.baidu.com` 标题为空时回退 `baidu.com`，不阻塞保存。
- 权限：默认七项均为 `ask`；`camera=allow`、`microphone=deny` 写入并回读一致；`notifications=allow` 后 Tinypng 页面 `Notification.requestPermission()` 返回 `granted`。
- 扫码：`toolQr('caoliao')` 生成 12,880 B PNG；用宿主 `labScan` 解码得到同一份 `tinyshell.tool` JSON；首页右键菜单出现「手机扫码添加」，点击后弹窗显示二维码、名称与地址。
- Android：`gradlew.bat assembleRelease` 构建通过，APK 3,015,528 B，SHA-256 `b61f5cdb4b411376c64c48505a4803b72e89ce4c846ee286c1916bb951429f3e`；模拟器安装后首页页脚 `v0.9.0`，顶部「扫」打开 `CaptureActivity` 并显示“对准电脑上的工具二维码”。
- 截图：`docs/windows-1.9.0.png`、`docs/windows-1.9-qr.png`、`docs/android-0.9.0-home.png`、`docs/android-0.9.0-reader.png`。

### 已知边界

- 权限策略是全局七项，未做「每个工具单独覆盖」。
- iOS 扫码源码未在 macOS / Xcode 中编译，也未出 `.ipa`；当前只确认源码结构与协议一致。
- Android 模拟器无可用相机画面，扫码页启动与提示已实测，实际二维码导入需在真机完成。

## [1.8.0] - 2026-12-08

工作台增强：分组、收藏与最近使用，双工具并排，独立窗口，统一下载中心与文件拖出。

### 新增

- **工具分组、收藏与最近使用**：`ToolDefinition` 增加 `Group`，`ToClientArray` 输出 `group`；首页左侧新增 `GROUPS` 动态导航和「收藏 / 最近使用」入口，右键菜单增加「设置分组…」，分组筛选使用 `group:名称`。
- **最近使用**：`UiSettings` 增加 `RecentToolIds`，每次打开工具写入并保存到 `ui.json`，保留最近 12 条；首页从 `getFeatureState().recent` 读取并过滤已删除的卡片。
- **双工具并排**：`ShellWindow` 增加 `_splitTab`、`ShowSplit` 与 `LayoutViewsCore`，两个 WebView2 在窗口内左右各半（中间 8px 缝隙），点击右侧标签会交换主次，关闭一侧恢复单页；右键「并排打开（右侧）」和 `openTool(id, profile, true)` 都可触发。
- **独立新窗口**：新增 `DetachedToolWindow`，用独立 `Form` + WebView2 打开单个工具，共用原工具 profile、桥接脚本与注入脚本；右键「在独立窗口打开」和 `openDetached(id)` 都可触发。
- **统一下载中心**：新增 `DownloadCenterForm` / `DownloadEntry`，订阅 `CoreWebView2.DownloadStarting`，所有下载改写到 `downloads` 目录（可由 `ui.json` 的 `downloadDir` 覆盖），重名自动追加 ` (2)`；列表显示文件、状态、进度、大小和来源，支持取消、清除已完成和打开目录。
- **文件拖出**：下载列表使用 `DataFormats.FileDrop` + `DoDragDrop`，条目可直接拖到资源管理器；状态变化与完成时托盘气泡提示。
- `bridge.js` 新增 `setToolGroup`、`openDetached`、`openDownloadCenter`，`openTool` 增加第三参数 `split`；`getFeatureState` 增加 `recent`、`downloads`、`downloadDir`。
- 首页页脚新增「下载」入口，命令面板新增下载中心动作；页脚在窄窗口下改为单行省略，避免按钮换行。
- 版本号、首页页脚、UA、`latest.json`、`docs` 与下载资产更新为 1.8.0。

### 验证

- `dotnet build src/TinyShell/TinyShell.csproj -c Release`：0 警告 0 错误。
- `build.ps1 -OutDir dist`：发布 exe 5,390,336 B，SHA-256 `f8ccfd397fab96c2a2648a9e080448dc511bc0fa0d638d1f68dabde1a55a27d4`。
- CDP 实测首页：14 张卡片、页脚 `v1.8.0`、`全部工具14 / 在线工具4 / 本地页面10 / 收藏0 / 最近使用0`；页脚无横向溢出。
- 分组：`setToolGroup('notes','效率')` 返回 14 个工具且 `notes.group=效率`，首页出现「效率2」；点击分组后只显示 1 张卡。
- 分屏：`openTool('notes')` 后 `openTool('timer', null, true)`，CDP 同时看到便签、番茄钟与首页三个页面；`docs/windows-1.8.0-split.png` 实拍左右各半。
- 独立窗口：`openDetached('notes')` 后窗口标题「便签 · 独立窗口」，独立页面加载成功；`docs/windows-1.8.0-detached.png`。
- 下载：首页触发 blob 下载后写入 `downloads\tiny-shell-download-test.txt`（21 B），下载中心显示「已完成」；`docs/windows-1.8.0-downloads.png`。
- 截图：`docs/windows-1.8.0-home.png`、`windows-1.8.0-split.png`、`windows-1.8.0-downloads.png`、`windows-1.8.0-detached.png`，均由 `PrintWindow(PW_RENDERFULLCONTENT)` 捕获。

### 已知边界

- 独立窗口未接 `DownloadStarting`，从独立窗口下载的文件不进入统一下载中心。
- 分屏固定左右两页，不支持上下分屏、三页或重启自动恢复。
- 文件从下载中心拖到资源管理器的真实鼠标操作未做桌面级录屏；`ItemDrag` 与 `FileDrop` 数据格式已实现。
- 下载中心的原生标题栏仍是系统样式，未做 DWM 深色标题栏。

## [1.7.0] - 2026-12-08

桌面九项增强：工具包、文件交接、工作区、便携模式、单页 EXE、离线收藏、多账号、备份迁移与剪贴板捕获。

### 新增

- **工具包 `.tinytools`**：新增 `ToolPackageService`，支持 zip（`package.json` + `icons/`）或 JSON 的导出、导入、URL 订阅与来源记录；导入图标改为相对路径 `toolpackages/<包>/icons/…`，随数据目录迁移仍可解析。
- **文件拖到卡片/工具**：`ShellWindow` 接收原生拖放；有活动工具时交给当前工具，否则按首页卡片命中或弹原生工具选择器；WebView2 `AllowExternalDrop=false`，避免子窗口吞掉文件。文件通过 `PendingFile` 在导航完成后用 CDP `DOM.setFileInputFiles` 填入上传框，同时广播 `tinyshell-file`。
- **工作区快照**：新增 `WorkspaceStore`，保存标签（工具 id、profile、URL、标题、激活序号）到 `workspaces.json`；首页与命令面板可保存、恢复、删除。
- **便携模式**：`ShellPaths.Portable` 检测 exe 旁 `portable.flag`，数据根改为 `exe\data`；页脚「更多」可一键创建。
- **单页 EXE 增强**：新增 `ExportOptionsForm` 导出选项面板；`SinglePagePayload` 支持 `Icon/Splash/TopMost/AutoStart/DownloadDir`；`pack` 增加 `--icon/--splash/--topmost/--autostart/--download-dir`。
- **离线收藏**：`saveOffline` 用 Readability 抽取正文，生成 `offline/<id>/index.html` 并新增本地卡片；`Ctrl+Shift+S` 可触发。
- **同站点多账号**：`openTool(id, profile)` 与 `newToolSession`，同一工具可开多个独立 WebView2 profile，标签标题追加「· 会话」。
- **一键备份/迁移**：新增 `BackupService`，zip 内 `manifest.json` + `data/`，默认跳过 `webview`，带登录态时跳过 Cache/Code Cache/GPUCache/ShaderCache/Service Worker/logs/Crashpad；恢复校验 appId。
- **剪贴板快速捕获**：新增 `UiSettingsStore`，后台 1.2 秒轮询文本剪贴板，识别 `http/https` 写 `ui.json` 并弹托盘气泡，点击可打开地址输入框。
- 新增 `OpenWithService`，只写 `HKCU\Software\Classes\TinyShell.<id>` 和 `.ext\OpenWithProgids`，命令 `exe --open <toolId> --open-file "%1"`，不抢默认打开方式。
- `bridge.js` 新增 `newToolSession/getFeatureState/setClipboardCapture/listWorkspaces/saveWorkspace/openWorkspace/deleteWorkspace/importToolPackage/importToolPackageUrl/exportToolPackage/listToolPackageSources/syncToolPackages/saveOffline/backupData/restoreBackup/enablePortable/registerOpenWith/pickFileForTool/prompt`；首页新增「更多」、工作区项与右键菜单。
- 版本号、首页页脚、UA、`latest.json`、`docs` 与下载资产更新为 1.7.0。

### 验证

- `dotnet build src/TinyShell/TinyShell.csproj -c Release`：0 警告 0 错误。
- `build.ps1 -OutDir dist`：发布 exe 5,370,880 B，SHA-256 `15ee36d1497d7ef0bcf3fee6154216522d898106586dd491c4d852ab61d41b72`。
- 便携模式：`tmp-final\portable.flag` 生效，日志 `embedded web root`、`tools loaded: 14 个`，数据写入 `tmp-final\data\apps\小壳`。
- 工作区：`api.saveWorkspace('测试工作区')` 返回 1 个标签，`openWorkspace` 恢复 1 个；`workspaces.json` 已写入。
- 文件交接：本地上传页 + `--open uploadtest --open-file sample.txt`，日志 `file handoff: tool-uploadtest … filled=True`。
- 工具包图标：导入带 `icons/test.png` 的 zip 后，工具 `icon` 为 `toolpackages/<包>/icons/test.png`，文件 7,573 B；卡片图标相对路径可被 `ResolveIconPath` 解析。
- 备份/恢复：`BackupService.Create` 生成 5 文件、2,569 B 的 zip，`Restore` 恢复 5 文件、0 skipped。
- 剪贴板：`Set-Clipboard` 写入测试 URL 后，`ui.json` 出现 `lastClipboardUrl`。
- 多账号：`api.openTool('notes','p-test')` 后日志 `profile ready: p-test`，与默认账号并存。
- 离线收藏：`api.saveOffline()` 返回 `title=Example Domain`、3,054 B、工具 15→16，生成本地 HTML。
- IPC/OpenWith：`--open notes --open-file sample.txt` 触发 `ipc open-file`；`registerOpenWith('notes','tinyshelltest')` 写入注册表命令。
- 单页 EXE：`pack https://example.com --icon … --splash … --topmost --download-dir …` 输出 6,426,794 B，启动标题「示例单页」、`topmost=True`。
- 最终首页截图 `docs/windows-1.7.0.png`：14 张卡、页脚 `v1.7.0`、`更多` 与新增入口。

### 已知边界

- 文件真实鼠标拖拽未做桌面级录制；IPC 文件交接与 CDP 填框已验证。`AllowExternalDrop=false` 是否在所有 WebView2 版本都把外部文件交给父窗体，仍需实机复核。
- 备份/恢复、工具包导出、`ExportOptionsForm` 的原生保存/打开对话框未逐项手点；服务层与 URL 导入已验证。
- 原生 `prompt` 窗口能弹出，但自动化键盘输入未稳定确认；单页启动图是独立 TopMost 窗体，PrintWindow 抓主窗只能得到黑底，未从整桌确认视觉。
- `RestoreNow` 只返回 `restart`，不会自动重启；含登录态的恢复需手动重启。
- `ToolPackageService.Import` 的 `copyIds` 参数仍未使用；`ReloadHomePage` 仍未调用。

## [1.6.0] - 2026-12-08 增补

开启动画设置、首页网址拖放与启动覆盖层稳定性修复。

### 新增

- **开启动画设置**：新增 `IntroStore`，配置写入 `%LOCALAPPDATA%\TinyShell\apps\小壳\intro.json`；支持「每次启动 / 每天一次 / 仅首次 / 关闭」四种模式，默认静音，记录上次播放日期与是否已播放。
- 首页页脚新增「启动动画」按钮与设置弹窗，可切换频率、默认静音、立即预览并保存；预览不消耗每天一次/仅首次次数。
- `intro.html` 通过 `#muted=1` / `#muted=0` 控制初始静音；`bridge.js` 新增 `getIntroSettings`、`saveIntroSettings`、`previewIntro`。
- **首页拖入网址**：拖动 `text/uri-list` 或 `text/plain` 的 `http/https` 链接到首页，松手后预填「添加工具」表单，名称取域名；文件/图片拖放仍提示拖到具体工具页。

### 修复

- 启动覆盖层从主窗体子控件改为独立无边框 `Form`，避免 WebView2 子窗口 z-order 抢位；修复点击「跳过」或动画结束后工作台白屏的问题。
- `IntroStore.Save` 对空模式参数回退到 `daily`，消除 nullable 编译警告。
- 复核并保留卡片右键菜单（置顶、编辑、快捷方式、导出 EXE、删除）与卡片拖拽排序，不重复实现。

### 验证

- `build.ps1 -OutDir dist` 构建通过，发布 exe 5,301,760 B。
- 最终版启动页完整播放 1080p 拔刀斩；点击「跳过」后工作台内容正常显示，无白屏。
- 设置弹窗可读取当前模式并显示「关闭 / 内置 1080p 启动片」；`previewIntro` 桥接已触发。
- 1080p 启动片 2,839,931 B，8.08 秒，1920×1080、24fps、H.264/AAC；4K 母版保留在 `assets/media/intro-4k-master.mp4`，不参与打包。

## [1.6.0] - 2026-12-07

Windows 工具实验室：8 个本机能力共用 `app/tools/lab/index.html` 与宿主 `LabService`，旧工具库首次启动自动补齐到 14 张卡。

### 新增

- **局域网快传**：`TcpListener` 自建带 8 位 token 的轻量 HTTP 页，支持根页文件列表、`GET /download` 下载和 `PUT /upload` 上传；端口 8765 被占用时自动换空闲端口。
- **语音转文字**：检测 `lab\whisper`、`lab`、`tools\whisper` 下的 `whisper-cli.exe` / `main.exe` 与 `ggml-*.bin`，调用 CLI 输出 txt；未安装时给中文安装提示。
- **硬件监控**：WMI 读 CPU 名称与占用、内存、显卡、开机时长，`DriveInfo` 枚举固定磁盘。
- **扫码识别**：`ZXing.Net 0.16.10` 解码 QR、Data Matrix、Code128/39、EAN/UPC；只支持选图片。
- **API 调试**：宿主 `HttpClient` 代理，绕过 CORS，返回状态码、耗时、响应头和 2 MB 截断响应体。
- **Syncthing**：检测常见安装路径，启动 `serve --gui-address=127.0.0.1:8384 --no-browser`，可停止并打开 Web UI。
- **朗读**：`System.Speech` SAPI，列声音、语速 -10..10、音量 0..100、停止。
- **本地 AI**：Ollama `/api/tags` 模型列表与 `/api/chat` 非流式对话；未安装时给安装入口。
- 新增 8 张 256×256 卡片图标；`ToolCatalog.AppendEmbeddedTools` 在升级时一次性补齐旧库，写完 `lab-tools-1.6` 标记后不再重复追加。
- 版本号、UA、首页页脚、官网与 `latest.json` 更新为 1.6.0。

### 验证

- `dotnet build src/TinyShell/TinyShell.csproj -c Release --no-restore`：0 警告 0 错误。
- 发布 exe 1,669,120 B，SHA-256 `0a9859ec1d16037e367665c4c8853f1ff52bc41ca017c4ff0454ed30af84882e`；zip 1,411,343 B，SHA-256 `dbfd3535366ba32f234a4a96690aeb5e64e17a0fbcb5a2e333e3c31a0068a2da`。
- 宿主冒烟：局域网 GET 根页 10,516 B、PUT 上传 `smoke.txt` 成功、GET 下载返回 `hello tinyshell`；停止后 `running=false`。
- 硬件：i5-14600KF、RTX 5060 Ti、内存 51%、开机约 5 小时、C/D 盘容量正常。
- 扫码：ZXing 生成指向 Pages 的 QR，再解码得到 `https://wj5666619.github.io/TinyShell/`，`format=QR_CODE`。
- 朗读：列出 Microsoft Huihui Desktop / Zira Desktop，`Speak` 返回 `speaking=true`，`StopSpeak` 返回 `false`。
- API 代理：`GET https://example.com/` 返回 200，响应体 577 B。
- Ollama 未启动时返回 `HttpRequestException`，页面显示安装入口，不崩溃。
- 首页截图 14 张卡（4 在线 / 10 本地），页脚 `v1.6.0`；朗读页、本地 AI 页截图正常。
- 旧 6 卡工具库启动后自动变为 14 张；备份在 `tools.json.bak-1.6`。

### 已知边界

- 8 项只在 Windows 宿主实现；Android / iOS / Tauri 没有 `lab*` 桥接。
- 局域网是 dufs / LocalSend 思路的自有实现，未做 LocalSend 协议互通。
- 扫码只支持图片，不支持摄像头实时扫描。
- Whisper / Syncthing / Ollama 不自动下载，需用户把程序或模型放到约定目录或自行安装。
- TTS 当前只走 SAPI，页面文案中的 Piper 尚未接入。
- 未做 Authenticode 签名，首次运行仍可能触发 SmartScreen。

## [1.5.1] - 2026-12-07

修复启动时 WebView2 数据目录被旧子进程占用，导致 `0x800700AA` 和空白窗口的问题。

### 修复

- `StartAsync` 创建 WebView2 环境时，遇到 `0x800700AA` 每 1.5 秒重试，最多 6 次。
- `EnsureCoreAsync` 创建 profile controller 时同样重试，最多 8 次；其他错误仍回退默认 profile。
- 自动更新助手等待旧进程退出后，再等 5 秒启动新版，给 WebView2 子进程留退出时间。
- 重试仍失败时的弹窗改为可操作提示：从托盘打开已有实例，或结束任务管理器里的 `TinyShell.exe` 再启动。
- 版本号、UA、首页页脚更新为 1.5.1。

### 验证

- 独占 `webview\EBWebView\lockfile` 模拟占用：前 3 次报 `0x800700AA`，释放后第 4 次自动成功，`profile ready: home`。
- 关闭窗口后 0.4 秒内立即重开，1.5.1 正常进入首页，无空白弹窗。
- 第二个实例仍只通知首个实例显示窗口并退出。
- exe 1,361,920 B，SHA-256 `a11f25b919d054ba4a948e406877a7a09eb38c04c2eeca71924b5e87c614bd56`。
- 记录见 `docs/windows-1.5.1-verification.md`，截图 `docs/windows-1.5.1.png`。

### 已知边界

- 未做 Authenticode 签名，首次运行仍可能触发 SmartScreen。
- 只在 WebView2 158 上回归，其他运行时版本未逐一测试。

## [0.8.1] - 2026-12-07

Android 对齐 Windows 1.5.0 的命令面板、阅读模式与在线工具状态点。

### 新增

- 首页「⌕」命令面板：4 个动作（添加工具、检查更新、配置同步、刷新工具状态）加全部工具卡片；输入实时过滤，点按执行。
- `ToolStatusChecker`：HEAD 优先，403/405/501 回退 GET，10 秒超时，4 线程并发；401/403 记 `auth`，2xx/3xx 记 `ok`，其余 `down`。
- 卡片右侧 8dp 状态点，灰/绿/黄/红四态；长按显示 HTTP 码与耗时；本地页面不显示。
- 工具页 `Aa` 阅读按钮：在线页注入 Mozilla Readability 与 `reader.js`，进入深色阅读视图；再次点按 `reload()` 恢复。
- 随 APK 打包 `assets/readability.js`、`assets/reader.js`、Apache-2.0 许可证与 NOTICE。

### 修复

- 命令面板第一版用 `selectableItemBackground` 作为动态行背景，`Context.getDrawable` 抛异常导致进程崩溃；改为透明行 + 深色 `GradientDrawable` 对话框背景。

### 验证

- APK 2,787,760 B，SHA-256 `6fb96ccde8b49ec993c7a7484a7aaa21a86b8545842722751fde2d908f5b289a`，`versionCode=801`、`versionName=0.8.1`。
- 首页 4 个在线工具状态点全绿；命令面板搜索 `tiny` 只剩 TinyPNG；TinyPNG 页 `Aa` 进入阅读视图，再点恢复上传界面。
- 记录见 `docs/android-0.8.1-verification.md`。

### 已知边界

- 只在 API 35 模拟器验证，未上实体手机；状态点提示与阅读模式未做断网/403 真机回归。
- 命令面板只有点按入口，没有 Android 快捷键。

## [1.5.0] - 2026-12-07

Windows 工作台加入命令面板、阅读模式和在线工具状态点。

### 新增

- `Ctrl+K` 命令面板：列出添加工具、检查更新、配置同步、刷新工具状态 4 个动作和全部工具卡片；支持实时搜索、上下键选择、Enter 执行；在工具页按 `Ctrl+K` 会先回首页再打开面板。
- 在线工具状态点：首页启动后检查一次，之后每 5 分钟复检；原生端用 `HttpClient` 发 HEAD，遇 403/405/501 回退 GET，10 秒超时，并发上限 4；401/403 记为 `auth`（黄），2xx/3xx 记为 `ok`（绿），其余 `down`（红）；提示框显示 HTTP 码与耗时。
- 阅读模式：在线工具页按 `Ctrl+Alt+R`，用 Mozilla Readability（Apache-2.0）提取正文并替换为深色阅读视图；再按一次 `location.reload()` 恢复网页。本地页面不支持。
- 首页快捷键提示补充命令面板、阅读模式、桌面快捷方式入口。

### 修复

- 阅读模式最初绑定 `Ctrl+Shift+R`，被 WebView2 浏览器加速键“硬刷新”拦截；改为 `Ctrl+Alt+R` 后实测可用。
- 更新包补入 `Readability.LICENSE.txt`（Apache-2.0 全文）与 `Readability.NOTICE.txt`。

### 验证

- 单文件 exe 1,359,360 B，SHA-256 `8475a8fa7213a420e6e63c155b62bfc2a6853ea8c845e7a1bcbc9a4a75d438e3`。
- 首页状态点正常显示；刷新状态后 4 个在线工具全部变绿；命令面板在首页和工具页都能打开，搜索 `tiny` 只剩 TinyPNG，Enter 可打开；TinyPNG 页 `Ctrl+Alt+R` 成功进入阅读视图，再按一次恢复原网页。
- 命令面板从工具页回到首页的路径已实测；本地页面仍不显示状态点。

### 已知边界

- 阅读模式只有快捷键入口，没有工具栏按钮或右键菜单。
- Android 0.8.1 已补齐命令面板、状态点和阅读模式；Tauri 0.7.4 已完成源码对齐，但安装包未构建。
- 本版未做 Authenticode 签名，首次运行仍可能触发 SmartScreen。

## [0.7.4] - 2026-12-07

Tauri 桌面壳对齐 Windows 1.5.0 的命令面板、阅读模式与在线工具状态点。

### 新增

- `checkTools`：读取工具库在线 URL，HEAD 优先，403/405/501 回退 GET，10 秒超时，返回状态、HTTP 码、耗时与错误。
- `toggleReader`：外网工具页注入 Readability，进入深色阅读视图；再次切换调用 `webview.reload()` 恢复原网页。
- `commandPalette`：工具页触发后显示主窗口并打开命令面板。
- 工具窗口注入 `Ctrl+Alt+R` 与 `Ctrl+K` 键盘处理。
- `app/bridge-tauri.js` 增加三个桥接 API，新增 `desktop/src-tauri/src/reader.js`。

### 修复

- 工具窗口 `tiny_call` 被 ACL 拦截：新增 `permissions/tiny-call.toml`，并按 `main` 与 `tool-*` 拆成两份 capability。外网工具窗口只拿到 `allow-tiny-call`，不再获得 `core:default`。
- 退出阅读模式由页面 `location.reload()` 改为 Rust 侧 `webview.reload()`，避免外网页面不执行重载。

### 验证

- `cargo test` 13 项通过；`cargo build --release` 通过。
- 4 个在线工具状态点为绿色，HTTP 200；主窗口命令面板 10 项。
- TinyPNG 页 `Ctrl+Alt+R` 可进入和退出阅读模式，`Ctrl+K` 可回到主窗口打开命令面板。
- 外网工具页调用 `saveTool` 被拒绝。
- Release exe 15,234,048 B，SHA-256 `06fd1aceeda8107e3570dac8df1edff9a916959b809a6b9e98622abe853c6e9b`。
- 记录见 `docs/tauri-0.7.4-verification.md`，截图见 `docs/tauri-0.7.4.png` 与 `docs/tauri-0.7.4-palette.png`。

### 已知边界

- 0.7.4 安装包尚未构建和上传，官网桌面下载仍指向 0.7.2。
- 键盘验证使用合成事件，未做物理按键测试；macOS / Linux 未在真机验证。

## [0.7.3] - 2026-12-07

macOS / Linux 桌面壳补齐单实例、托盘、全局热键、退出恢复和桌面快捷方式。

### 新增

- `main.rs` 引入 `tauri-plugin-single-instance` 与 `tauri-plugin-global-shortcut`，第二次启动只把已有工作台唤到前面，并支持 `--open-tool <id>` 复用首实例。
- `open-windows.json` 记录已打开的工具窗口；正常启动时自动重开，`--no-restore` 可跳过，窗口销毁时同步删除记录。
- 托盘菜单「显示工作台 / 退出小壳」，左键托盘图标显示主窗口；`Ctrl+Shift+Alt+T` 全局热键显示工作台。
- `createShortcut` 支持 macOS 桌面 `.command` 与 Linux `~/Desktop/小壳 - 名称.desktop`，内部带 `--open-tool id`；Windows 仍走原生版 `.lnk`。

### 验证

- `cargo check`、`cargo build --release` 通过，Windows release exe 13,422,080 B。
- Windows 连续启动两次只保留一个 `tinyshell-desktop` 进程；第二实例带 `--open-tool caoliao` 打开草料窗口。
- 强制结束后重启，`open-windows.json` 恢复草料窗口；托盘与热键已注册，但热键前台切换未能用截图确认。
- macOS / Linux 分支只编译通过，未在对应真机运行；0.7.3 安装包尚未发布。

### 发布工程

- 新增 `scripts/sign-windows.ps1`：`signtool` 签名后做 `verify` 与 `Get-AuthenticodeSignature` 检查；没有证书时以退出码 2 跳过，不生成假签名。
- `release.yml` 增加可选 Authenticode 步骤，读取 `WINDOWS_CERT_PFX_BASE64` / `WINDOWS_CERT_PASSWORD`，在生成清单和 SHA-256 之前签名。
- 新增 `.github/workflows/ios-release.yml`：macOS 15 上导入证书与描述文件、`xcodebuild archive`、导出 `.ipa`，可选 `altool` 上传 TestFlight。
- 证书与 Secrets 清单见 `docs/signing.md`；当前仓库仍没有 Windows 代码签名证书和 Apple Developer 材料，所以 1.4.8 exe 与 iOS 模拟器包保持未签名状态。

## [0.7.0] - 2026-12-07

Android 从一次一个工具页升级为最多 3 个工具标签，每个标签独立进程与 WebView 数据目录。

### 新增

- 新增 `:tool0` / `:tool1` / `:tool2` 三个进程槽，`ToolActivity1`、`ToolActivity2` 复用同一套 WebView 逻辑。
- `TabStore` 用 `open-tabs.json` 保存已打开标签，跨进程文件锁与临时文件原子替换；强停重启后恢复。
- 首页与工具页都加横向标签栏：点标签切槽、`×` 关闭；满 3 个时按 `lastActive` 淘汰最久未用的工具并 Toast 提示。
- 返回首页不再 `killProcess`，标签和 Cookie 仓保留；重新打开同一工具直接聚焦。

### 验证

- Release APK 2,739,292 B，versionCode 700 / versionName 0.7.0，SHA-256 `11db4b48012169321cae017a7803682dd928d12a069433ced504fbaa7daae1f5`。
- Android 15 / API 35 模拟器依次打开草料、TinyPNG、Excalidraw，出现 3 个标签；点标签切回草料成功。
- 第 4 个 Photopea 淘汰草料，`:tool0` PID 变化；强停重启后 3 个标签恢复，点标签重新拉起进程。
- Debug 包 `run-as` 确认多个独立 `app_webview_ts_*` 数据目录，`open-tabs.json` 只保留 3 条。

## [1.4.8] - 2026-12-07

更新检查忽略低于当前版本的过期清单，防止 CDN 分支缓存把旧版本当成最新。

### 修复

- `UpdateChecker.CheckAsync` 新增本地版本参数；清单版本低于当前版本时记录「stale」并继续检查其它源，不再由过期清单提前结束。
- `ShellWindow` 手动与自动检查都传入 `Program.VersionText()`，1.4.8 起遇到 jsDelivr 仍返回 1.4.5/1.4.7 的旧缓存时，会等 Pages / raw 的正常清单。
- 默认 `app.json` 仍保留 jsDelivr 作为快速源；过滤器保证它只能在版本不落后时使用。

### 验证

- 本地同时放 stale 1.4.7 与 good 1.4.8 两份清单，并让 stale 先返回；日志显示 `source stale: 1.4.7 < 1.4.8`，随后采用 good 源，界面显示「当前已是最新版本 v1.4.8」。
- 线上 jsDelivr `@main/latest.json` 仍返回 1.4.5，Pages 与 raw 为 1.4.8；1.4.8 客户端两次检查都记录 `stale: 1.4.5 < 1.4.8` 并采用 1.4.8。
- 1.4.7 客户端在测试目录检查到 1.4.8，下载 1,302,016 B 并通过 SHA-256，重启后页脚 `v1.4.8`，原 exe 保留为 `.bak`。
- 线上 `latest.json` 的下载顺序改为 Pages → jsDelivr → GitHub Release；Pages 实测 2 秒下完 1,302,016 B，SHA-256 正确。
- 构建产物 1,302,016 B，SHA-256 `cd91f4d588713e429d7219e351fe14d7871eea2e277612927b12b69843ef6fe2`，FileVersion `1.4.8.0`。

## [1.4.7] - 2026-12-07

Windows 更新检查改为多源并行竞速，手动检查更新时能看到真实下载进度。

### 新增

- `UpdateChecker.CheckAsync` 同时请求 `updateUrls` 里的所有清单地址，第一个返回合法清单的源直接采用，不再等待第一个源 12 秒超时后才换下一个。
- 全部源失败时仍抛出 `UpdateCheckException`，逐项列出主机/路径与失败原因；成功返回后，其它未完成请求的异常会被观察，避免未处理任务。
- 手动检查更新新增原生下载进度窗：显示来源 `n/m`、百分比、已下载/总大小；进入 SHA-256 校验时显示「校验中」。
- 下载仍按 `downloadUrls` 逐源回退，每个源单独写 `.part`，失败删除后换下一个；全部失败时逐项报错。
- 下载进度窗使用 Windows 10/11 深色标题栏，与应用深色界面保持一致。
- `app.json.example` 默认把 jsDelivr 放到清单列表首位；并行检查下顺序只影响极端同时返回时的取舍。

### 修复

- 修掉 1.4.6 在 Pages / jsDelivr 快慢不固定时的固定等待：以前第一源超时要白等 12 秒，现在所有源同时请求。
- 手动更新下载期间不再只有页脚「下载中...」，能看到下载百分比和字节数。
- `.github/workflows/release.yml` 改为手动 `workflow_dispatch` 并输入 tag，不再在 `v*` tag push 时自动重编 exe；避免 CI 用另一套 SDK 覆盖已实测的 Release 资产。

### 验证

- 本地清单放两个检查源：`127.0.0.1:9` 不可达、`127.0.0.1:8765` 正常；检查立即采用正常源，不再串行等待。
- 下载清单第一源 `127.0.0.1:9` 失败后回退到本地 HTTP 服务；进度窗实测显示 25% / 320 KB、40% / 512 KB 和来源 2/2；限速下载 1,301,504 B 后 SHA-256 通过。
- 线上 Pages / jsDelivr / raw 三源并行检查在数秒内返回合法清单，未出现 12 秒固定等待。
- 构建产物 `TinyShell.exe` 1,301,504 B，SHA-256 `eae1a9e0d1ec4329a775e3c65c7b14bbe64e9f32dbd1707377d049b7433b70a4`。

### 已知限制

- 进度窗只在手动检查更新时显示；启动后的后台自动检查仍静默下载，避免打断用户。
- 服务器不返回 Content-Length 时，进度窗只显示已下载字节数，百分比显示为「连接中」或「校验中」。

## [1.4.6] - 2026-12-07

Windows 更新包下载改为多源回退，单个镜像超时或断开后不再直接停在「检查更新失败」。

### 新增

- `UpdateChecker.UpdateInfo` 增加 `IReadOnlyList<string> DownloadUrls`，优先读平台条目的 `downloadUrls`，缺省回落到主 `url`。
- `UpdateService.DownloadAsync` 按顺序尝试每个下载地址，每个地址单独写 `.part`；失败后删除半成品再换下一个。
- 新增 `UpdateDownloadException`，全部失败时逐项显示「host:port/path：原因」，自动更新失败与检查失败分开提示。
- 下载完成仍强制校验文件大小与 SHA-256，校验不通过不会覆盖旧 exe。

### 修复

- Windows 1.4.5 虽然清单支持多源，但下载阶段仍只读单个 `url`，主地址不可用时无法回退。
- 自动更新失败不再笼统显示「更新检查失败」，托盘气泡改为「更新失败」。

### 验证

- 本地清单把第一源指向 `127.0.0.1:9`、第二源指向本地 HTTP 服务；日志记录第一源失败后，第二源下载 1,292,800 B 并通过 SHA-256，弹出安装确认。
- 从 1.4.5 实测在线升级：Pages 清单超时后 jsDelivr 返回 1.4.6，下载完成并校验，确认重启后隐藏助手把 exe 替换为 1.4.6，重新启动页脚显示 `v1.4.6`。
- 升级后文件 1,292,800 B，SHA-256 `a538274c98611639d3ad6c4733476ce06b3fbf3e45c6b5020970b80e4e5a1793`，与 Release 资产一致。

## [0.6.6] - 2026-12-06

Android 更新包下载改为多源回退，解决 GitHub Release 直链被重置后只能停在 `Connection reset` 的问题。

### 新增

- 清单 `platforms.android-arm64.downloadUrls` 支持按顺序列出多个 APK 地址；缺省时仍只用 `url`。
- 下载依次尝试 jsDelivr、GitHub Pages、ghfast、GitHub 直链；单个地址失败后删除半成品并继续。
- 每个下载源都校验文件大小与 SHA-256；全部失败时弹窗逐项列出地址和原因。
- APK 同时托管在 `docs/downloads/`，jsDelivr 与 Pages 可直接作为官方下载源。

### 验证

- 仪器测试先访问不可达的 `127.0.0.1:9`，再回退到 jsDelivr，25.8 秒完成 2,724,716 B 下载并校验通过，输出 `OK (1 test)`。
- 清单主地址切到 jsDelivr 后，从 0.6.5 实测完整升级：发现 0.6.6 → 下载校验 → 允许安装未知应用 → 系统安装器确认更新 → 启动为 0.6.6。
- Android 15 模拟器安装 0.6.6，页脚显示 `v0.6.6`，检查更新提示「已是最新版本 v0.6.6」。

## [0.6.5] - 2026-12-06

Android 检查更新与 Windows 1.4.5 对齐，顺带修复浅色系统下的深色弹窗可读性。

### 新增

- `BuildConfig.UPDATE_URLS` 按 Pages、jsDelivr、raw 三个地址顺序尝试。
- 单个源失败只记录原因并继续；全部源都失败才弹出失败框，逐项列出「host:port/path：原因」。
- 所有源都能读但都不比当前版本新时，返回「已是最新版本」，不再误报失败。

### 修复

- `Theme.TinyShell` 父主题改为 `Theme.Material3.Dark.NoActionBar`，避免系统浅色模式下弹窗白底白字。

### 验证

- Android 15 模拟器安装 0.6.5，6 张卡片图标正常，页脚显示 `v0.6.5`。
- 正常检查：Pages 与 jsDelivr 均返回 0.6.4，raw 连接失败，最终提示「已是最新版本 v0.6.5」。
- 主源失败：第一源 `127.0.0.1:9` 连接失败后，Pages 继续完成检查。
- 全部失败：`127.0.0.1:9` 与 `127.0.0.1:8` 的原因逐项显示在弹窗中。

## [1.4.5] - 2026-12-06

更新检查改为多源回退，单点 DNS 或网络故障不再直接报「检查更新失败」。

### 新增

- `app.json` 新增 `updateUrls` 数组，按顺序尝试；`updateUrl` 仍作为主地址，旧配置不需要迁移。
- 未填写 `updateUrls` 时，GitHub Pages 地址会自动补两个镜像：`cdn.jsdelivr.net/gh/<owner>/<repo>@main/...` 与 `raw.githubusercontent.com/<owner>/<repo>/main/...`。
- 检查失败时会列出每个地址的失败原因，例如域名、端口、网络错误或超时；自动检查只在托盘提示「所有 N 个更新源均不可用」，避免气泡过长。
- 成功时日志记录实际使用的源，便于区分 Pages、jsDelivr 和 raw。

### 验证

- 本机 `127.0.0.1:9` 作为必失败主源、`127.0.0.1:8765` 作为清单服务时，返回 `OK version=1.4.4 source=http://127.0.0.1:8765/latest.json`。
- 两个地址都失败时返回 `UpdateCheckException`，逐项列出 `127.0.0.1:9/latest.json：网络错误：无法连接到远程服务器`。
- GitHub Pages 地址可自动解析出 jsDelivr 与 raw 两个镜像；三地实测均返回 200。
- 更新下载仍只使用清单里的单个 `url`，SHA-256 和大小校验逻辑未变。

## [1.4.4] - 2026-12-06

修复 Windows 更新检查仍未建立 TLS 通道的问题。

### 修复

- 程序启动时显式启用 TLS 1.2，覆盖更新清单请求和更新 exe 下载；不再依赖系统默认协议。
- 1.4.3 已把清单地址切到 GitHub Pages，但 .NET Framework 在部分 Windows 上默认仍走 TLS 1.0，实测报「未能创建 SSL/TLS 安全通道」；1.4.4 补上 `ServicePointManager.SecurityProtocol`。

### 验证

- 同一组清单请求代码在启用 TLS 1.2 后返回 `version=1.4.3`、Windows `1.4.3`、Android `0.6.4`；未启用时复现 TLS 失败。

## [1.4.3] - 2026-12-06

修复中国大陆网络下「检查更新」请求失败。

### 修复

- Windows、Android 与 Tauri 桌面端的默认更新清单从 `raw.githubusercontent.com` 切到 GitHub Pages：`https://wj5666619.github.io/TinyShell/latest.json`。
- `docs/` 同步发布一份 `latest.json`，让官网和客户端读取同一份清单。
- Android 0.6.4 与 Windows 1.4.3 仅包含该修复，不改动工具库和界面。

### 验证

- APK 资源级校验、签名、zipalign、图标映射和 6 张卡片图标哈希均通过；遮罩裁切用 108dp/72dp 规范合成预览，仍未做真机桌面截图。

## [1.4.2] - 2026-12-06

补齐工具卡片图标和 Android 启动图标。

### 新增

- 草料二维码、TinyPNG、Excalidraw、Photopea、便签、番茄钟 6 张内置卡片启用统一视觉的彩色图标，不再显示首字母占位。
- 图标为 256×256 透明圆角 PNG，随内置网页包分发；编辑器里仍可填写自定义 `icon`。
- 旧版本留下的本机 `tools.json` 缺少 `icon` 字段时，按工具 `id` 自动补上内置图标，不覆盖用户自己填写的图标，也不改动排序与自定义卡片。
- Android 0.6.3 使用同一份 `tools.json` 图标资源；启动图标改为 `@mipmap/ic_launcher` 自适应图标，深色底 + 小壳 logo，新增 5 个密度 legacy PNG 与 `ic_launcher_round`。

### 验证

- Windows 1.4.2 首页 6 张卡片均显示图标，页脚版本为 v1.4.2。
- Android 0.6.3 release APK 内打包了 6 个 `assets/webapp/assets/tool-icons/*.png`，`aapt dump badging` 识别到 `mipmap/ic_launcher`。

## [1.4.1] - 2026-12-06

修复本地页面导出入口。

### 修复

- 本地页面卡片右键菜单没有「导出为单页 EXE」；1.4.0 的导出逻辑已接入，但界面只对在线卡片显示按钮。
- 现在在线和本地卡片都显示导出入口，本地页面按所在目录整包导出。

### 验证

- 1.4.1 工作台右键「便签」卡片可见导出菜单，导出后生成的 exe 可离线打开。

## [1.4.0] - 2026-12-06

离线网页整包。

### 新增

- `TinyShell.exe pack --dir <目录> --out <文件.exe>`：把本地 HTML 目录压成 zip 内嵌进 exe，断网也能打开。
- 自动识别 `index.html` / `index.htm` / 唯一根目录 html；也可以用 `--entry` 指定入口。
- 本地页面导出逻辑接入 ShellWindow；1.4.1 修复右键菜单入口未显示。
- 离线包按内容哈希解压到独立缓存目录，用 WebView2 虚拟主机加载；同目录 CSS、JS、图片都能正常引用。
- 在线包格式不变，旧的单页 exe 继续可用。

### 验证

- 用 3 个文件的测试站点打包出 1,228,773 B 的 `OfflineSite.exe`，启动标题为「离线站点」。
- 页面通过 `https://tinyshell.local/index.html` 加载，UIA 读到「离线页面已加载」；点击计数按钮从 0 变 1。
- 解压目录落在 `%LOCALAPPDATA%\TinyShell\single\<key>\web`，日志记录 `single page bundle ready`。
- 普通工作台启动正常，首页仍显示 v1.4.0 与 6 张卡片。

## [1.3.0] - 2026-12-06

命令行打包。

### 新增

- `TinyShell.exe pack <网址> --out <文件.exe>`：不开界面，直接把在线网页打成单页 exe。
- 支持 `--title`、`--width`、`--height`、`--force`；不填输出路径时用网址主机名放在当前目录。
- 输出旁边写 `.sha256`；默认拒绝覆盖已有文件。
- `pack --help` 输出完整参数说明，Windows 控制台按 UTF-8 输出。
- 打包产物与界面导出的单页 exe 使用同一套尾部格式，旧导出文件不受影响。

### 验证

- 用 `https://example.com` 打包出 1,222,291 B 的 `Example.exe`，标题 `示例站点`，窗口 960×680。
- 启动生成物进入单页模式，日志记录 `single page mode: 示例站点 -> https://example.com`。
- `ftp://` 地址返回退出码 1 和「只支持 http/https」；目标已存在且没有 `--force` 时拒绝覆盖。

## [1.2.0] - 2026-12-06

Windows 卡片工作流。

### 新增

- 卡片支持拖动排序，顺序写回 `tools.json`，刷新后保留。
- 卡片支持置顶；置顶项排在在线 / 本地分组前面，右键菜单与卡片图钉按钮都能切换。
- `Ctrl+1`…`Ctrl+9` 按首页实际顺序取前 9 张卡片：在线组在前、本地组在后，各组置顶优先。
- `tools.json` 新增可选 `pinned` 字段，旧文件不受影响。

### 验证

- 1.2.0 上点击便签图钉，`tools.json` 写入 `"pinned": true`，首页本地组顺序变为便签、番茄钟。
- 重启后置顶状态保留；`setPinned` 与 `reorderTools` 均通过 JS 桥写入并返回新列表。

## [1.1.0] - 2026-12-06

Windows 工作流增强。

### 新增

- `Ctrl+1`…`Ctrl+9` 直达工具列表前 9 张卡片，`Ctrl+0` 回首页；快捷键由注入脚本捕获，不依赖 WebView2 的浏览器快捷键。
- 退出时保存打开的标签到 `tabs.json`，下次启动自动恢复；`rememberTabs` 默认开启，命令行 `--open` 时不恢复，避免快捷方式一次弹出多个页面。
- 首页侧栏增加「直达工具 Ctrl 1–9」提示。

### 验证

- `Ctrl+1` 在首页成功打开第 1 张卡片，日志记录 `bridge[home]: toolShortcut`。
- 关闭窗口后 `tabs.json` 写入 `caoliao` 标签与 `activeIndex`；重启后日志记录 `tab open: caoliao` 和 `tabs restored: 1`。
- 1.1.0 单文件 1,212,416 B，FileVersion 1.1.0.0。

## [1.0.1] - 2026-12-06

Windows 更新助手修复。

### 修复

- 修复无启动参数时的自动替换失败：旧版生成的 PowerShell 助手把空的 `$argLine` 传给 `Start-Process -ArgumentList`，导致 `null/空` 参数异常，更新已下载但没有完成替换。
- 现在助手只在有重启参数时才追加 `-ArgumentList`，回滚分支同样保留参数。
- 1.0.0 的自动更新路径不受影响；1.0.1 起后续升级可正常替换并重启。
- 0.5.0 用户仍可能遇到旧助手失败；请手动下载 1.0.1 覆盖，不要依赖 0.5.0 的自动替换。

### 验证

- 1.0.1 → 本地 1.0.2 测试：下载、SHA-256 校验、退出、助手替换、重启全部成功，helper 日志写入 `updated`。
- 文件版本 1.0.1，单文件 1,203,712 B。

## [1.0.0] - 2026-12-06

Windows 稳定版 1.0，接入跨平台统一更新清单。

### 新增

- Windows 版本升到 `1.0.0`，保留单文件、多标签、托盘、单实例、每工具独立 WebView2 profile、桌面快捷方式、单页 EXE 导出和 WebDAV 同步。
- 更新检查优先读 `latest.json` 的 `platforms.windows-x64`，同时兼容旧的顶层 `version` / `url` 清单。
- 自动更新下载后校验大小和 SHA-256；退出后由 PowerShell 助手替换 exe、重启，失败时回滚 `.bak`。
- 默认 `app.json` 的更新地址改为公开仓库的 `latest.json`，不再依赖 `releases/latest` 下的固定资产。
- 官网、README、路线图与清单示例切到 Windows 1.0；Android 0.6.2、桌面 0.7.2、iOS 0.8 继续按平台独立更新。

### 验证

- `build.ps1` Release 构建通过，产物 `TinyShell-1.0.0.exe` 1,203,712 B，FileVersion 1.0.0。
- 启动实测窗口标题为「小壳工作台」，进程稳定运行。
- `latest.json` 通过 `manifest.schema.json` 校验。
- 未做 Windows 0.5.0 → 1.0.0 的图形界面端到端点击升级；自动替换代码与 0.7.2 桌面版共用同一套下载校验思路。
- 未做 Authenticode 代码签名。

## [0.8.0] - 未发布

iOS 源码与模拟器构建。

### 新增

- 新增 `ios/` SwiftUI + WKWebView 客户端：卡片工作台、搜索、添加/编辑/删除、在线与本地页面。
- `Tool` / `JSONValue` 保留未知字段，iOS 编辑后不丢 `partition`、`locations` 等桌面字段。
- WebDAV：`schema: 2`、按 id + `updatedAt` 合并、30 天墓碑、`If-Match`、412 重试；密码只写 iOS Keychain。
- 卡片图标：`icon` 优先，自动尝试 apple-touch-icon、favicon、Google favicon，失败回退首字母。
- XcodeGen 工程描述、AppIcon、隐私清单和 `docs/ios-review.md`。
- GitHub Actions iOS 工作流：构建未签名模拟器 App，安装到 iPhone 模拟器启动并截图。

### 验证

- `xcodebuild` 模拟器 Release 构建通过。
- 模拟器安装、启动成功，截图见 `docs/ios-0.8.png`。
- 没有 Apple Developer 签名，未生成 `.ipa`，未做真机 / TestFlight 验证。

## [0.6.2] - 2026-12-06

Android 应用内更新，消费 1.0 统一清单。

### 新增

- `MainActivity` 底部「检查更新」入口，启动时静默检查一次；发现新版本显示版本号、说明、安装包大小。
- `UpdateManager`：优先读 `platforms.android-arm64`，旧清单回退顶层字段；校验 HTTPS、版本号、SHA-256 和文件大小。
- APK 下载到 `cacheDir/updates`，大小与 SHA-256 一致才允许安装；失败文件立即删除。
- `FileProvider` + `REQUEST_INSTALL_PACKAGES`，下载完成后交给系统安装器；Android 8+ 引导到「安装未知应用」设置。

### 验证

- `assembleRelease` 通过；`aapt` 读到 `versionCode=602`、`versionName=0.6.2`，权限和 FileProvider 已合并。
- `apksigner` 证书 SHA-256 与 0.6.0/0.6.1 一致（`75d022a…`），可覆盖升级。
- 本机没有可用 Android 真机/模拟器，未做点击下载与安装的真机实测。

## [1.0.0-preview] - 清单预览

跨平台统一更新清单的早期预览；Windows 1.0 已在 2026-12-06 发布，见上方 1.0.0 / 1.0.1。

### 新增

- `manifest.schema.json`：`schema: 3`，`platforms.<平台>` 各自带 `version` / `url` / `sha256` / `size`。
- `scripts/generate-latest.ps1`：从 GitHub Release 资产按平台生成清单，优先使用资产摘要，缺失时下载计算 SHA-256。
- Windows `UpdateChecker` 优先读 `platforms.windows-x64`，旧清单继续回退顶层字段。
- `docs/update-manifest.md` 写明平台标识、兼容规则和各端接入顺序。
- 根 `latest.json` 更新为混合版本预览：Windows 0.5、Android 0.6.2、macOS/Linux 0.7。

### 未完成

- Android / macOS / Linux 还没有消费统一清单；iOS 交给 App Store，不做自更新。
- 1.0 的 Windows 构建、跨平台 Release 流水线和端到端升级测试尚未开始。

### 验证

- Windows 客户端 `build.ps1` 通过；用本地 HTTP 清单验证 `platforms.windows-x64` 读到 0.5.0。
- 旧格式清单回退顶层字段通过；平台条目缺 `sha256` / `size` 时返回 `null`，不会拿旧哈希配新 URL。

## [0.7.2] - 2026-12-06

桌面端自动下载、校验并替换更新。

### 新增

- `installUpdate`：按统一清单的 HTTPS 地址下载更新，边下边算 SHA-256，校验文件大小不超过 256 MB；校验失败立即删除。
- Windows 便携版：退出后由临时 `.cmd` 等待文件解锁、覆盖当前 exe 并重启；安装目录不可写时回退下载页。
- Linux AppImage：退出后用 `sh` 等待、覆盖 `$APPIMAGE`、`chmod +x` 并重启；非 AppImage 打开更新包。
- macOS：下载并校验 DMG 后调用系统打开，用户拖入「应用程序」完成安装。
- 工作台「检查更新」在桌面壳里改为下载并校验，成功后自动退出重启；失败打开下载页兜底。

### 验证

- `cargo check`、`cargo build --release` 通过。
- 13 个 Rust 单元测试通过，新增本地 HTTP 下载大小/SHA-256、更新文件名和 Windows 替换脚本测试。
- Windows 0.7.2 便携版启动正常；未在 macOS/Linux 实机验证替换。

## [0.7.1] - 2026-12-06

Tauri 桌面壳接入 1.0 统一清单。

### 新增

- `checkUpdate` 从占位实现改为读取 `latest.json`，按平台选择 `windows-tauri-x64` / `macos-x64` / `macos-arm64` / `linux-x64`。
- 校验 HTTPS、版本号、64 位小写 SHA-256 与文件大小；发现新版本返回版本、说明和下载页。
- 工作台「检查更新」在 Tauri 下显示新版本详情，确认后调用系统浏览器打开下载页；Windows 0.5 仍走原来的自动更新链路。
- 版本升到 `0.7.1`。

### 验证

- `cargo check`、`cargo build --release` 通过。
- 9 个 Rust 单元测试通过，新增版本号比较、SHA-256 格式、平台清单解析与旧格式回退测试。
- macOS / Linux 的 0.7.1 包由 `.github/workflows/desktop.yml` 构建；本机只验证 Windows 编译。

## [0.7.0] - 2026-12-06

macOS / Linux 跨平台桌面壳首个版本。Windows 0.5 与 Android 0.6 的发布链路不变。

### 新增

- 新增 `desktop/` Tauri 2 工程：Rust 宿主 + `app/home.html` 共用工作台，不再复制一套 UI。
- `app/bridge-tauri.js`：在 Tauri 的 `withGlobalTauri` 下实现 `window.tiny`，统一走 `tiny_call` 分发；Windows 注入 `bridge.js` 时自动让位。
- 工具窗口：在线网页 `WebviewUrl::External`、本地页面 `WebviewUrl::App`，每张卡独立窗口，重复点按聚焦原窗口。
- 工具库：读写系统应用数据目录的 `tools.json`，`.tmp` 写入 + `.bak` 备份后替换；兼容 `url`、`path`、`color`、`partition` 与 Windows 扩展字段。
- WebDAV 同步：`schema: 2`、按 id 合并、`updatedAt` 新者胜、30 天墓碑、ETag/`If-Match`、412 最多重试 3 次。
- WebDAV 密码写系统密钥库（Windows Credential Manager / macOS Keychain / Linux Secret Service），`sync-config.json` 不含明文。
- `tiny_call` 覆盖工作台现有接口：卡片增删改、打开工具、打开网址、标题、最小化/最大化/置顶、刷新、关闭、退出、同步配置与立即同步；不支持的接口返回明确错误。
- GitHub Actions 三路构建：Windows NSIS、Linux deb/AppImage、macOS Intel DMG；macOS 使用 `macos-15-intel`。

### 安全

- Tauri capability 只声明 `main` 窗口，`tiny_call` 再校验调用来源；外网工具页直接 `invoke` 被 ACL 拒绝，避免网页获得本地文件、密钥库和同步能力。

### 界面

- 工作台沿用 0.5 深色 matte teal 视觉，版本号显示 0.7.0；在线工具、本地页面、卡片编辑和同步弹层无需改动。
- 工具页是独立窗口，不带标签栏；Windows 0.5 的标签、托盘、快捷方式仍只在 Windows 版提供。

### 验证

- Windows `cargo check` 与 `cargo build --release` 通过，Release 便携 exe 12.8 MB。
- 4 个 Rust 单元测试通过：远端较新覆盖、远端较旧不覆盖、30 天墓碑清理、URL/本地路径校验。
- Windows 实机打开工作台、草料二维码在线页、便签本地页成功。
- 通过 WebView2 调试端口验证新增卡片、重启持久化、删除卡片、恢复内置列表。
- 本机模拟 WebDAV 服务端到端验证：密钥库密码、GET/PUT、远端新增合并、删除墓碑同步通过。
- macOS/Linux 由 CI 构建，未在本机运行；412 竞态分支未实际触发。

### 已知限制

- macOS/Linux 多窗口共享应用级 WebView 会话，没有每工具独立 Cookie 仓。
- 0.7 没有桌面快捷方式、单页 EXE、自动更新、单实例和标签栏；这些仍在 Windows 0.5 或 1.0 计划中。
- Linux 无 Secret Service 时保存 WebDAV 密码会失败并提示。

## [0.6.1] - 2026-12-06

Android 卡片图标同步补丁。Windows 0.5、桌面 0.7 不改。

### 新增

- Android 卡片支持 `icon` 字段：优先显示工具自带的 `icon`（http(s)、`data:` 图片或 `webapp/` 相对路径），没有时按网站域名自动取 `apple-touch-icon.png` / `favicon.ico`，再读取首页 `<link rel="icon">` 声明的 PNG，最后才回退首字母色块。
- 图标加载不引入图片库：固定 3 线程池 + 内存 LruCache + `filesDir/icon-cache` 磁盘缓存；失败不阻塞列表，也不把失败结果写进 `tools.json`。
- WebDAV 同步继续透传 `icon`，桌面端设置的图标会随 `tools.json` 到手机；Android 编辑卡片时保留图标字段。
- Android 版本升到 `versionCode 601` / `versionName 0.6.1`，沿用 0.6.0 的 Release keystore。

### 验证

- `assembleDebug`、`assembleRelease` 通过，APK 2.37 MB。
- `aapt` 读到 `versionCode=601`、`versionName=0.6.1`、minSdk 28、targetSdk 35。
- `apksigner` 证书 SHA-256 与 0.6.0 一致（`75d022a…`），可直接覆盖升级。
- 未在真机/模拟器上跑图标加载；本机 Android 模拟器仍因硬件加速缺失无法启动。

## [0.6.0] - 2026-12-06

Android 客户端首个版本。Windows 版功能与 0.5.0 保持一致，不重新打包。

### 新增

- 新增 `android/` 工程：Kotlin + 原生 View + RecyclerView + Material，不引入 Compose / React Native / Flutter，Release APK 约 2.35 MB。
- 卡片工作台：单列卡片、首字母色块、名称/说明/来源；点按打开，长按编辑或删除；右上角添加工具，底部同步入口与状态。
- 工具编辑：在线 `http(s)://` 或本地 `tools/…` 地址，名称 ≤40 字、说明 ≤160 字、颜色 `#RRGGBB`，保存前统一校验并原子写入 `tools.json`。
- 本机工具库：首次从 `assets/tools.json` 初始化，之后写 `filesDir/tools.json`；`.tmp` 替换、失败回退、损坏回退 assets、30 天墓碑清理。
- 工具页 WebView：JavaScript、DOM Storage、第三方 Cookie；禁止混合内容；下载交给系统浏览器；非 http(s) 链接交给外部应用；支持返回栈、刷新、浏览器打开和错误重试。
- 每个工具独立会话：工具页固定运行在 `:tool` 进程，用 `WebView.setDataDirectorySuffix` 按 `partition` 隔离 Cookie 与缓存；切换卡片时结束旧进程，避免串号。
- WebDAV 配置同步：与 Windows 共用 `schema: 2`、按 id 合并、`updatedAt` 新者胜、墓碑 30 天、ETag/`If-Match`、412 最多重试 3 次。
- WebDAV 密码用 Android Keystore AES/GCM 256 加密，只写 `sync-secret.bin`；`sync-config.json` 不存密码。
- 内置便签、番茄钟两个本地页面到 `assets/webapp/tools`。
- Release 签名构建：`app/build.gradle.kts` 读取本地 `keystore.properties`，开启 R8 与资源收缩。

### 界面

- 深色 matte teal 主题：`#0B1413` 底、`#12201E` 卡片、`#65E6D6` 强调色；Material 3 组件与 18dp 圆角卡片。
- 首页顶栏、空状态、同步状态、底部操作提示；工具编辑与同步使用原生弹层。
- Android 15 edge-to-edge 适配：根布局 `fitsSystemWindows`，避免状态栏和导航栏压住内容。

### 变更

- 版本号升至 0.6.0，`versionCode 600`；applicationId `com.wj5666619.tinyshell`。
- 最低 Android 9（API 28），目标 Android 15（API 35）；compileSdk 35、AGP 8.7.3、Kotlin 2.0.21、Gradle 8.9。
- Windows 版仍为 0.5.0，保持 1.15 MB 单文件 exe。

### 已知限制

- 受 Android WebView 单进程单数据目录限制，0.6 一次只保留一个工具页，没有桌面版多标签。
- 本地页面需要随 APK 打包，暂不支持运行时导入。
- 0.6 没有应用内更新检查，APK 需手动覆盖安装。

## [0.5.0] - 2026-12-06

### 新增

- WebDAV 配置同步：页脚「配置同步」打开设置弹层，填文件地址、用户名、密码；支持「只保存设置」和「立即同步」。
- 同步包 `schema: 2`，工具按 `id` 合并，工具级 `updatedAt` 新者胜出；删除写墓碑并保留 30 天。
- 同步写入使用 ETag / `If-Match`，遇到 412 会重新拉取并最多重试 3 次；成功后原子写入本机工具库并重绘首页。
- WebDAV 密码用 Windows DPAPI（CurrentUser）加密到 `sync-secret.bin`，明文不落盘；同步设置和状态分别存 `sync-config.json`、`sync-state.json`。
- 同步只上传工具卡片，不上传 Cookie、登录态、窗口位置；本机绝对图标路径不进入同步包，远端回退首字母色块。
- 单页 EXE 导出：在线工具右键「导出为单页 EXE」，复制当前宿主并在尾部追加 payload + SHA-256 + 长度 + magic；旁边写同名 `.sha256`。
- 宿主启动时先读自身尾部；校验通过则进入 `SinglePageWindow`，标题、网址和窗口尺寸来自 payload，不进入工作台。
- `bridge.js` 新增 `getSyncConfig`、`saveSyncConfig`、`syncNow`、`exportExe`；`ShellWindow` 对应接入。

### 界面

- 页脚新增「配置同步」入口和同步状态点；同步弹层包含地址、用户名、密码、上次同步时间、错误提示和同步结果。
- 卡片右键菜单新增「导出为单页 EXE」，只对在线工具显示。
- 首页版本号更新为 0.5.0；右键提示改为“编辑、创建快捷方式或导出 EXE”。

### 变更

- `build.ps1` 现在会同时把 `app.json.example` 复制成 `dist/app.json`。
- 更新清单改由 Release 资产提供：`app.json.example` 指向 `releases/latest/download/latest.json`，发布工作流按本次 exe 的哈希生成清单，避免本地构建与 CI 构建哈希不一致。
- 版本号升至 0.5.0，单文件 exe 约 1.15 MB。
- 同步和单页导出都沿用现有单文件宿主，不新增外部依赖。

## [0.4.0] - 2026-12-05

### 新增

- 界面内卡片管理：顶栏「添加工具」打开表单，支持名称、在线/本地、链接或相对路径、说明、图标地址、颜色；卡片右键可编辑、删除。
- 保存前统一校验（名称 ≤40、说明 ≤160、在线必须 http/https、本地必须是网页目录内存量文件、颜色 `#RRGGBB`），先写 `.tmp` 再替换，成功后首页立即重绘。
- 用户工具库：`%LOCALAPPDATA%\TinyShell\apps\<appId>\tools.json` 优先于 `--tools` / exe 旁边的 `tools.json` / 内置列表；损坏时记录日志并回退，避免打不开。
- 改名或换色会同步已打开标签；换 URL/path 会关闭旧标签并按新配置重建。全部删除后空状态提供「恢复内置列表」。
- 页脚版本号与托盘菜单新增「检查更新」；`updateUrl` + `autoUpdate` 支持启动时后台检查。
- 自动更新链路：下载到 `updates\` 先写 `.part`，校验 `size` + SHA-256，再用隐藏 PowerShell 助手等主进程退出后备份 `.bak`、替换 exe、重启；失败回滚。
- 更新清单新增 `sha256` / `size` 字段；下载与清单地址只允许 https，本机调试允许 `http://127.0.0.1` / `localhost`。
- JS 桥新增 `saveTool`、`deleteTool`、`resetTools`、`checkUpdate`；`listTools` 增加 `colorValue`、`iconRaw`、`location` 供表单回填。
- 配置新增 `autoUpdate`（默认 `true`）。

### 界面

- 顶栏新增「添加工具」次级按钮；页脚改为 `v0.4.0 · 工具来源 · 检查更新`。
- 新增卡片编辑弹层：双列图标/颜色、7 个色板、内联错误提示、焦点循环、Esc 关闭、点击遮罩关闭。
- 空状态改为引导添加工具，并在工具全部删除时提供恢复内置列表入口。
- 卡片增删后保持当前分类与搜索状态，并聚焦刚保存的卡片。

### 变更

- 版本号升至 0.4.0，单文件 exe 约 1.12 MB。
- 内置网页包随新首页与编辑弹层更新。

## [0.3.0] - 2026-12-05

### 界面

- 首页重做为 App Shell：左侧分类导航（全部 / 在线 / 本地），右侧两列工具卡片；分类、搜索和结果数量联动。
- 全新扁平深色配色：`#0A0C0F` 底、`#11151A` 面板、`#2DD4BF` 强调色；去掉大面积渐变与发光，改用 1px 描边和工具色侧线。
- 顶部改为工作台顶栏：面包屑、搜索框、`+ 新标签` 主按钮；新增日期、工具总数、在线/本地统计、底部状态条。
- 卡片改为两列信息卡：44px 图标、两行说明、来源角标、打开箭头；保留右键菜单和键盘操作。
- 完整焦点样式、`prefers-reduced-motion`、窄窗口响应式布局（900px 以下导航折到顶部，620px 以下单列）。
- 标签栏重绘：50px 高、圆角选中态、工具色左侧标记、独立的新建按钮；首页强调色改为青绿色。

### 变更

- 默认窗口底色从 `#0F1115` 改为 `#0A0C0F`。
- 版本号升至 0.3.0；首页截图更新。

## [0.2.2] - 2026-12-05

### 新增

- 首页卡片右键菜单：「打开」「创建桌面快捷方式」；快捷键 `ContextMenu` / `Shift+F10` 同样可用。
- 每个工具生成独立 `.lnk`：图标取工具自身图片，没有图片则生成 256×256 首字母色块；目标为 `TinyShell.exe --open <id>`。
- 快捷方式会带上当前实例的 `--config` / `--app` / `--tools` 路径，自定义配置也能直达。
- 桥新增 `createShortcut(id)`；单实例 IPC 支持 `open <id>`，双击快捷方式时由已运行实例打开对应标签，不再多开进程。

## [0.2.1] - 2026-12-05

### 新增

- `tools.json` 的 `inject` 字段：给单个工具注入 CSS / JS，用于去广告、改深色、补快捷键；只在本机 profile 生效，每次页面加载自动重放。
- `inject.runAt`：默认 `ready`（DOM 就绪后），可设 `start` 在站点脚本之前执行。
- 注入失败只在控制台告警，不阻断页面；单条注入上限 256 KB，超出跳过并写日志。

## [0.2.0] - 2026-12-05

从「一张网页一个 exe」改成「一个窗口装下所有网页工具」。

### 新增

- 首页宫格：按在线工具 / 本地页面分组，支持搜索（`Ctrl+K`）、首字母色块、来源角标。
- 标签栏：自绘 GDI 标签、关闭按钮、中键关闭、滚轮横向滚动；`+` 新建任意网页标签。
- `tools.json` 工具列表：`url` 在线站点与 `path` 本地页面二选一，支持 `partition`、`color`、`icon`、`zoom`、`devTools`；找不到文件时使用 exe 内置列表。
- 每个工具独立 WebView2 profile：Cookie、缓存、`localStorage` 隔离；相同 `partition` 可共享登录。
- 页面弹窗变成新标签，且沿用当前工具的 profile。
- `--open <工具 id>`：启动直接打开某个工具，可做桌面快捷方式。
- 托盘菜单：首页、新建网页标签、重新加载 / 编辑工具列表。
- 新增两个本地示例：便签（多便签、自动保存）、番茄钟（圆环进度、今日计数）。
- 桥新方法：`listTools`、`openTool`、`openUrl`、`openUrlDialog`、`getTool`、`closeTab`；`setTitle` 改为改当前标签标题。

### 变更

- 默认窗口 1040×720，默认标题「小壳工作台」，默认首页 `home.html`。
- 导航策略按标签类型区分：本地页面的外链交给浏览器，在线工具在 http/https 内自由跳转。
- `--dev` 热重载只刷新首页与本地标签，不打断在线工具。
- README、架构、打包文档与截图全部按工作台重写。

## [0.1.0] - 2026-12-05

首次发布。

### 新增

- 单文件 exe（1.04 MB）：.NET Framework 4.8 自带运行时 + 系统 WebView2，依赖用 Costura 织入，原生 loader 从资源释放。
- 内置网页包：`app/` 目录压成 zip 嵌入 exe，按内容哈希解压到本地缓存；exe 旁的 `app/` 目录可直接覆盖。
- 窗口能力：尺寸/位置记忆（含多显示器校正）、缩放、置顶、深色标题栏。
- 托盘：菜单（显示/隐藏、开机启动、打开目录、重新加载、开发者工具、关于、退出）、双击唤回、关闭到托盘。
- 全局热键：语法解析、被占用时跳过并提示。
- 单实例：互斥量 + 命名管道，`AllowSetForegroundWindow` 保证唤回时真的到前台。
- 外链与新窗口拦截：只放行 http / https / mailto。
- `window.tiny` 桥：`setTitle`、`getVersion`、`getConfig`、`openExternal`、`minimize`、`toggleMaximize`、`setAlwaysOnTop`、`reload`、`quit`。
- 开发模式 `--dev`：开发者工具、右键菜单、页面热重载。
- 更新提示：静态 JSON 清单，只提示 + 打开下载页。
- 示例页：深色玻璃风格，演示全部接口。


