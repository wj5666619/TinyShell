# 打包与发布

## 构建环境

| 依赖 | 说明 |
| --- | --- |
| Windows 10/11 | 只能在 Windows 上构建 |
| .NET SDK 10 | 编译 net48 工程；引用程序集由 NuGet 包提供，不需要装 VS |
| PowerShell 7 | 运行 `build.ps1` |
| WebView2 运行时 | 仅运行时需要；构建不需要 |

## build.ps1 做了什么

1. `dotnet restore`，确保 NuGet 包在本地缓存里。
2. 把 `app/` 压成 `src/TinyShell/webapp.zip`（Deflate 压缩）。
3. 从 NuGet 缓存里取 win-x64 的 `WebView2Loader.dll`，复制到 `src/TinyShell/native/`，供 csproj 作为资源嵌入。
4. `dotnet publish -c Release`：
   - Costura 把 `WebView2.Core`、`WebView2.WinForms`、`Newtonsoft.Json` 压缩织入 exe；
   - 网页包、`tools.json`、`bridge.js`、原生 loader 作为嵌入资源；
   - 剔除 `TinyShell.exe.config`，保持单文件。
5. 把仓库根目录的 `tools.json` 与 `app.json.example` 复制到 `dist/`（后者命名为 `app.json`），输出 `dist/TinyShell.exe` 并打印体积。

```
pwsh -File .\build.ps1                 # 完整打包
pwsh -File .\build.ps1 -SkipPublish    # 只更新内置网页包
```

## 为什么是 .NET Framework 4.8

- Windows 10 1809 之后与 Windows 11 都自带 4.8，用户不需要装任何运行时。
- 自包含的 .NET 10 单文件 exe 是 47 MB 量级，和“小壳”的定位冲突。
- 代价：只能 Windows；没有 ARM64 原生构建；现代 API 需要用兼容层（`Compat.cs` 里补了 `IsExternalInit` 与 `Clamp`）。

## 体积构成（v0.5.0，Release）

| 项 | 大小 |
| --- | --- |
| 最终 exe | 1.15 MB（1,202,176 B） |
| 其中网页包 zip | 约 121 KB |
| 其中 WebView2 托管封装 | 压缩后约 600 KB |
| 其中原生 loader | 约 130 KB |

`tools.json` 不占 exe 主体积（同时也作为兜底打进了资源）；分发时放在 exe 旁边，用户仍可批量维护工具列表，界面里保存的卡片会优先写本机工具库。

如果要继续压：

- 网页包里的示例工具可以删掉，只留首页；
- 不用 Newtonsoft，改成手写的小型 JSON 解析（配置结构很浅，收益约 300 KB）；
- 用 `UPX` 之类再加壳（可能触发杀软误报，不建议）。

## Android APK

Android 0.6 / 0.6.1 单独构建，不参与 Windows 的 `build.ps1`：

```powershell
cd android
.\gradlew.bat assembleRelease
```

要求 JDK 17、Android SDK 35。产物为 `android/app/build/outputs/apk/release/app-release.apk`，0.6.1 约 2.37 MB。Release 签名读取本地 `android/keystore.properties`，该文件和 `android/keystore/` 都不进仓库；详细步骤见 `android/README.md`。

平台版本号各自独立：Windows 0.5.0、Android 0.6.1、macOS/Linux 0.7.0、iOS 0.8.0。所有移动端和桌面端版本都用 **Pre-release**，避免 `releases/latest` 把 Windows 自动更新指向只含 APK / DMG 的版本。带后缀的标签（`v0.6.1-android`、`v0.7.0-desktop`、`v0.8.0-ios`）会被 `release.yml` 跳过，不会生成 Windows exe 资产。

1.0 的统一清单见 [`update-manifest.md`](update-manifest.md)；`latest.json` 用 `platforms.<平台>` 分资产，旧顶层字段保留兼容。

## 代码签名（建议）

未签名的 exe 第一次运行会被 SmartScreen 拦。正式发布建议买 OV/EV 代码签名证书。仓库自带脚本会签名、校验并确认 `Get-AuthenticodeSignature` 为 `Valid`：

```powershell
$env:TINYSHELL_SIGN_PFX = "C:\certs\tinyshell.pfx"
$env:TINYSHELL_SIGN_PASSWORD = "<password>"
.\scripts\sign-windows.ps1 -Exe dist\TinyShell.exe
```

签名后体积不变，但用户体验会好很多。CI 用 `WINDOWS_CERT_PFX_BASE64` 与 `WINDOWS_CERT_PASSWORD` 两个 Secrets；没有证书时跳过签名。证书与 iOS 流程见 [`signing.md`](signing.md)。

## 自动发布（GitHub Actions）

仓库自带多条工作流：

- `.github/workflows/ci.yml`：push / PR 时跑一次完整构建，产物作为 artifact 上传。
- `.github/workflows/desktop.yml`：构建 Tauri 桌面三平台（Windows NSIS、Linux deb/AppImage、macOS DMG）。
- `.github/workflows/ios.yml`：构建 iOS 模拟器包并跑冒烟截图。
- `.github/workflows/ios-release.yml`：手工触发签名 `.ipa`，可选上传 TestFlight；需要 Apple 证书 Secrets。
- `.github/workflows/release.yml`：手工输入 tag 构建并创建 Release，附带 `TinyShell.exe`、`tools.json`、`app.json` 和按本次构建哈希生成的 `latest.json`；配置证书 Secrets 时先做 Authenticode 签名。

发版前可以本地跑一遍：

```powershell
pwsh -File .\build.ps1
Get-FileHash .\dist\TinyShell.exe -Algorithm SHA256
```

## 更新清单托管

任意静态托管都行，例如 Cloudflare Pages / R2 / GitHub Release。`updateUrl` 指向清单，清单里的 `url` 指向 exe；两者都只允许 https（本机调试允许 `http://127.0.0.1` / `localhost`）。

```
https://example.com/tinyshell/latest.json
https://example.com/tinyshell/TinyShell-0.5.0.exe
```

```json
{
  "version": "0.5.0",
  "url": "https://example.com/tinyshell/TinyShell-0.5.0.exe",
  "sha256": "填入 exe 的 64 位 SHA-256",
  "size": 1202176,
  "notes": "WebDAV 配置同步与单页 EXE 导出"
}
```

发版时生成清单：

```powershell
$exe = Get-Item .\dist\TinyShell.exe
$sha = (Get-FileHash $exe.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
@{
  version = '0.5.0'
  url = 'https://example.com/tinyshell/TinyShell-0.5.0.exe'
  sha256 = $sha
  size = $exe.Length
  notes = 'WebDAV 配置同步与单页 EXE 导出'
} | ConvertTo-Json | Set-Content .\dist\latest.json -Encoding utf8
```

上面的旧格式仍兼容。1.0 发版用仓库脚本生成 `schema: 3` 的统一清单：

```powershell
.\scripts\generate-latest.ps1 -Tag v1.0.0 -Version 1.0.0 -Output dist/latest.json
```

把 `latest.json` 的地址填进 `app.json` 的 `updateUrl`，并保持：

```json
{ "updateUrl": "https://example.com/tinyshell/latest.json", "autoUpdate": true }
```

清单与 exe 一起上传，避免版本号和文件不同步。`version` 必须大于当前 exe 的版本，`sha256`、`size` 必须和上传的 exe 完全一致，否则自动更新会拒绝安装。

本机联调可以起一个静态 HTTP 服务，把 `updateUrl` 写成 `http://127.0.0.1:8123/manifest.json`；注意 `--dev` 会跳过更新检查，联调时不要带 `--dev`。

## 发布检查清单

- [ ] `build.ps1` 无报错，`dist\TinyShell.exe` 体积与预期一致，`dist\tools.json`、`dist\app.json` 存在
- [ ] 双击 exe，首页宫格正常加载，工具数与 `tools.json` 一致
- [ ] 顶栏「添加工具」能保存并重绘；重启后卡片仍在，本机工具库写入 `%LOCALAPPDATA%\TinyShell\apps\<name>\tools.json`
- [ ] 卡片右键能编辑、删除；删除后工具库同步；空状态能恢复内置列表
- [ ] 配置 WebDAV 后能保存、立即同步；密码文件是 DPAPI 密文，同步包里没有 Cookie / 绝对图标路径
- [ ] 两台设备新增、修改、删除同一张卡时，墓碑与 `updatedAt` 合并正确；412 不会丢本地配置
- [ ] 在线工具右键「导出为单页 EXE」，生成物能读回标题/网址，旁边有 `.sha256`，文件被改动后宿主拒绝单页模式
- [ ] 页脚「检查更新」能触发检查；未配置 `updateUrl` 时有明确提示
- [ ] 配置更新清单后，自动下载的文件大小与 SHA-256 正确；确认重启后 exe 被替换、`.bak` 存在
- [ ] 点开在线工具能加载页面，点开本地页面能读写 `localStorage`
- [ ] 两个工具标签来回切换不串会话，弹窗能变成新标签
- [ ] 重复双击只唤回窗口，不开第二个进程
- [ ] 关窗、托盘、热键、窗口记忆逐项过一遍
- [ ] `--dev` 下改页面能热重载，开发者工具能打开
- [ ] `README.md` 的体积、截图与版本号同步更新
- [ ] Windows：全新安装首页 14 张卡（4 在线 / 10 本地），旧 6 卡工具库升级后自动补齐并写 `lab-tools-1.6` 标记
- [ ] Windows：8 个实验室入口逐项点开；未安装 Whisper / Syncthing / Ollama 时只显示安装提示，不崩溃
- [ ] Android：`.\gradlew.bat assembleRelease` 无报错，`apksigner verify` 通过，APK 体积与预期一致
- [ ] Android：全新安装后首页 6 张卡，点开草料二维码能加载；长按编辑、添加、删除后重启仍保留
- [ ] Android：打开 A 卡后返回，再开 B 卡；确认 `:tool` 进程重建，B 卡登录态不继承 A 卡
- [ ] Android：同一张卡按 Home 后再从最近任务返回，页面状态仍在；再次从首页点同一张卡直接回到原页面
- [ ] Android：WebDAV 保存密码后 `sync-config.json` 不含明文，断网/401/412 有明确提示
- [ ] Android：APK 覆盖安装版本号递增，签名与上一版一致
- [ ] `CHANGELOG.md` 记录本次变更
- [ ] 打标签、签名（可选）、上传更新清单与 `tools.json`




