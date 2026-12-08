# Windows 1.8.0 校验

日期：2026-12-08  
环境：Windows 10/11，WebView2 158.0.4370.61，.NET SDK 10（仅构建）  
构建：`build.ps1 -OutDir dist`

## 构建

- `dotnet build src/TinyShell/TinyShell.csproj -c Release`：0 警告 0 错误。
- 发布 exe：5,390,336 B，SHA-256 `f8ccfd397fab96c2a2648a9e080448dc511bc0fa0d638d1f68dabde1a55a27d4`。
- 发布目录：`dist\TinyShell.exe`、`dist\app.json`、`dist\tools.json`。
- 版本：`TinyShell.csproj` 的 `Version/FileVersion` 为 `1.8.0`，首页页脚 `v1.8.0`，UA 同步为 `TinyShell/1.8.0`。
- 首页截图：`docs/windows-1.8.0.png`（1056×759，14 张卡、`效率` 分组导航、页脚 `v1.8.0`）。

## 分组、收藏与最近使用

用首页 CDP 调用：

- `setToolGroup('notes','效率')`：返回 14 个工具，`notes.group=效率`，`tools.json` 写入 `group`。
- 首页左侧出现 `GROUPS / 效率 2`；点击后 `state.filter=group:效率`，只显示便签 1 张卡。
- `openTool('notes')` 后 `getFeatureState().recent` 为 `['notes']`；再开番茄钟后为 `['timer','notes']`，写入 `ui.json`。
- 首页 `收藏 0 / 最近使用 2` 计数与卡片筛选一致。

## 双工具并排

- `openTool('notes')` 后调用 `openTool('timer', null, true)`，`getFeatureState().activeTool=notes`，CDP 同时看到便签、番茄钟两个页面。
- 实拍 `docs/windows-1.8.0-split.png`：两个 WebView2 左右各半，中间 8px 缝隙，标签栏同时显示便签与番茄钟。
- 关闭工具后回到单页，`_splitTab` 清空，首页标签恢复正常。

## 独立新窗口

- `openDetached('notes')` 后窗口标题「便签 · 独立窗口」，独立 WebView2 加载本地便签页；枚举窗口同时存在主窗口与独立窗口。
- 实拍 `docs/windows-1.8.0-detached.png`（1120×760）。
- 独立窗口使用工具原 profile，登录态与主窗口共享；未接统一下载列表，作为已知边界。

## 统一下载中心与文件拖出

- 首页创建 Blob 下载 `tiny-shell-download-test.txt`，宿主将文件写到 `data\apps\小壳\downloads`，内容 21 B。
- 下载中心显示「已完成」「21 B / 21 B」「网页 · blob:...」，列头改为自绘深色表头，无原生白底。
- `openDownloadCenter()` 返回成功，窗口标题「下载中心 · 小壳」；`docs/windows-1.8.0-downloads.png`。
- `ItemDrag` 使用 `DataFormats.FileDrop`，条目可拖出；真实鼠标拖到资源管理器的桌面级操作未录屏。

## 页脚

- 新增「下载」按钮后，在 1056px 宽窗口下页脚 `scrollWidth` 不超过 `clientWidth`，为单行省略布局；`启动动画 / 配置同步 / 下载 / 更多 / v1.8.0 · 本机工具库 · 检查更新` 全部可见。

## 已知边界

- 独立窗口下载不进下载中心。
- 分屏固定左右两页，不持久化，不支持上下分屏或三页。
- 下载中心条目拖出、原生标题栏深色化未做桌面级验收。
