# 签名与安装包

这一页把 Windows Authenticode 和 iOS `.ipa` / TestFlight 的发布工程写清楚。仓库当前**没有**代码签名证书、Apple Developer 证书或描述文件，所以现有 `v1.4.8` 的 exe 仍是未签名包，iOS 仍只有模拟器构建。没有证书时，流水线会明确失败或跳过，不会生成假的“已签名”产物。

## Windows Authenticode

需要一张带私钥的代码签名证书（OV / EV 均可），导出为 `.pfx`。

本地：

```powershell
$env:TINYSHELL_SIGN_PFX = 'C:\certs\tinyshell.pfx'
$env:TINYSHELL_SIGN_PASSWORD = '你的密码'
.\scripts\sign-windows.ps1 -Exe dist\TinyShell.exe
```

脚本会：

1. 调用 `signtool sign /fd SHA256 /tr https://timestamp.digicert.com /td SHA256`；
2. `signtool verify /pa /v`；
3. 用 `Get-AuthenticodeSignature` 确认状态是 `Valid`；
4. 任何一步失败就抛错，不继续打包。

没有设置 `TINYSHELL_SIGN_PFX` 时脚本退出码为 `2`，CI 会跳过签名，普通 `build.ps1` 不受影响。

GitHub Actions 的 `release.yml` 增加了可选签名步骤，仓库 Secrets：

| Secret | 内容 |
| --- | --- |
| `WINDOWS_CERT_PFX_BASE64` | `.pfx` 的 Base64；`[Convert]::ToBase64String([IO.File]::ReadAllBytes('cert.pfx'))` |
| `WINDOWS_CERT_PASSWORD` | `.pfx` 密码 |

签名发生在 `build.ps1` 之后、生成 `latest.json` 与 SHA-256 之前，所以清单里的哈希对应的是已签名 exe。签名后仍需在干净机器上复测 SmartScreen；证书信誉需要时间积累，OV 证书刚签发时仍可能提示。

## iOS `.ipa` / TestFlight

iOS 安装包必须由 Apple Developer 证书签名。当前 `ios/` 只有 XcodeGen 工程与模拟器构建，没有：

- Apple Distribution 证书（`.p12`）
- 对应 Bundle ID 的 App Store 描述文件（`.mobileprovision`）
- Apple Team ID
- App Store Connect 应用记录

补齐后有两种方式。

### 本地 Xcode

1. `cd ios && xcodegen generate --spec project.yml`
2. 在 Xcode 的 Signing & Capabilities 选自己的 Team，Bundle ID 改成自己拥有的 ID（同时改 `project.yml`、`ExportOptions.plist` 和描述文件）。
3. Archive → Distribute App → App Store Connect → Upload。
4. 在 App Store Connect 的 TestFlight 里加测试员。

### GitHub Actions

`.github/workflows/ios-release.yml` 是手工触发的 `macOS 15` 工作流，产物为 `TinyShell.ipa`，可选上传 TestFlight。需要的 Secrets：

| Secret | 内容 |
| --- | --- |
| `IOS_CERT_P12_BASE64` | Apple Distribution `.p12` 的 Base64 |
| `IOS_CERT_PASSWORD` | `.p12` 密码 |
| `IOS_PROFILE_BASE64` | `.mobileprovision` 的 Base64 |
| `IOS_PROFILE_NAME` | 描述文件在 Xcode 里的名称 |
| `IOS_TEAM_ID` | 10 位 Team ID |
| `APPLE_ID` | App Store Connect 登录邮箱 |
| `APP_SPECIFIC_PASSWORD` | App Store Connect App 专用密码 |

工作流会导入证书到临时 keychain、安装描述文件、`xcodebuild archive`、`-exportArchive` 出 IPA；`upload_testflight=true` 时用 `xcrun altool --upload-app` 上传。缺任一证书秘密会在“检查签名秘密”步骤失败。

## 目前能承诺的

- Windows：未签名 1.5.0 exe 仍可运行；签名脚本和 CI 步骤已就绪，等证书。
- iOS：0.8 模拟器构建可用；`.ipa` / TestFlight 流水线已就绪，等 Apple 证书与描述文件。
- Android：release APK 已有自己的 keystore，证书 SHA-256 `75d0...dc87`，可直接覆盖升级。
- macOS / Linux：Tauri 包由 `desktop.yml` 构建；macOS 公证（notarization）与 Windows 一样需要 Apple Developer ID 证书，当前未做。
