# iOS 0.8.0 模拟器构建校验

日期：2026-12-06  
源码提交：`14d182a`（`fix(ios): load bundled tool icons from WebApp`）  
CI：`.github/workflows/ios.yml`，run `47651833912` 成功

## 产物

| 文件 | 大小 | SHA-256 |
| --- | --- | --- |
| `TinyShell-0.8.0-ios-simulator.zip` | 2,879,445 B | `d279d2bd279527980f9da9648847a9ae72b78830f358878080b16a08f0ad82bc` |
| `ios-smoke.png` | 378,707 B | `bc37751a83a7d0f8b4426acf9df0459e5da345e504676bfee8edc68f57ecf615` |
| `SHA256SUMS-0.8.0-ios.txt` | 105 B | `367629630060d99d3a187107f0420bf2f098cfdb475d3484d71fe6db0d5008c6` |

Release：[`v0.8.0-ios`](https://github.com/wj5666619/TinyShell/releases/tag/v0.8.0-ios)（release id `471013644`）。2026-12-06 已用新构建替换旧资产，资产 digest 与本地文件一致。

## 应用包内容

- `TinyShell.app/Info.plist`：`CFBundleShortVersionString 0.8.0`、`CFBundleVersion 800`、`MinimumOSVersion 16.0`、`com.wj5666619.tinyshell`。
- `TinyShell.app/tools.json` 的 6 个内置工具全部带 `icon: assets/tool-icons/<id>.png`。
- `TinyShell.app/WebApp/assets/tool-icons/` 内 6 张 PNG 与仓库 `assets/tool-icons/` 源文件 SHA-256 全部一致：
  - `caoliao.png` 10,585 B
  - `tinypng.png` 10,547 B
  - `excalidraw.png` 10,346 B
  - `photopea.png` 7,620 B
  - `notes.png` 7,573 B
  - `timer.png` 10,725 B
- `ToolIconLoader.bundledIcon` 从 `Bundle.main.resourceURL/WebApp/` 读取相对 `assets/` 路径；只接受不带 `..` 的 `assets/` 路径，读取失败时回退原有 favicon / 字母逻辑。

## 截图

`docs/ios-0.8.png`，1206×2622，iOS 模拟器首页。实际显示 6 张彩色卡片图标：Excalidraw、Photopea、TinyPNG、便签、番茄钟、草料二维码，页脚 `v0.8.0`。

## 范围说明

这是 **iOS Simulator 构建**，不是 `.ipa`，不能直接安装到真机；没有 Apple 开发者签名，也没有经过 App Store 分发校验。真机图标与 WKWebView 行为仍需在有签名证书的环境复核。


## 真机 IPA / TestFlight

仓库已增加 .github/workflows/ios-release.yml，按 [signing.md](signing.md) 配置证书、描述文件和 Team ID 后，可手工触发 xcodebuild archive、导出 TinyShell.ipa 并可选上传 TestFlight。当前仓库没有这些 Secrets，所以仍然没有可安装的 .ipa。
