# 架构

小壳工作台是一个「一个窗口 + 多个 WebView2」的桌面容器。理解三件事就够了：**标签怎么管、会话怎么隔离、页面和外壳怎么说话**。

## 分层

```
Program.cs
  ├─ 命令行、WebView2 运行时检查、单实例、网页根目录解析
  └─ ShellWindow
       ├─ TabStrip（自绘标签栏，GDI）
       ├─ Panel _host
       │    ├─ WebView2（首页）
       │    ├─ WebView2（工具 A，profile=a）
       │    └─ WebView2（工具 B，profile=b）
       ├─ ToolCatalog（用户工具库 / tools.json / 内置列表）
       ├─ 托盘 / 热键 / 窗口记忆
       ├─ UpdateChecker + UpdateService（清单、下载、校验、替换）
       └─ JS 桥（bridge.js + WebMessageReceived）
```

外壳不渲染 UI 细节：首页工作台（左侧分类导航、两列卡片、搜索、本地工具页面）全部是 HTML/CSS，外壳只提供窗口和 API。这样换皮肤不用改 C#。

## 标签模型

`ShellWindow.Tab` 是一个标签的全部状态：

| 字段 | 说明 |
| --- | --- |
| `Id` | `home` / `tool-<工具id>` / `web-<序号>` |
| `Kind` | Home、Online、Local |
| `Tool` | 对应的工具定义；临时网页标签为空 |
| `Profile` | WebView2 配置档名 |
| `View` | 该标签的 WebView2 控件 |
| `Closable` | 首页固定不可关 |
| `TitleCustom` | 页面调用过 `setTitle` 后不再被 `document.title` 覆盖 |

- 首页在启动时创建，始终是第一个标签。
- 工具标签**懒创建**：点卡片才 new WebView2，创建后 `Dock=Fill` 叠在 `_host` 里，靠 `Visible` 切换。
- 同一个工具重复点击只会切到已有标签。
- 关闭标签会 `Dispose` 对应的 WebView2；首页不能被关闭。
- 标签栏用 GDI 自绘（`TabStrip.cs`），支持悬停、关闭按钮、中键关闭、滚轮横向滚动，标签多时自动把选中项滚进视野。

窗口布局不用 WinForms 的 Dock 叠放（Fill 与 Top 会互相压），而是在 `OnLayout` 里按 `ClientSize` 显式计算：标签栏固定高度，内容区吃掉剩余空间。

## 会话隔离

所有 WebView2 共用一个 `CoreWebView2Environment`（用户数据目录 `...\apps\<name>\webview`），但每个工具通过 `CoreWebView2ControllerOptions.ProfileName` 指定自己的配置档：

```csharp
var options = _environment.CreateCoreWebView2ControllerOptions();
options.ProfileName = tool.Partition ?? tool.Id;   // 只保留 [A-Za-z0-9_-]
await view.EnsureCoreWebView2Async(_environment, options);
```

- 多个 profile 共享浏览器进程组的公共资源（内存、编译缓存、安全数据），但 Cookie、缓存、`localStorage` 各自独立。
- 老运行时若不支持多 profile，会退回默认档并在日志里记一行 `profile ... failed, fallback to default`。
- `partition` 相同的工具共享登录状态，这是唯一让两个标签共用会话的方式。

## 页面注入

`tools.json` 的 `inject` 会在每个标签创建时注册为 `AddScriptToExecuteOnDocumentCreatedAsync`，因此每次导航、刷新都会重放，而不是只在第一次生效。

- CSS 被拼成 JSON 字符串字面量后放进脚本，由脚本创建 `<style data-tinyshell="inject">`；不经过 `eval`，也不依赖站点是否允许 eval。
- JS 原样内联在 `try` 块里，默认在 `DOMContentLoaded` 执行；`runAt: "start"` 改在文档创建时执行。
- 注入脚本与桥脚本相互独立：桥先注册，注入后注册；注入代码出错只影响它自己。
- 代价是站点 CSP 仍可能拒绝内联样式（少数站点），脚本不受影响。

## 导航策略

每个标签在 `NavigationStarting` 里按类型判断，越界就 `Cancel` 并交给系统浏览器：

| 当前标签 | http/https | file: | about/data/blob | 其他 scheme |
| --- | --- | --- | --- | --- |
| 首页 / 本地页面 | 拦截 → 外部浏览器 | 仅限网页根目录内 | 放行 | 拦截 |
| 在线工具 / 临时网页 | 放行 | 拦截 | 放行 | 拦截（mailto 交给系统） |

`NewWindowRequested`：

- 在线工具的弹窗 → 用同一个 profile 新建标签，登录状态延续。
- 本地页面的弹窗 → 外部浏览器。

在线工具的右键菜单与浏览器快捷键默认打开（更像浏览器），本地页面默认关闭（更像应用）；`--dev` 会全部打开。

## 页面 API

`bridge.js` 在 `AddScriptToExecuteOnDocumentCreatedAsync` 时注入，页面脚本执行前就有 `window.tiny`。消息格式：

```
页面 → 宿主  { id, method, args: [] }
宿主 → 页面  { id, ok, result, error }
```

宿主为每个 WebView2 单独挂 `WebMessageReceived`，闭包捕获所属 `Tab`，所以同一套方法能知道「现在是谁在调用」。回复统一走 `PostWebMessageAsJson`。

实现的边界：

- `setTitle` 改的是**当前标签**标题，不是窗口标题；窗口标题由外壳拼成 `标签 · 应用名`。
- `openExternal` 只允许 http/https/mailto，防止页面拿 `file:` 或自定义协议当跳板。
- `openTool` / `openUrl` 只接受工具列表里的 id 与 http(s) 链接。
- 所有异常都会转成 `{ ok:false, error:"中文原因" }`，页面侧抛 `Error`，同时写日志。

## 工具库与更新

**工具库**：启动顺序是 `--tools` → `%LOCALAPPDATA%\TinyShell\apps\<name>\tools.json` → exe 旁边 `tools.json` → exe 内置列表。界面里的增删改只写本机工具库；写入前先 `Clone()` 一份，校验通过后先写 `.tmp` 再替换正式文件，失败保留旧文件。保存后重建 `ToolCatalog`，同步标签（改名/换色只更新标签，换 URL/path 会关闭旧标签），再返回新的客户端数组让首页重绘。

**同步**：`SyncService` 读写 `sync-config.json` / `sync-state.json`，密码单独用 DPAPI 加密到 `sync-secret.bin`。同步包是 `schema: 2` 的工具数组，按 id 合并，删除墓碑保留 30 天；WebDAV 写入带 ETag/`If-Match`，412 时重新拉取并最多重试 3 次。同步成功后只关闭工具标签，首页通过桥返回的新 `tools` 数组重绘。

**单页 EXE**：`SinglePageStore` 把 `payload.json + SHA-256 + 长度 + TSG1EXE!` 追加在当前宿主 exe 末尾。`Program` 启动先读尾部，校验通过后进入 `SinglePageWindow`，只加载 payload 里的 http/https 地址，不进入工作台、不加载工具库。

**更新**：`UpdateChecker` 读版本清单，只接受 https（本机 `127.0.0.1` / `localhost` 例外），`sha256` 必须是 64 位十六进制；`UpdateService` 下载到 `updates\<version>.exe.part`，校验 `size` + SHA-256 后改名。替换 exe 用 `%TEMP%\tinyshell-update-<guid>.ps1`：等当前 PID 退出 → 备份 `.bak` → 复制新文件 → `Start-Process` 重启；任一步失败会把 `.bak` 回滚并重启旧版，日志写 `updates\update-helper.log`。

`autoUpdate` 只控制“是否自动下载”，不会静默替换：下载校验完成后仍会弹窗让用户确认重启。程序目录不可写或清单缺少 `sha256` 时自动退回手动下载页。

## 启动与退出

1. `Program` 解析参数，读 `app.json`，检查 WebView2 运行时，准备原生 loader。
2. 单实例：命名互斥量 + 命名管道；重复启动只把已有窗口唤到前台。第二个实例带 `--open <id>` 时，管道消息是 `open <id>`，首个实例收到后打开对应标签，因此桌面快捷方式不会多开进程。
3. 解析网页根目录（`--app` → exe 旁 `app\` → 内置 zip），加载工具库（`--tools` → 用户工具库 → exe 旁 → 内置）；用户库损坏时记录日志并回退。
4. 创建环境 → 首页标签 → 可选 `--open <id>` 直接打开某个工具 → 配置了 `updateUrl` 时后台检查更新。
5. 关闭时按 `hideOnClose` 决定缩托盘还是退出；退出前保存 `window.json`，释放所有 WebView2。

托盘菜单提供：首页、显示/隐藏、开机启动、新建网页标签、重新加载工具列表、编辑工具列表、检查更新、打开程序/网页目录、开发者工具、关于、退出。

## 热重载

`--dev` 时监听网页根目录，300 ms 防抖后重新加载**首页与本地标签**；在线工具不刷新，避免把正在填的表单刷掉。

## 体积

| 组成 | 处理 |
| --- | --- |
| .NET 运行时 | Windows 自带 .NET Framework 4.8 |
| 浏览器 | 系统 WebView2 运行时 |
| WebView2 托管封装、Newtonsoft.Json | Costura 织入 |
| `WebView2Loader.dll` | 内置资源，启动释放到 `%LOCALAPPDATA%\TinyShell\bin` |
| 首页与示例工具 | zip 资源 |

成品 1.15 MB。代价：只支持 Windows，依赖 .NET Framework 4.8 与 WebView2 运行时。

## 取舍

- **不做自定义无边框标题栏**：原生标题栏换来拖动、贴边、最大化、任务栏行为全部正确，深色靠 DWM 属性解决。
- **不做多窗口**：标签足够覆盖「很多网页工具」的场景，多窗口会带来焦点、托盘、窗口记忆的一整套复杂度。
- **不做静默更新**：自动更新会下载并校验，但替换前必须由用户点“重启并安装”，避免小工具在不知情时被替换。
