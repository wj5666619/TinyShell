# Android 0.9.0 验证记录

日期：2026-12-08

## 构建

```powershell
$env:JAVA_HOME='C:\Users\Administrator\jdk17ext\jdk-17.0.2'
cd android
.\gradlew.bat assembleRelease
```

产物：`app/build/outputs/apk/release/app-release.apk`

- 大小：3,015,528 B
- SHA-256：`b61f5cdb4b411376c64c48505a4803b72e89ce4c846ee286c1916bb951429f3e`
- `aapt dump badging`：`versionCode=900`，`versionName=0.9.0`，`minSdk=28`，`targetSdk=35`，含 `android.permission.CAMERA`
- DEX 中确认存在 `com.journeyapps.barcodescanner.CaptureActivity` 与 `BarcodeView`

## 模拟器

- AVD：`TinyShell_API35`，Android 15 / API 35，1080×2400。
- `adb install -r app-release.apk` 成功。
- 首页页脚显示 `本机工具库 · v0.9.0`。
- 顶部「扫」打开 `com.journeyapps.barcodescanner.CaptureActivity`，扫码页提示“对准电脑上的工具二维码”。
- TinyPNG 页点 `Aa` 进入深色阅读视图。

截图：

- `docs/android-0.9.0-home.png`
- `docs/android-0.9.0-reader.png`

## 扫码导入逻辑

二维码内容为 `tinyshell.tool` JSON。手机端：

1. 校验 `type` 与 `http(s)` 地址。
2. 按地址查找未删除的卡片。
3. 已存在：更新名称、说明、图标、颜色。
4. 不存在：新建卡片并写入 `tools.json`。

桌面端生成的二维码已用桌面 `labScan` 解码校验；Android 模拟器没有可用相机画面，未做端到端拍照导入，需真机补测。

## 边界

- 模拟器相机为虚拟场景，无法把桌面二维码送入取景框。
- 首次使用需授予相机权限；拒绝后仍可用「添加工具」手动填写。
