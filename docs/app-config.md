# app.json 配置参考

配置文件放在 exe 同目录，文件名固定为 `app.json`（也可以用 `--config` 指定别的路径）。
所有字段都可以省略，省略即使用下面的默认值。未知字段会被忽略，写错了不会导致启动失败。

```json
{
  "name": "小壳",
  "title": "小壳工作台",
  "entry": "home.html",
  "width": 1040,
  "height": 720,
  "hotkey": "Ctrl+Alt+T"
}
```

工具列表是另一份文件 `tools.json`，格式见 [tools.md](tools.md)。

## 字段

| 字段 | 类型 | 默认 | 说明 |
| --- | --- | --- | --- |
| `name` | string | `"小壳"` | 应用名。决定窗口标题（未设 `title` 时）、托盘提示、HKCU 启动项名称、数据目录名。同名应用共享单实例锁 |
| `title` | string | `"小壳工作台"` | 窗口标题 |
| `entry` | string | `"home.html"` | 首页文件，相对网页根目录，不允许包含 `..`。改动它就能换掉整个宫格首页 |
| `width` | int | `1040` | 初始窗口宽度，限制 240–8000 |
| `height` | int | `720` | 初始窗口高度，限制 200–8000 |
| `minWidth` | int | `760` | 最小宽度，不超过 `width` |
| `minHeight` | int | `520` | 最小高度，不超过 `height` |
| `resizable` | bool | `true` | 是否允许缩放；`false` 时最大化按钮隐藏，`toggleMaximize` 会被拒绝 |
| `alwaysOnTop` | bool | `false` | 启动时置顶 |
| `hideOnClose` | bool | `false` | 点关闭按钮缩到托盘而不是退出；托盘不可用时仍然退出 |
| `tray` | bool | `true` | 显示托盘图标与菜单 |
| `singleInstance` | bool | `true` | 只允许一个进程；重复启动会把已有窗口提到前台 |
| `rememberWindow` | bool | `true` | 记住位置、大小、最大化状态，写在 `%LOCALAPPDATA%\TinyShell\apps\<name>\window.json` |
| `autoStart` | bool | `false` | 写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，不需要管理员权限 |
| `devTools` | bool | `false` | 允许开发者工具与右键菜单（命令行 `--dev` 会强制打开） |
| `contextMenu` | bool | `false` | 允许网页默认右键菜单 |
| `hotkey` | string | 空 | 全局唤醒热键，留空关闭。语法见下 |
| `zoom` | double | `1.0` | 页面缩放，限制 0.5–3.0 |
| `backgroundColor` | string | `"#0A0C0F"` | 窗口底色与 WebView2 默认背景，支持 `#RRGGBB` / `#AARRGGBB`；深色会自动切成深色标题栏 |
| `icon` | string | 空 | 窗口与托盘图标，`.ico` 路径，相对 exe 目录 |
| `userAgent` | string | 空 | 自定义 UA，留空用 WebView2 默认 |
| `updateUrl` | string | 空 | 版本清单地址，留空不检查更新 |
| `autoUpdate` | bool | `true` | 发现新版且清单带 `sha256` 时自动下载，校验通过后提示重启；`false` 只打开下载页 |

## 热键写法

形如 `Ctrl+Alt+T`：

- 修饰键：`Ctrl`（或 `Control`）、`Alt`、`Shift`、`Win`（或 `Windows` / `Meta`），至少一个。
- 主键：`A`–`Z`、`0`–`9`、`F1`–`F24`、`Space`、`Enter`、`Tab`、`Esc`、`Insert`、`Delete`、`Home`、`End`、`PageUp`、`PageDown`、`Up`、`Down`、`Left`、`Right`，以及 `` ` ``、`-`、`=`、`;`、`,`、`.`。
- 写法有误或被别的程序占用时，只记一行日志并跳过，不会阻断启动。

## 更新清单

`updateUrl` 指向一个静态 JSON（可以放 Cloudflare Pages、R2、GitHub raw）。为了防篡改，下载地址只允许 `https`；本机调试可用 `http://127.0.0.1` 或 `http://localhost`。

```json
{
  "version": "0.5.0",
  "url": "https://example.com/tinyshell/TinyShell.exe",
  "sha256": "64位小写十六进制",
  "size": 1202176,
  "notes": "WebDAV 配置同步与单页 EXE 导出"
}
```

- `version` 与 `url` 必填，缺失则跳过；`notes`、`size` 可选。
- `sha256` 必须是 64 位十六进制；自动更新必须提供，否则只允许手动打开下载页。
- 只有远端版本严格大于当前版本才会提示；检查失败只写日志，不打扰用户。开发模式下跳过。
- `autoUpdate: false`：弹窗询问是否打开下载页，由浏览器下载，不替换 exe。
- `autoUpdate: true`（默认）：
  1. 检查到新版本且清单带 `sha256` 后，下载到 `%LOCALAPPDATA%\TinyShell\apps\<name>\updates\TinyShell-<version>.exe`，先写 `.part`。
  2. 校验 `size` 和 SHA-256，通过后才改名为正式文件；失败会删掉临时文件。
  3. 弹窗询问“现在重启并安装吗？”。选“是”后启动隐藏的 PowerShell 助手，等主进程退出，备份当前 exe 为 `.bak`，复制新文件并重启；替换失败会回滚。
  4. 选“否”时保留已下载文件，下次检查会重新验证。
- 自动替换要求 exe 所在目录可写；放在 `Program Files` 等只读目录时，会提示手动下载。
- 页脚版本号和托盘菜单都能手动触发检查；启动时也会在后台检查一次。

清单示例文件见 `app.json.example` 与发布流程 [packaging.md](packaging.md)。

## 数据目录

| 路径 | 内容 |
| --- | --- |
| `%LOCALAPPDATA%\TinyShell\apps\<name>\logs\tiny-shell.log` | 日志，超过 1 MB 滚动为 `.1` |
| `%LOCALAPPDATA%\TinyShell\apps\<name>\webview\` | WebView2 用户数据（各工具的 profile 都在这一个目录下） |
| `%LOCALAPPDATA%\TinyShell\apps\<name>\window.json` | 窗口位置与大小 |
| `%LOCALAPPDATA%\TinyShell\apps\<name>\tools.json` | 界面里保存的用户工具库；不存在时回退到 `--tools` / exe 旁边 / 内置列表 |
| `%LOCALAPPDATA%\TinyShell\apps\<name>\updates\` | 自动更新下载的文件与 `update-helper.log` |
| `%LOCALAPPDATA%\TinyShell\web\<hash>\` | 内置网页包解压目录，按内容哈希分版本，保留最近 4 份 |
| `%LOCALAPPDATA%\TinyShell\bin\WebView2Loader.dll` | 从 exe 资源释放的原生 loader |

每个在线工具的 Cookie 与缓存都在 `webview\` 下的独立 profile 里，删掉 `webview\` 等于让所有工具退出登录。

换一个 `name` 就相当于换了一套独立的数据与单实例空间。

## 排错

1. 先看日志末尾：`%LOCALAPPDATA%\TinyShell\apps\<name>\logs\tiny-shell.log`。
2. “首页文件不存在”：检查 `entry` 与网页根目录。根目录顺序是 `--app` 参数 → exe 旁的 `app/` → exe 内置包。
3. 工具卡片不出现或点了没反应：检查 `tools.json` 是否合法，托盘菜单「重新加载工具列表」会给出错误原因。
4. “缺少 WebView2 运行时”：安装 [WebView2 Runtime](https://go.microsoft.com/fwlink/p/?LinkId=2124703) 后重启。
5. 热键不生效：多半被输入法或其他工具占用，日志里会写 `RegisterHotKey failed`。
6. 页面打不开、白屏：用 `--dev` 启动看控制台；本地页面里的外链会被拦截并交给浏览器，这是预期行为。


