# Windows 1.5.1 验证记录

日期：2026-12-07
版本：Windows 1.5.1
类型：Bug 修复版

## 问题

启动 1.5.0 时弹窗：

```text
网页内核启动失败：
请求的资源在使用中。(异常来自 HRESULT:0x800700AA)
```

窗口停在空白工作台，只有错误弹窗。

## 原因

WebView2 的自定义数据目录（`%LOCALAPPDATA%\TinyShell\apps\<应用名>\webview`）同一时间只能被一个浏览器进程占用。

自动更新或手动快速重启时，旧 TinyShell 主进程退出后，`msedgewebview2.exe` 子进程还会短暂存活并持有该目录。新进程已经拿到单实例锁，但创建 `CoreWebView2Controller` 时仍会撞上 `0x800700AA`。原代码只在创建环境时尝试一次，直接把这个异常当成致命错误弹窗。

## 修复

1. `ShellWindow.StartAsync`：WebView2 环境创建遇到 `0x800700AA` 时，每 1.5 秒重试，最多 6 次。
2. `ShellWindow.EnsureCoreAsync`：创建每个 profile 的 controller 时同样重试，最多 8 次；非占用类错误仍按原逻辑回退默认 profile。
3. `UpdateService` 的更新助手：等待旧进程退出后，再等 5 秒才启动新版，给 WebView2 子进程留出退出时间。
4. 重试仍失败时，弹窗改成可操作提示：从托盘打开已有实例，或结束任务管理器里的 `TinyShell.exe` 后重试。
5. 版本号：`1.5.1`，UA `TinyShell/1.5.1`，首页页脚 `v1.5.1`。

## 实测

- 启动 1.5.1 正常，首页 6 张卡片、4 个在线状态点、页脚 `v1.5.1`。
- 运行第一个实例后再启动第二个：第二个进程通知首个实例显示窗口后立即退出，单实例正常。
- 故意独占 `webview\EBWebView\lockfile` 模拟目录占用：
  - 第 1、2、3 次创建 `home` profile 均报 `0x800700AA`；
  - 占用释放后第 4 次自动成功，日志 `profile ready: home`；
  - 无需手动结束进程，应用正常进入首页。
- 关闭窗口后 0.4 秒内立即重开，1.5.1 正常启动，无空白弹窗。
- 正常关闭窗口后进程退出，无残留 `TinyShell.exe`。

测试日志片段：

```text
webview environment ready: ...\webview
profile home busy (1/8), retrying: 请求的资源在使用中。(0x800700AA)
profile home busy (2/8), retrying: 请求的资源在使用中。(0x800700AA)
profile home busy (3/8), retrying: 请求的资源在使用中。(0x800700AA)
profile ready: home
```

## 产物

- exe：`dist-151/TinyShell-1.5.1.exe`，1,361,920 B
- SHA-256：`a11f25b919d054ba4a948e406877a7a09eb38c04c2eeca71924b5e87c614bd56`
- zip：`dist-151/TinyShell-1.5.1.zip`，1,130,576 B
- SHA-256：`903969ea6dbceea37a2bc222324298e482a8afdd82771ab8119a6d196c36297a`
- 截图：`docs/windows-1.5.1.png`

## 边界

- 未做 Authenticode 签名，首次运行仍可能触发 SmartScreen。
- 只测 Windows 10/11 + WebView2 158；其他运行时版本未逐一回归。
- 占用重试用例是独占 `lockfile` 模拟，不是实际等待真实 `msedgewebview2.exe` 退出；后者的快速重开路径已单独实测。
