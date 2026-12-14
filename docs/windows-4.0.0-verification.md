# Windows 4.0.0 构建与实测记录

日期：2026-12-14 · 产物：`TinyShell.exe` 5,532,160 字节 · SHA-256 `55fb58795af178a955cd14b2de6e49a6242dabfd73bc0327a34d497aa0d77f8b`

## 编译

```
.\build.ps1 -OutDir dist-ai
```

`dotnet restore` → 压 `app/` 成 `src/TinyShell/webapp.zip`（内置网页包 3794.4 KB）→ 拷 `WebView2Loader.dll` → `dotnet publish -c Release -p:DebugType=none`。工具链：.NET SDK 10.0.400，目标 net48，WebView2 SDK 1.0.4370.26。

## 逐项实测

| 项目 | 结果 |
| --- | --- |
| `/health` | `{"ok":true,"name":"TinyShell AI","version":"4.0.0","url":"about:blank","cdpPort":9222,"apiPort":9333}` |
| CDP `/json/version` | 返回 Edg/158.0.4370.61 |
| CDP `/json/list` | 能列出当前页面 |
| 导航 + 等待 + 输入 | 打开百度，`/wait #kw` 后 `/type` 写入 12 字，`/eval` 读回值一致 |
| 截图 | 33 KB PNG，文件头 `89 50 4E 47`，画面正常渲染、输入的字符可见，无黑屏 |
| PDF | 149 KB，文件头 `%PDF-` |
| Cookie | 百度域下取到 9 条 |
| 跳转 | 必应 301 到 `cn.bing.com`，`/url` 与标题均正确 |
| MCP | 一轮 6 条 JSON-RPC 请求全通（initialize / tools/list / tools/call / ping） |
| 端口冲突 | 第二个实例 8 秒内自退，`state.json` 写入「端口 9333 被占用」 |
| `/shutdown` | 进程数归零 |
| `--ui` | 弹出「小壳工作台」，关闭后 AI 实例继续运行 |
| 托盘 | 图标出现，双击开工作台；菜单四项可用 |
| 更新检查（启动自动） | jsDelivr 返回 3.0.1 < 本地 4.0.0、raw 失败、Pages 超时，最终日志 `update check: latest is 4.0.0`，无弹窗 |

## 踩过并修掉的坑

1. `HttpClient` 要显式 `using System.Net.Http;`（net48 单文件下没有隐式引用）。
2. `Core.Navigate` 只收 `string`，传 `Uri` 编译不过。
3. `RunOnUi` 返回 `Task<Task<string>>`，直接 await 拿到的是内层 Task，改成 `ExecAsync` / `CdpAsync` 两个内部辅助方法二次 await。
4. net48 没有 `string.Split(string)`，改 `Split(new[]{"\r\n"}, StringSplitOptions.None)`。
5. `Core.Source` / `DocumentTitle` 在 HTTP 线程读会抛异常，改成 `SourceChanged` 事件缓存 `_url`，`InfoAsync` 走 UI 线程。
6. 构建时 `dist-ai\TinyShell.exe` 被残留进程占用，`Stop-Process -Force` 后重建。
7. 更新检查在「本地版本高于清单」时误报「所有更新源不可用」，见 [release-4.0.0.md](release-4.0.0.md) 对应小节。

## 已知边界

- 仅 Windows。macOS / Linux 仍是 0.7.x Tauri 工作台。
- 无代码签名，首次运行可能有 SmartScreen 提示。
- AI 模式默认监听 `127.0.0.1`，同机其它进程可访问；需要隔离时加 `--api-token`。