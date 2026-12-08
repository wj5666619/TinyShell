# 小壳 Android 1.0.0

Kotlin + 原生 View + WebView 的 Android 客户端。首页是卡片工作台，点开是工具网页，配置通过 WebDAV 与 Windows 版同步。1.0.0 起接受系统分享文本与 `tinyshell://` 链接，把其他应用里的网址直接变成卡片；地址已在卡片里时提示「已经在卡片里」并可打开。保留命令面板、扫码添加、在线状态点、阅读模式与最多 3 个工具页。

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
| `ToolProcess.kt` | 3 个固定进程槽 `:tool0` / `:tool1` / `:tool2` 的存活检测与结束 |
| `ToolStatus.kt` | 在线工具连通检查：HEAD 优先、失败回退 GET、4 线程并发、10 秒超时，返回 `ok` / `auth` / `down` |
| `ToolActivity.kt` | 单工具 WebView；JS、DOM Storage、Cookie、下载、外链、返回栈、错误重试；顶部多标签栏与阅读模式 `Aa` |
| `ToolActivity1.kt` / `ToolActivity2.kt` | 第 2、3 个工具页入口，Manifest 分别固定到 `:tool1` 和 `:tool2` |
| `TabStore.kt` | 已打开工具页的持久化列表（id、名称、地址、分区、槽位、最近使用时间），文件锁 + `.tmp` 原子替换 |
| `MainActivity.kt` | 卡片列表、已打开标签条、添加/编辑/删除、命令面板、状态刷新、同步入口与状态、检查更新入口 |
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

## 会话隔离与多工具页

Android 的 `CookieManager` 是进程级全局，同一个进程里不能给两个工具不同的 Cookie 存储。0.7 用 3 个固定进程槽解决：

- 槽 0：`ToolActivity` → `:tool0`
- 槽 1：`ToolActivity1` → `:tool1`
- 槽 2：`ToolActivity2` → `:tool2`

每个进程在创建第一个 WebView 之前调用：

```kotlin
WebView.setDataDirectorySuffix("ts_" + Integer.toHexString(partition.hashCode()))
```

因此每个槽有自己的 `app_webview_ts_*` 数据目录、Cookie 和 DOM Storage。打开第 4 个工具时，按 `lastActive` 淘汰最久未用的一个，先结束它的进程，再把该槽交给新工具。工具页顶部和首页都会显示已打开标签；点标签切换，点 `×` 关闭。标签列表保存在 `filesDir/open-tabs.json`，应用重启后仍能恢复并重新拉起对应进程。

`ToolActivity` 返回首页使用 `CLEAR_TOP`，只结束工具页 Activity，不结束工具进程；重新点标签会恢复同一份数据目录。

## 命令面板、状态点与阅读模式

0.9.0 保留 Windows 1.5.0 的三项能力，并新增扫码导入：

- **命令面板**：点首页「⌕」打开，默认列出「扫码添加 / 添加工具 / 检查更新 / 配置同步 / 刷新工具状态」和全部卡片；输入关键词实时过滤，点行执行。Android 没有 `Ctrl+K`，入口是点按。
- **在线状态点**：每张在线卡片右侧一个 8dp 圆点。启动检查一次，之后每 5 分钟复检；底部「刷新状态」可手动触发。绿色可访问、黄色需要登录、红色连接失败、灰色检查中；长按状态点显示 HTTP 码与耗时。本地页面不检查，也不显示点。
- **阅读模式**：工具页右上角 `Aa`，只对 http/https 在线页生效。首次点按注入 `assets/readability.js` + `assets/reader.js`，把正文抽成深色阅读视图；再次点按 `webView.reload()` 回到原页。`Readability.js` 来自 Mozilla，Apache-2.0，许可证与 NOTICE 在 `assets/`。

验证记录见 [`../docs/android-1.0-verification.md`](../docs/android-1.0-verification.md)。

## 扫码添加

首页顶部「扫」或命令面板「扫码添加」启动 `zxing-android-embedded` 的 `CaptureActivity`。扫描电脑生成的 `tinyshell.tool` 二维码后：地址已存在则更新名称、说明、图标和颜色，不存在则新建卡片并写入 `tools.json`。首次使用需要授予相机权限，拒绝后仍可手动添加。

## 同步

与 Windows 版共用 `schema: 2`：

- 工具按 `id` 合并，`updatedAt` 新者胜。
- 删除写 `deleted: true` 墓碑，保留 30 天。
- GET 不发送条件头；PUT 带 `If-Match`，412 时重新拉取并最多重试 3 次。
- 成功后写本地 `tools.json` 和 `sync-state.json`，再更新 `sync-config.json` 的 `lastSyncAt`。
- 密码只写 `sync-secret.bin`，由 Keystore 加密；`sync-config.json` 不含密码。

## 应用内更新

0.6.2 起首页底部有「检查更新」，启动时也会静默检查一次：

1. 读取 `BuildConfig.UPDATE_URL`（默认 `https://wj5666619.github.io/TinyShell/latest.json`）。
2. 有 `platforms` 时只读 `platforms.android-arm64`；没有 `platforms` 的旧清单回退顶层 `version/url/sha256/size`。
3. 要求 `https://`、64 位小写 SHA-256、正数文件大小；版本号按数字段比较。
4. 下载到 `cacheDir/updates`，校验大小与 SHA-256 后才交给系统安装器。
5. Android 8+ 首次安装会跳到「安装未知应用」设置，允许后回到小壳再点一次「立即安装」。

清单字段和生成方式见 [`../docs/update-manifest.md`](../docs/update-manifest.md)。

## 已知限制

- 最多同时保留 3 个工具页；第 4 个会替换最久未用的一个，不是无限标签。
- 每个槽是一个独立进程，3 个工具页同时打开会比单页多占内存；低内存设备建议只留常用工具。
- 本地页面只打包了 `assets/webapp/tools/notes` 和 `timer`，新增本地页面需要重新构建。
- `usesCleartextTraffic=true` 允许 http 网页，方便内网工具；如果只面向公网，可以收紧为 https-only。
- 应用内更新依赖系统安装器；部分厂商 ROM 可能额外拦截，需要在系统设置里允许安装未知应用。
- 未做平板/横屏专门布局；手机竖屏优先。


