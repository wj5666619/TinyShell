# TinyShell 4.0.0：同一个 exe，变成给 AI 用的无头浏览器

发布日期：2026-12-14 · Windows 10/11 · 单文件 5.28 MB

这版不是加功能，是换形态。工作台那一套（3.0.1）原地冻结，主线转到「AI 用的浏览器」：双击不再弹界面，而是后台常驻一台浏览器，同时开三条通道给 AI 用。

## 默认形态变了

- **不带参数启动 = AI 无头浏览器**：窗口不可见、后台常驻，托盘留一个图标。
- **`--ui`**：打开原来的「小壳工作台」，界面那一套一行没删。
- **托盘菜单**：打开工具工作台 / 复制接口地址 / 复制 CDP 地址 / 打开数据目录 / 退出。双击托盘图标直接开工作台。

## 三条通道

**CDP（默认 9222）**

- Playwright：`chromium.connectOverCDP('http://127.0.0.1:9222')`
- Puppeteer：`puppeteer.connect({ browserURL: 'http://127.0.0.1:9222' })`
- 实测 `/json/version` 返回内核版本，`/json/list` 能看到页面。

**本地 HTTP（默认 9333，只绑 127.0.0.1）**

| 接口 | 作用 |
| --- | --- |
| `/health` | 版本、当前 URL、两个端口 |
| `/navigate` `/back` `/forward` `/reload` | 导航与历史 |
| `/click` `/type` `/press` `/eval` | 交互 |
| `/wait` | 等选择器或等网络空闲 |
| `/text` `/html` `/cookies` | 取内容 |
| `/screenshot` `/pdf` | 截图回 PNG，PDF 回二进制 |
| `/viewport` | 改视口尺寸 |
| `/shutdown` | 干净退出 |

带 `--api-token` 时校验请求头 `X-TinyShell-Token`；接口自带 CORS，方便本地前端直接调。

**MCP（stdio）**

`TinyShell.exe --mcp` 起一个 JSON-RPC 服务，16 个工具：navigate / click / type / press / eval / text / html / screenshot / pdf / wait / viewport / back / forward / reload / current_url / cookies。截图直接以图片内容返回，也可以给 `savePath` 落盘。配进 MCP 客户端即可，示例见 [ai-browser.md](ai-browser.md)。

## 无界面也能出图的原因

窗口挪到屏幕外、`Opacity = 0`，但不用 `PrintWindow` 或 `CopyFromScreen`——截图和打印都走 DevTools 协议（`Page.captureScreenshot` / `Page.printToPDF`），渲染在浏览器进程里完成，窗口看不看得见都不影响输出。

WebView2 属性（`Source`、`DocumentTitle`、`CanGoBack`）只能在 UI 线程读，所有页面操作都 `BeginInvoke` 回 UI 线程并串行化，HTTP 和 MCP 线程不直接碰控件。

## 顺手修的更新检查

- 以前远端清单版本低于本地时会被记成「源失败」，全部源都旧就抛「所有 N 个更新源均不可用」。现在只要有任意一个源拿到了合法清单且版本不比本地新，就判定为已是最新，其余源超时或被墙不再算失败。
- 启动时的自动检查失败不再弹托盘气泡，只写日志；手动「检查更新」仍然会明确给出结果。

## 启动参数

| 参数 | 说明 |
| --- | --- |
| `--ai` / `--headless` | 显式进入 AI 模式（现在是默认） |
| `--ui` | 打开工具工作台 |
| `--cdp-port` | CDP 端口，默认 9222 |
| `--api-port` | HTTP 端口，默认 9333 |
| `--ai-visible` | 调试用：把窗口显示出来 |
| `--profile` | 浏览器数据目录，默认 `%LOCALAPPDATA%\TinyShell\ai-profile` |
| `--ai-url` | 启动时先打开一个地址 |
| `--api-token` | HTTP 接口令牌 |
| `--nav-timeout` | 导航超时（毫秒） |
| `--mcp` | 只起 stdio MCP 服务，转发到本地 HTTP |

端口被占用时不静默失败：写 `%LOCALAPPDATA%\TinyShell\ai\state.json` 说明占用情况，然后干净退出。

## 下载与校验

- 主地址：`https://wj5666619.github.io/TinyShell/downloads/TinyShell-4.0.0.exe`
- 备用：jsDelivr、`ghfast.top` 镜像、GitHub Release 直连
- SHA-256：`55fb58795af178a955cd14b2de6e49a6242dabfd73bc0327a34d497aa0d77f8b`
- 大小：5,532,160 字节

## 边界

- 只有 Windows 版本有这个形态；macOS / Linux 仍是 0.7.x 的 Tauri 工作台。
- 无 Authenticode 签名，首次运行可能触发 SmartScreen。
- AI 模式不带任何鉴权就用 127.0.0.1 本机端口；同机其它进程能访问，介意的话加 `--api-token`。