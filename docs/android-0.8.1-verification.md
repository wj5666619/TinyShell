# Android 0.8.1 验证记录

日期：2026-12-07
版本：Android 0.8.1（versionCode 801）
环境：Android API 35 模拟器，1080 × 2400，Android 15

## 本版目标

把 Windows 1.5.0 的三项能力同步到 Android：命令面板、在线工具状态点、在线页面阅读模式。

## 实现内容

- 首页新增「⌕」命令面板：列出添加工具、检查更新、配置同步、刷新工具状态，以及全部工具卡片；支持输入过滤，点按执行。
- `ToolStatusChecker`：HEAD 优先，403/405/501 回退 GET，10 秒超时，4 线程并发；401/403 记为 `auth`，2xx/3xx 记为 `ok`，其余 `down`。首页启动检查一次，之后每 5 分钟复检，也可点「刷新状态」手动触发。
- 卡片右侧状态点：灰=检查中、绿=可访问、黄=需要登录/拒绝访问、红=无法连接；长按卡片状态点可看 HTTP 码与耗时提示。
- 工具页新增 `Aa` 阅读模式按钮：在线页面加载 `readability.js` 与 `reader.js`，替换为深色阅读视图；再次点按 `reload()` 恢复。
- 阅读模式资源随 APK 打包，Apache-2.0 许可与 NOTICE 一并放入 `assets/`。

## 实测结果

- APK 安装成功，系统包信息 `versionCode=801`、`versionName=0.8.1`。
- 首页 6 张卡片正常；4 个在线工具状态点全部为绿色；页脚显示 `本机工具库 · v0.8.1`。
- 点「⌕」打开命令面板，显示 4 个动作和 6 个工具；输入 `tiny` 后只剩 TinyPNG；点按 TinyPNG 进入工具页。
- TinyPNG 页点 `Aa` 进入阅读视图，标题为 `TinyPNG – Image Compressor: AVIF, JPEG XL, WebP, PNG, JPEG`，正文与熊猫图片保留，`Aa` 变亮。
- 再点 `Aa` 回到原网页，TinyPNG 上传界面恢复。
- 命令面板第一次实现时用 `selectableItemBackground` 作为行背景导致启动崩溃；改为透明行 + 深色对话框背景后复测通过。

## 构建与产物

- `./gradlew assembleRelease`：成功。
- APK：`android/app/build/outputs/apk/release/app-release.apk`
- 大小：2,787,760 B
- SHA-256：`6fb96ccde8b49ec993c7a7484a7aaa21a86b8545842722751fde2d908f5b289a`
- 发布副本：`docs/downloads/TinyShell-0.8.1.apk`、`docs/downloads/TinyShell-0.8.1.bin`
- 截图：`docs/android-0.8.1-home.png`、`docs/android-0.8.1-palette.png`、`docs/android-0.8.1-palette-filter.png`、`docs/android-0.8.1-tool.png`、`docs/android-0.8.1-reader.png`、`docs/android-0.8.1-reader-exit.png`

## 尚未完成

- 未在实体 Android 手机验证，状态点提示与阅读模式只跑了 API 35 模拟器。
- 命令面板是点按入口，没有 Android 键盘快捷键。
- 阅读模式不覆盖本地 `WebviewUrl::App` 页面。
