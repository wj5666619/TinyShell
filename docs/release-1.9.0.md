# TinyShell 1.9.0 / Android 0.9.0

## 亮点

- **一键建卡**：只填网页地址，自动抓取标题、说明、图标和主题色；网络失败时保留域名和 favicon 回退。
- **权限与隐私**：摄像头、麦克风、剪贴板、通知、定位、传感器和其他权限统一设为询问 / 允许 / 拒绝，WebView2 请求时按策略处理。
- **手机扫码**：桌面在线卡片右键生成 `tinyshell.tool` 二维码；Android 0.9.0 顶部「扫」直接导入或更新同一张卡；iOS 0.9 源码已接入 VisionKit 扫码。

## 下载

| 平台 | 文件 | 大小 | SHA-256 |
| --- | --- | --- | --- |
| Windows | `TinyShell-1.9.0.exe` | 5,405,696 B | `593fef494646991bdd25ddf059cf5ed9486b387d9cf95351b3c79518082145ce` |
| Windows | `TinyShell-1.9.0.zip` | 5,105,241 B | `682C99AC34ACB150D896E2C297AEA7C8755A507DD68F6401055BF5BF1832F6F5` |
| Android | `TinyShell-0.9.0.apk` | 3,015,528 B | `b61f5cdb4b411376c64c48505a4803b72e89ce4c846ee286c1916bb951429f3e` |

Windows 首次运行可能出现 SmartScreen，当前没有 Authenticode 签名；请核对 SHA-256。Android 需要 Android 9 及以上。

## 验证

- [Windows 1.9.0 验证](windows-1.9.0-verification.md)
- [Android 0.9.0 验证](android-0.9.0-verification.md)

## 已知边界

- 权限策略是全局的，不能按工具单独设置。
- iOS 0.9 只有源码，未出 `.ipa`；扫码页需在 macOS / Xcode 中编译验证。
- Android 扫码已在模拟器验证入口和权限路径，真实二维码拍照导入需真机补测。
- Android 仍最多保留 3 个工具页；macOS / Linux 由 Tauri 0.7.4 单独维护。
