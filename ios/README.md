# 小壳 iOS 1.0

SwiftUI + WKWebView 的 iOS 客户端。它复用 `tools.json` 与 WebDAV 同步协议，工具卡片和 Android / 桌面保持一致；不共享 Cookie 和登录态。

## 当前状态

- 源码、XcodeGen 工程描述、GitHub Actions 模拟器构建已落地。
- 6 张内置工具图标已打进 `WebApp/assets/tool-icons/`；`v0.8.0-ios` 模拟器资产已更新为带图标的新构建，校验见 [`docs/ios-0.8.0-verification.md`](../docs/ios-0.8.0-verification.md)。
- 1.0 源码保留 VisionKit 扫码页（`Views/ToolScannerSheet.swift`）与 `tinyshell.tool` 二维码导入/更新，并新增 `tinyshell` URL Scheme 与 `HomeView.handleOpenURL`；本机没有 macOS / Xcode，未重新出包。
- CI 会构建 `TinyShell.app`、在 iPhone 模拟器安装并启动，输出截图。
- 未申请 Apple Developer 签名，因此还没有 `.ipa`、TestFlight 或 App Store 包；`.github/workflows/ios-release.yml` 已写好，补齐证书与描述文件后可出 IPA 并上传 TestFlight。
- 真机安装必须用你自己的 Apple Developer Team 重新签名。

## 本地构建

需要 macOS、Xcode 16+ 和 XcodeGen：

```bash
brew install xcodegen
cd ios
xcodegen generate --spec project.yml
open TinyShell.xcodeproj
```

模拟器直接运行 `TinyShell` scheme 即可。命令行构建：

```bash
xcodebuild \
  -project TinyShell.xcodeproj \
  -scheme TinyShell \
  -configuration Debug \
  -sdk iphonesimulator \
  -destination 'generic/platform=iOS Simulator' \
  -derivedDataPath build \
  CODE_SIGNING_ALLOWED=NO build
```

## TestFlight / 上架

1. 在 Xcode 的 Signing & Capabilities 里选择自己的 Team，Bundle ID 改成自己拥有的 `com.<你的域名>.tinyshell`。
2. 在 App Store Connect 建应用，填写隐私说明和审核备注；备注可直接用 [`docs/ios-review.md`](../docs/ios-review.md)。
3. Archive 后上传 App Store Connect，先走 TestFlight。
4. 如果使用 GitHub Actions 出 `.ipa`，按 [`docs/signing.md`](../docs/signing.md) 配置 `IOS_CERT_P12_BASE64`、`IOS_CERT_PASSWORD`、`IOS_PROFILE_BASE64`、`IOS_PROFILE_NAME`、`IOS_TEAM_ID`，以及可选的 `APPLE_ID`、`APP_SPECIFIC_PASSWORD`；当前仓库没有这些秘密，CI 只出未签名模拟器包。

## 功能与边界

- 卡片工作台：单列卡片、搜索、长按编辑/删除、添加工具。
- 在线工具只接受 `https`；本地页面读取应用内置 `WebApp/tools/...`。
- 每张卡片优先显示 `icon`：`assets/...` 从应用内置 `WebApp/` 读取，其他地址按 URL 加载；没有 `icon` 时尝试 apple-touch-icon、favicon 和 Google favicon 服务，失败回退首字母色块。
- WebDAV 同步：`GET` / `PUT`、`If-Match`、412 重试、按 id + `updatedAt` 合并、30 天墓碑。
- 密码写入 iOS Keychain，不进入 `tools.json` 或 UserDefaults。
- 不导出 EXE，不执行任意脚本，不同步 Cookie、缓存、窗口状态。
- 1.0 仍使用应用级 WKWebView 数据存储，不承诺每张卡独立 Cookie 仓；后续再评估 `WKWebsiteDataStore` 隔离。
- 应用本身不收集数据；访问的第三方网页工具由各站点处理自己的数据。

## 目录

```text
ios/
├── project.yml                 # XcodeGen 工程描述
├── TinyShell/                  # SwiftUI、卡片、编辑器、WebView
│   ├── Services/               # WebDAV、Keychain、图标
│   └── Views/
└── Resources/
    ├── Assets.xcassets/        # AppIcon / AccentColor
    ├── WebApp/tools/           # 内置便签、番茄钟
    ├── tools.json              # 首次启动种子
    └── PrivacyInfo.xcprivacy
```

