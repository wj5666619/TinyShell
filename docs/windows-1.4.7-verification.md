# Windows 1.4.7 校验

日期：2026-12-07

## 构建

- 命令：`.\build.ps1 -OutDir dist-win-1.4.7`
- 产物：`dist-win-1.4.7\TinyShell.exe`
- 大小：1,301,504 B
- SHA-256：`eae1a9e0d1ec4329a775e3c65c7b14bbe64e9f32dbd1707377d049b7433b70a4`
- FileVersion：`1.4.7.0`

构建无警告。项目仍为 C# / .NET Framework 4.8 + WebView2，单文件 exe。

## 本次改动

### 清单源并行竞速

`UpdateChecker.CheckAsync` 不再按数组逐个等待，而是同时请求所有 `updateUrls`：

- 第一个返回合法清单的源直接采用。
- 全部失败时抛出 `UpdateCheckException`，逐项列出主机/路径与原因。
- 成功返回后，仍在跑的请求会挂接异常观察，避免未处理任务。
- 单源超时仍为 12 秒，但所有源共享这 12 秒，不再出现 3 个源串行等 36 秒。

这解决的是不同网络下 Pages / jsDelivr / raw 快慢不固定：1.4.6 如果第一源卡住，要白等 12 秒；1.4.7 谁先返回用谁。

### 手动更新下载进度

新增 `UpdateProgressForm`，只在手动检查更新且真实开始下载后显示：

- 标题显示正在下载的版本。
- 第二行显示当前动作与来源 `n/m`，切换源时显示「正在切换下载源」。
- 进度条按已下载字节 / 总字节计算；下方显示百分比和 `已下载 / 总大小`。
- 进入 SHA-256 校验时显示「校验中」。
- 使用 Windows 10/11 深色标题栏，和应用深色界面一致。
- 自动后台检查不弹进度窗，避免启动时打断用户。

### 下载器

`UpdateService.DownloadAsync` 新增 `IProgress<DownloadProgress>`：

- 每个源开始前报告 `connecting`，下载中按 64 KB 报告 `download`，校验时报告 `verifying`，完成报告 `done`。
- 单个源失败仍删除该源 `.part`，换下一个，并报告「网络错误 / 连接超时 / 校验失败，切换下一个」。
- 文件大小和 SHA-256 校验逻辑不变。

### 默认配置

`app.json.example` 把 jsDelivr 放到 `updateUrl` 和 `updateUrls` 首位。并行检查下顺序只影响极端同时返回时的取舍，不再决定总等待时间。

## 实测一：坏清单源 + 坏下载源

测试目录：`%TEMP%\tinyshell-progress-test`，独立应用名「小壳进度测试」，避免动到真实用户的 WebView2 数据。

清单配置：

- `updateUrls` 第一项 `http://127.0.0.1:9/latest.json`（不可达），第二项 `http://127.0.0.1:8765/latest.json`（本地限速服务）。
- 更新包 `downloadUrls` 第一项 `http://127.0.0.1:9/TinyShell-1.4.8.exe`，第二项本地服务。

结果：

- 检查更新立即采用本地正常清单，没有等待坏源。
- 下载阶段第一源失败，日志记录 `update download source failed: http://127.0.0.1:9/...: HttpRequestException`，约 2 秒后切到第二源。
- 进度窗实测显示 `25% / 320 KB`、`40% / 512 KB` 和「来源 2/2」。
- 限速 8 KB / 150 ms 下载完 1,301,504 B，日志 `sha256 ok`，弹出「新版本 v1.4.8 已下载并通过 SHA-256 校验」。
- 选择「否」后提示「更新已下载，下次启动时会再次检查」。

## 实测二：线上三源并行检查

配置 `updateUrl` 为 Pages，`updateUrls` 为 Pages / jsDelivr / raw，应用版本 1.4.7。

结果：

- 三个源同时请求，数秒内返回合法清单，日志只记录成功源，没有先等某个源 12 秒超时。
- 返回后没有阻塞启动，首页 6 张卡片正常加载。

## 实测三：深色进度窗

在 Windows 11 上手动触发下载，进度窗标题栏为深色，主体为深色背景、青绿色进度条；文字与数字未出现浅色主题白底白字问题。

## 实测四：1.4.6 → 1.4.7 在线升级

用 1.4.6 原始 exe 创建独立测试目录 `%TEMP%\tinyshell-147-upgrade`，应用名「小壳升级测试」，清单源指向线上 Pages / jsDelivr / raw。

结果：

- 18:41:17 检查更新，Pages 源先返回合法清单，日志 `update check source ok: https://wj5666619.github.io/TinyShell/latest.json`。
- 18:41:25 下载完成，日志 `update downloaded: ...TinyShell-1.4.7.exe, 1301504 bytes, sha256 ok`。
- 弹出「新版本 v1.4.7 已下载并通过 SHA-256 校验」，选择「是」后退出并替换。
- 重启后应用页脚显示 `v1.4.7`，`FileVersion 1.4.7.0`，安装后 exe 1,301,504 B / `eae1a9e0...43b70a4`。
- 原 1.4.6 exe 被保留为 `TinyShell.exe.bak`，1,292,800 B。
- 升级后自动检查再次命中 Pages，日志 `update check: latest is 1.4.7`。

## 已知限制

- 进度窗只在手动检查更新时显示；自动后台检查静默下载，完成后再弹安装确认。
- 服务器不返回 `Content-Length` 时只显示已下载字节数，百分比位置显示「连接中」或「校验中」。
- 进度窗不提供取消按钮；下载最长受 3 分钟 HttpClient 超时限制，单个源失败会自动换源。
- 仍未做 Authenticode 代码签名，首次运行可能触发 SmartScreen。

## 下载校验

- exe：1,301,504 B / `eae1a9e0d1ec4329a775e3c65c7b14bbe64e9f32dbd1707377d049b7433b70a4`
- zip：1,090,040 B / `0b18f8847fe8217fd4607be81c52a310bc8575fb7d7b012177d1d5c6f4c0f5bf`
- jsDelivr 不托管 `.exe`，同内容以 `TinyShell-1.4.7.bin` 镜像；Pages 与 GitHub Release 使用 `.exe`。
