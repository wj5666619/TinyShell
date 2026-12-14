# AI 浏览器模式

TinyShell 4.0 起，同一个 exe 可以当**给 AI 用的无头浏览器**：不开界面、常驻在后台，把 WebView2 的页面能力同时开成两条通道。

- **DevTools 协议（CDP）**：默认 `127.0.0.1:9222`，Playwright / Puppeteer / 自己的 CDP 脚本都能直连。
- **本地 HTTP 接口**：默认 `127.0.0.1:9333`，导航、点击、输入、取文、截图、导出 PDF 都是一条 POST。
- **MCP 服务**：`--mcp` 起一个 stdio 进程，把上面的接口包成工具，交给支持 MCP 的客户端。

4.0 起**不带参数双击就是 AI 模式**。工作台没有消失：加 `--ui` 启动，还是原来的工具工作台。

## 起一个浏览器

```powershell
TinyShell.exe
```

常用参数：

| 参数 | 默认 | 说明 |
|---|---|---|
| `--ai` | 默认开 | 无界面常驻，开 CDP 与 HTTP（不写这个参数也一样） |
| `--ui` | — | 打开原来的工具工作台 |
| `--ai-visible` | 关 | 把窗口显示出来，人工排查用 |
| `--cdp-port` | 9222 | DevTools 协议端口 |
| `--api-port` | 9333 | 本地 HTTP 端口 |
| `--profile` | `%LOCALAPPDATA%\TinyShell\ai-profile` | 浏览器数据目录（Cookie、登录态都在这里） |
| `--ai-url` | 空 | 启动后先打开的网址 |
| `--api-token` | 空 | 设了之后每个请求要带 `X-TinyShell-Token` |
| `--nav-timeout` | 20000 | 单次导航超时（毫秒） |

启动后可以在 `%LOCALAPPDATA%\TinyShell\ai\state.json` 看到实际端口、PID 和 profile 路径。

## 本地 HTTP 接口

全部只绑 `127.0.0.1`，请求体是 JSON，返回也是 JSON；截图回 `image/png`，PDF 回 `application/pdf`。

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/health` | 存活、版本、当前地址 |
| GET | `/url` | 当前 URL、标题、能否前进后退 |
| GET | `/text?selector=` | 页面或元素的可见文字 |
| GET | `/html?selector=` | 页面或元素的 HTML |
| GET | `/screenshot?full=1` | 截图，`full=1` 截整页 |
| GET | `/pdf` | 当前页打印成 PDF |
| GET | `/cookies` | 当前页面的 Cookie |
| POST | `/navigate` | `{"url":"...","timeoutMs":20000}` |
| POST | `/click` | `{"selector":"#submit"}` |
| POST | `/type` | `{"selector":"#kw","text":"...","submit":false,"clear":true}` |
| POST | `/press` | `{"key":"Enter"}`，支持 Enter / Tab / Escape / 方向键等 |
| POST | `/eval` | `{"js":"document.title"}` |
| POST | `/wait` | `{"selector":"#list","timeoutMs":15000}` 或 `{"js":"...","timeoutMs":...}` |
| POST | `/viewport` | `{"width":1280,"height":800}` |
| POST | `/back` `/forward` `/reload` | 历史与刷新 |
| POST | `/shutdown` | 关掉浏览器进程 |

示例：

```powershell
curl.exe -s -X POST http://127.0.0.1:9333/navigate -H "Content-Type: application/json" -d "{\"url\":\"https://www.baidu.com\"}"
curl.exe -s -X POST http://127.0.0.1:9333/type -H "Content-Type: application/json" -d "{\"selector\":\"#kw\",\"text\":\"TinyShell\",\"clear\":true}"
curl.exe -s "http://127.0.0.1:9333/screenshot" -o shot.png
```

## 接入 Playwright / Puppeteer

CDP 端口开着，等于一个标准 Chromium：

```js
const { chromium } = require('playwright');
const browser = await chromium.connectOverCDP('http://127.0.0.1:9222');
const page = browser.contexts()[0].pages()[0];
await page.goto('https://example.com');
console.log(await page.title());
```

Puppeteer 把 `connectOverCDP` 换成 `puppeteer.connect({ browserURL: 'http://127.0.0.1:9222' })` 即可。

## 接入 MCP 客户端

先起浏览器本体，再把 `--mcp` 当子进程配进客户端：

```json
{
  "mcpServers": {
    "tinyshell-browser": {
      "command": "D:\\path\\TinyShell.exe",
      "args": ["--mcp", "--api-port", "9333"]
    }
  }
}
```

工具清单：`navigate`、`click`、`type`、`press`、`eval`、`text`、`html`、`screenshot`、`pdf`、`wait`、`viewport`、`back`、`forward`、`reload`、`current_url`、`cookies`。`screenshot` 直接回图片内容，给 `savePath` 时同时落盘；`pdf` 默认存到 `%TEMP%\tinyshell\`。

## 边界

- 只绑 `127.0.0.1`，不监听公网；多用户机器上建议加 `--api-token`。
- 单页模型：一个进程一张页面，需要并行任务就起多个实例，用不同的 `--api-port` / `--cdp-port` / `--profile`。
- 页面加载失败时 `/navigate` 会返回 `ok:false` 和 WebView2 的错误码，不会假装成功。
- 无头窗口不开 GPU 合成之外的东西，弹窗、下载这类交互仍按 WebView2 默认策略走；需要人工看时用 `--ai-visible`。