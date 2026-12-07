# Windows 1.4.6 校验

Windows 1.4.6 只改更新器：清单里的 `downloadUrls` 真正参与下载，单个下载源失败后自动换下一个。界面、工具卡片和本地数据格式不变。

## 构建

| 项目 | 值 |
| --- | --- |
| 产物 | `dist-win-1.4.6/TinyShell.exe` |
| FileVersion | `1.4.6.0` |
| 大小 | 1,292,800 B |
| SHA-256 | `a538274c98611639d3ad6c4733476ce06b3fbf3e45c6b5020970b80e4e5a1793` |
| Release | `v1.4.6`，release id `472081114` |

同一份 exe 复制为 `docs/downloads/TinyShell-1.4.6.exe` 与 `TinyShell-1.4.6.bin`。jsDelivr 对 `.exe` 扩展名返回 403，`.bin` 内容完全相同，供自更新下载；用户手动下载仍走 `.exe`。

## 代码改动

- `UpdateChecker.UpdateInfo` 增加 `IReadOnlyList<string> DownloadUrls`。
- `CheckOneAsync` 优先读平台条目的 `downloadUrls`，没有时回退顶层；逐项校验协议并去重，主 `url` 仍会补进列表。
- `UpdateService.DownloadAsync` 遍历地址，每个地址单独调用 `DownloadOneAsync`。
- 每个源失败后删除该源的 `.part`，记录「host:port/path：原因」，再试下一个。
- 全部失败抛 `UpdateDownloadException`；`ShellWindow` 把它和「检查更新失败」分开提示，托盘气泡改为「更新失败」。
- 下载成功必须同时通过文件大小与 SHA-256 校验，才允许替换旧 exe。

## 本地回退测试

测试清单把版本写成 1.4.7，`downloadUrls` 第一条指向不可达的 `http://127.0.0.1:9`，第二条指向本地 HTTP 服务：

- 程序发现 1.4.7 后开始下载。
- 日志：`update download source failed: http://127.0.0.1:9/TinyShell-1.4.7.exe: HttpRequestException: 发送请求时出错。`
- 日志：`update downloaded: …\updates\TinyShell-1.4.7.exe, 1292800 bytes, sha256 ok`
- 日志：`update download succeeded after 1 failures: http://127.0.0.1:8765/TinyShell-1.4.7.exe`
- 弹窗：`新版本 v1.4.7 已下载并通过 SHA-256 校验。` 选择「否」后提示下次启动再检查。

这一步只验证下载与校验，不替换当前 exe。

## 1.4.5 → 1.4.6 在线升级

测试目录只放 1.4.5 的 exe、`app.json`、`tools.json`，更新配置指向线上 Pages 清单：

- 检查更新时 Pages 清单 12 秒超时，日志记录 `update check source failed ... TaskCanceledException`，随后 jsDelivr 清单返回 1.4.6。
- 下载更新包期间 `.part` 从 0 增长到完整大小；完成后日志 `update downloaded ... 1292800 bytes, sha256 ok`。
- 弹出 `新版本 v1.4.6 已下载并通过 SHA-256 校验`，选择「是」。
- 隐藏助手等待主进程退出后替换 exe，日志 `2026-12-07T17:58:33 updated ...\TinyShell.exe`。
- 自动重启后页脚显示 `v1.4.6`，6 张卡片和标签恢复正常。
- 替换后的文件为 1,292,800 B，SHA-256 与 Release 资产一致。

## 已知限制

- 更新下载没有进度条；大文件或慢速镜像下载时，页脚只显示「下载中...」。
- 三个检查源里 Pages 排第一时，若 Pages 不可达会先等约 12 秒再切 jsDelivr。
- jsDelivr 首次拉取新文件可能较慢；本次 1.29 MB 实际下载约 70 秒，仍在 3 分钟超时以内。
- `ghfast.top` 本次对 1.4.6 exe 返回 1,293,312 B，SHA-256 与 Release 不一致，因此没有列入 Windows 下载源。客户端遇到这种内容会拒绝覆盖。
