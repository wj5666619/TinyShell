# Windows 1.4.8 校验

日期：2026-12-07

## 构建

- 命令：`.\build.ps1 -OutDir dist-win-1.4.8`
- 产物：`dist-win-1.4.8\TinyShell.exe`
- 大小：1,302,016 B
- SHA-256：`cd91f4d588713e429d7219e351fe14d7871eea2e277612927b12b69843ef6fe2`
- FileVersion：`1.4.8.0`

## 修复内容

1.4.7 并行检查的第一个合法清单会直接采用。但 jsDelivr 的 `@main` 分支缓存可能仍返回 1.4.5 或上一版清单；如果它先返回，客户端会把旧版本当成最新并结束检查。

1.4.8 在 `UpdateChecker.CheckAsync` 中新增 `localVersion` 参数：

- 清单版本低于当前版本时，记录 `update check source stale`，继续等待其它源。
- 版本相同或更高时，仍按“先返回先用”处理。
- `ShellWindow` 手动检查与自动检查都传入 `Program.VersionText()`。
- 全部源都低于当前版本时，仍抛 `UpdateCheckException`，逐项列出原因。

## 实测：过期源先返回

本地服务 `127.0.0.1:8765`：

- `stale.json`：版本 1.4.7，立即返回。
- `good.json`：版本 1.4.8，延迟 900 ms 返回。
- 测试应用运行 1.4.8，`updateUrls` 依次为 stale 与 good。

结果：

- 日志先出现 `update check source stale: http://127.0.0.1:8765/stale.json: 1.4.7 < 1.4.8`。
- 随后出现 `update check source ok: http://127.0.0.1:8765/good.json`。
- 界面显示「当前已是最新版本 v1.4.8」，没有被 1.4.7 的过期源截断。

## 线上 CDN 现象

1.4.7 发布后，`jsDelivr @main/latest.json` 仍返回 1.4.5，多次 purge 后依旧；`raw.githubusercontent.com` 与 Pages 已返回 1.4.7。1.4.8 的过滤逻辑就是针对这种情况。

## 已知限制

- jsDelivr 分支缓存未刷新时，下载地址仍可能指向旧文件；1.4.8 只保证检查阶段不会被旧版本截断。
- 1.4.7 本身没有该过滤逻辑；已安装 1.4.7 的用户如果遇到 CDN 旧缓存，建议手动下载 1.4.8 覆盖一次。
- 进度窗只在手动检查更新时显示；自动后台检查静默下载。
- 仍未做 Authenticode 代码签名，首次运行可能触发 SmartScreen。

## 下载校验

- exe：1,302,016 B / `cd91f4d588713e429d7219e351fe14d7871eea2e277612927b12b69843ef6fe2`
- zip：1,090,324 B / `8b287d49a0528387a0f2243cf777fa1c78f105f3fcea993f6dfac40716c1803b`
- jsDelivr 不托管 `.exe`，同内容以 `TinyShell-1.4.8.bin` 镜像；Pages 与 GitHub Release 使用 `.exe`。
