# 常见问题

## 双击没有反应，或提示缺少 WebView2

小壳依赖 Microsoft Edge WebView2 Runtime。Windows 11 通常自带；Windows 10 如果没有，去 [WebView2 运行时下载页](https://developer.microsoft.com/microsoft-edge/webview2/)安装 Evergreen Runtime，再重新打开。

如果仍然没有窗口，查看：

```text
%LOCALAPPDATA%\TinyShell\apps\<appId>\logs\tiny-shell.log
```

`<appId>` 是按应用名生成的目录，每台机器可能不同。

## 首次运行被 SmartScreen 拦截

当前 exe 没有 Authenticode 代码签名，Windows 会显示“未知发布者”。可以点“更多信息”后核对 SHA-256，再决定是否运行：

```powershell
Get-FileHash .\TinyShell.exe -Algorithm SHA256
```

正式解决需要代码签名证书，不是应用内能绕过的。

## 为什么体积只有 1.15 MB

exe 里只打包了外壳和内置网页，真正的网页工具由 WebView2 在线加载。它不是把每个网站各打一个 Electron 副本，所以体积小，但首次打开网页仍取决于网络和目标站点。

## 工具页空白、打不开或一直转圈

先确认这个网站在普通浏览器里能打开。部分站点会拦截 WebView2、要求登录、限制地区，或依赖浏览器插件。可以：

1. 在卡片右键选择“编辑卡片”，确认 URL 没写错
2. 用托盘菜单“重新加载工具列表”
3. 换一个网络或代理后再试
4. 仍然不行时，在普通浏览器打开该站点，确认不是站点自身故障

## 「检查更新」提示还没有配置更新地址

在 exe 旁边放 `app.json`，至少写：

```json
{
  "updateUrl": "https://github.com/wj5666619/TinyShell/releases/latest/download/latest.json",
  "autoUpdate": true
}
```

Release 包里的 `app.json` 已经指向这个地址。没有 `app.json` 时，应用仍能正常使用，只是不会检查更新。

## 自动更新下载失败

检查清单里的 `size` 和 `sha256` 是否与新 exe 完全一致；`sha256` 必须是 64 位十六进制。更新地址只允许 `https`，本机调试才允许 `http://127.0.0.1` 或 `http://localhost`。

下载缓存和助手日志在：

```text
%LOCALAPPDATA%\TinyShell\apps\<appId>\updates\
```

## 更新时提示无法替换 exe

自动替换要求 exe 所在目录可写。放在 `C:\Program Files` 等受保护目录时，会退回“打开下载页”的提示；把整个目录移到 `D:\Apps\TinyShell` 这类用户可写位置即可。

## 卡片和工具数据存在哪里

用户工具库、每个工具的 WebView2 数据、日志和更新缓存都在：

```text
%LOCALAPPDATA%\TinyShell\apps\<appId>\
```

`tools.json` 只决定卡片列表，不会清除网页自己的登录数据。删除某张卡片也不会删除该站点的 profile。

## 改坏了 tools.json，应用打不开

用户工具库损坏时，启动会记录日志并回退到内置 14 张卡片。想彻底恢复：

1. 关闭小壳
2. 备份后删除 `%LOCALAPPDATA%\TinyShell\apps\<appId>\tools.json`
3. 重新启动

如果是用 `--tools` 指定的文件损坏，应用会直接报错，不会静默回退。

## 本地工具页为什么加不进去

本地页面必须放在网页根目录内，路径写成相对路径，例如 `tools/notes/index.html`，并且文件必须真实存在。不能填 `C:\...` 绝对路径，也不能跳出网页目录。

## 怎么完全卸载

1. 退出小壳，确认托盘里也没有残留
2. 删除 exe 所在目录
3. 删除 `%LOCALAPPDATA%\TinyShell`
4. 如果开启过开机启动，在任务管理器“启动”页删除小壳条目；如果创建过桌面快捷方式，一并删除

## 可以离线用吗

外壳可以启动，但在线工具仍然是网页；没有网络时只有本地工具页可用。内置的便签和番茄钟是本地页面。

## 支持哪些 Windows 版本

Windows 10/11 x64。构建需要 .NET SDK 10；运行只需要 .NET Framework 4.8 和 WebView2 Runtime。

