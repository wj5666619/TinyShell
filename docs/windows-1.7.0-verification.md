# Windows 1.7.0 校验

日期：2026-12-08  
环境：Windows 10/11，WebView2 158.0.4370.61，.NET SDK 10（仅构建）  
构建：`build.ps1 -OutDir dist`

## 构建

- `dotnet build src/TinyShell/TinyShell.csproj -c Release`：0 警告 0 错误。
- 发布 exe：5,370,880 B，SHA-256 `15ee36d1497d7ef0bcf3fee6154216522d898106586dd491c4d852ab61d41b72`。
- 发布目录：`dist\TinyShell.exe`、`dist\app.json`、`dist\tools.json`。
- 最终启动日志：`TinyShell 1.7.0 / app=小壳 / dev=False`。
- 首页截图：`docs/windows-1.7.0.png`（1040×670，14 张卡，页脚 `v1.7.0`）。

## 便携模式

在 `tmp-final\portable.flag` 下启动：

```
embedded web root: D:\myq\TinyShell\tmp-final\data\web\97d71a80f9fa
tools loaded: 14 个，来源 (内置)
webview environment ready: D:\myq\TinyShell\tmp-final\data\apps\小壳\webview
```

数据根按预期落在 `tmp-final\data`，没有写入 `%LOCALAPPDATA%\TinyShell`。

## 工作区

用首页 CDP 调用：

- `api.openTool('notes')` 后 `api.saveWorkspace('测试工作区')`：返回 `count=1`，id `ws-261208192320-9297`，写入 `workspaces.json`。
- `api.openWorkspace('ws-261208192320-9297')`：返回 `opened=1/skipped=0`，日志 `workspace opened: 测试工作区 / 1 tabs`。

## 文件交接

测试页 `app/tools/uploadtest/index.html` 含 `input[type=file]`。第二个实例执行：

```
TinyShell.exe --open uploadtest --open-file sample.txt
```

首个实例日志：

```
ipc open-file: ...\sample.txt
pending file for uploadtest: ...\sample.txt
tab open: uploadtest -> file:///.../uploadtest/index.html
file handoff: tool-uploadtest <- ...\sample.txt filled=True
```

说明 CDP 已把文件填入上传框；未做真实鼠标从资源管理器拖出的桌面级录制。

## 工具包与图标

测试包 `pkg-icon.tinytools` 内含 `package.json` 与 `icons/test.png`。用反射调用 `ToolPackageService.Import` 后：

- 工具 id `testicon`，名称「带图标卡片」。
- `icon` 为 `toolpackages/package-b762e8d2/icons/test.png`（相对 `tools.json` 所在目录）。
- 复制后的图标 7,573 B，`ResolveIconPath` 可从 `data\apps\小壳` 解析。

URL 订阅另用 `http://127.0.0.1:8765/test.tinytools` 验证：工具数 14→15，`toolpackages.json` 记录来源、`lastSyncAt`、`lastCount`。

## 备份 / 恢复

反射调用 `BackupService.Create` 生成 `test-backup.tinyshell-backup.zip`：

- 2,569 B，5 个文件。
- 内含 `manifest.json`、`intro.json`、`toolpackages.json`、`tools.json`、`ui.json`、`workspaces.json`。
- `Restore` 到空目录恢复 5 文件、0 skipped。

## 剪贴板

`Set-Clipboard` 写入 `https://example.com/tinyshell-clipboard-test`，约 3 秒后 `ui.json` 出现：

```json
{ "clipboardCapture": true, "lastClipboardUrl": "https://example.com/tinyshell-clipboard-test" }
```

1.2 秒轮询生效。

## 多账号

`api.openTool('notes','p-test')`：

```
profile ready: p-test
tab open: tool-notes-p-test
```

与默认 `notes` 档案并存，Cookie / 缓存目录独立。

## 离线收藏

`api.saveOffline()`：

- 返回 `title="Example Domain"`、`bytes=3054`、`tools=16`。
- 生成 `data\web\...\offline\offline-Example-Domain-12081925\index.html`。
- 新增本地卡片，工具数 15→16。

## IPC / 打开方式

- `TinyShell.exe --open notes --open-file sample.txt`：第二个实例 `notified running instance`，首个实例 `ipc open-file` 并打开 `notes`。
- `api.registerOpenWith('notes','tinyshelltest')` 返回 `{"extensions":1}`。
- `reg query` 验证 `HKCU\Software\Classes\TinyShell.notes\shell\open\command` 为 `"exe" --open "notes" --open-file "%1"`；`.tinyshelltest\OpenWithProgids` 值为 `TinyShell.notes`。

## 单页 EXE

命令：

```powershell
TinyShell.exe pack https://example.com --out example-single.exe --title 示例单页 `
  --width 900 --height 640 --icon app\assets\tool-icons\notes.png `
  --splash app\assets\intro-poster.jpg --topmost --download-dir ... --force
```

结果：

- 6,426,794 B，SHA-256 `36e20ab506b147e5b443a3c7e04993ca053315e95191cf1f6e5ae0887f6bfdf0`。
- 启动标题「示例单页」，窗口 `916×679`，`topmost=True`，页面正常显示 example.com。
- 启动图是独立 TopMost Form，`PrintWindow` 抓主窗只得到黑底，未从整桌确认启动图视觉。

## 未完成

- 真实鼠标拖拽文件到首页卡片/工具页。
- 原生保存/打开对话框逐项手点（备份、工具包导出、单页导出选项面板）。
- 原生 `prompt` 的键盘输入值稳定性。
- 工具包 `copyIds` 与 `ReloadHomePage` 尚未接入。
- GitHub Release 资产与网站发布需另行上传；本机没有 `git` 命令。
