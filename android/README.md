# 小壳 Android 0.6.2

Kotlin + 原生 View + WebView 的 Android 客户端。首页是卡片工作台，点开是工具网页，配置通过 WebDAV 与 Windows 版同步。

## 环境

- JDK 17
- Android SDK 35（platform 35、build-tools 35.0.0）
- Gradle 8.9（仓库带 Wrapper，默认使用腾讯镜像下载发行包）

`local.properties` 只写本机 SDK 路径，不要提交：

```properties
sdk.dir=C\:\\path\\to\\android-sdk
```

## 构建

```powershell
cd android
.\gradlew.bat assembleDebug
.\gradlew.bat assembleRelease
```

Debug APK 在 `app/build/outputs/apk/debug/app-debug.apk`，Release APK 在 `app/build/outputs/apk/release/app-release.apk`。

Release 构建需要 `android/keystore.properties`：

```properties
storeFile=keystore/tinyshell-release.jks
storePassword=你的密码
keyAlias=tinyshell
keyPassword=你的密码
```

首次生成 keystore：

```powershell
keytool -genkeypair -v `
  -keystore android/keystore/tinyshell-release.jks `
  -alias tinyshell -keyalg RSA -keysize 2048 -validity 10000 `
  -storetype PKCS12 -storepass 你的密码 -keypass 你的密码 `
  -dname "CN=TinyShell, OU=TinyShell, O=WJ5666619, C=CN"
```

`keystore.properties` 和 `keystore/` 已加入 `.gitignore`，不要上传公开仓库。后续版本必须用同一份 keystore 签名，否则已经安装的 APK 无法覆盖升级。

## 安装

```powershell
adb install -r app\build\outputs\apk\release\app-release.apk
```

最低 Android 9（API 28），目标 Android 15（API 35）。首次打开会从 `assets/tools.json` 初始化 6 张卡片。

## 结构

| 文件 | 作用 |
| --- | --- |
| `Tool.kt` | 卡片模型；在线 `url` / 本地 `path` 映射到 `file:///android_asset/webapp/...`，保留并同步 `icon` |
| `ToolIconLoader.kt` | 卡片图标：http(s)、`data:`、`webapp/` 相对路径；无图标时从网站 apple-touch-icon / favicon / `<link rel="icon">` 自动发现，带内存与磁盘缓存 |
| `ToolRepository.kt` | 本机 `tools.json` 读写、`.tmp` 原子替换、30 天墓碑清理、损坏回退 assets |
| `ToolProcess.kt` | 结束 `:tool` 进程，保证切换卡片时 WebView 数据目录可以重新初始化 |
| `ToolActivity.kt` | 单工具 WebView；JS、DOM Storage、Cookie、下载、外链、返回栈、错误重试 |
| `MainActivity.kt` | 卡片列表、添加/编辑/删除、同步入口与状态、检查更新入口 |
| `UpdateManager.kt` | 读取 `latest.json`、平台校验、APK 下载与 SHA-256 校验、交给系统安装器 |
| `ToolEditorDialog.kt` | 名称/说明/地址/颜色校验；编辑时保留原 `icon` |
| `SyncManager.kt` | WebDAV GET/PUT、ETag/`If-Match`、412 重试、按 id 合并 |
| `SecretStore.kt` | Android Keystore AES/GCM 256 加密 WebDAV 密码 |
| `SyncDialog.kt` | WebDAV 地址、用户名、密码、上次同步时间 |

## 卡片图标

0.6.1 起卡片支持 `icon` 字段，Android 会按以下顺序取图：

1. `icon` 是 http(s) / `data:image` / `webapp/` 相对路径，直接加载；
2. 在线工具没有图标，先试站点 `/apple-touch-icon.png` 与 `/favicon.ico`；
3. 读取首页 `<link rel="icon">` 或 `<link rel="apple-touch-icon">` 声明的 PNG；
4. 最后用 Google favicon 服务兜底，仍失败就显示首字母色块。

图标不会写回 `tools.json`，避免手机端为了取图改 `updatedAt` 造成同步抖动；桌面端在 `icon` 里填的图片地址会随 WebDAV 原样到手机。缓存放在 `filesDir/icon-cache`，单次下载上限 1 MB，超过 144 px 会降采样。

## 会话隔离

Android 的 `CookieManager` 是进程级全局，同一个进程里不能给两个工具不同的 Cookie 存储。因此工具页固定在 `android:process=":tool"` 进程，并在创建第一个 WebView 之前调用：

```kotlin
WebView.setDataDirectorySuffix("ts_" + Integer.toHexString(partition.hashCode()))
```

打开另一张卡时，首页进程会结束旧的 `:tool` 进程，新进程重新设置自己的数据目录。代价是 0.6 **一次只保留一个工具页**，没有桌面版的多标签；返回首页再打开另一张卡即可。已经打开的那张卡再次点按会直接回到原页面，不会重建。

## 同步

与 Windows 版共用 `schema: 2`：

- 工具按 `id` 合并，`updatedAt` 新者胜。
- 删除写 `deleted: true` 墓碑，保留 30 天。
- GET 不发送条件头；PUT 带 `If-Match`，412 时重新拉取并最多重试 3 次。
- 成功后写本地 `tools.json` 和 `sync-state.json`，再更新 `sync-config.json` 的 `lastSyncAt`。
- 密码只写 `sync-secret.bin`，由 Keystore 加密；`sync-config.json` 不含密码。

## 应用内更新

0.6.2 起首页底部有「检查更新」，启动时也会静默检查一次：

1. 读取 `BuildConfig.UPDATE_URL`（默认 `https://raw.githubusercontent.com/wj5666619/TinyShell/main/latest.json`）。
2. 有 `platforms` 时只读 `platforms.android-arm64`；没有 `platforms` 的旧清单回退顶层 `version/url/sha256/size`。
3. 要求 `https://`、64 位小写 SHA-256、正数文件大小；版本号按数字段比较。
4. 下载到 `cacheDir/updates`，校验大小与 SHA-256 后才交给系统安装器。
5. Android 8+ 首次安装会跳到「安装未知应用」设置，允许后回到小壳再点一次「立即安装」。

清单字段和生成方式见 [`../docs/update-manifest.md`](../docs/update-manifest.md)。

## 已知限制

- 一次一个工具页；没有多标签。
- 本地页面只打包了 `assets/webapp/tools/notes` 和 `timer`，新增本地页面需要重新构建。
- `usesCleartextTraffic=true` 允许 http 网页，方便内网工具；如果只面向公网，可以收紧为 https-only。
- 应用内更新依赖系统安装器；部分厂商 ROM 可能额外拦截，需要在系统设置里允许安装未知应用。
- 未做平板/横屏专门布局；手机竖屏优先。


