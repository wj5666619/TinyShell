# Android 0.6.4 安装包与图标校验

日期：2026-12-06  
产物：`android/app/build/outputs/apk/release/app-release.apk`

## 安装包

| 项目 | 结果 |
| --- | --- |
| 包名 | `com.wj5666619.tinyshell` |
| versionCode / versionName | `604` / `0.6.4` |
| 大小 | 2,733,528 B |
| SHA-256 | `92babce2b51b55131ab40bdbdcf577da71c925c0e8a6ec7f808d137be4812deb` |
| 签名 | APK Signature Scheme v2，1 个签名者 |
| 证书 | `CN=TinyShell, OU=TinyShell, O=WJ5666619, L=Shiyan, ST=Hubei, C=CN` |
| 证书 SHA-256 | `75d022a4660a2a78f9f3880c2e34554781216122db4b1877754223063e62dc87` |
| zipalign | `zipalign -c -v 4` 通过 |
| minSdk / targetSdk | 28 / 35 |

## 启动图标资源

- `AndroidManifest.xml` 的 `android:icon` 与 `android:roundIcon` 均指向 `@mipmap/ic_launcher` / `@mipmap/ic_launcher_round`。
- `mipmap-anydpi-v26/ic_launcher.xml` 与 `ic_launcher_round.xml` 都是 `adaptive-icon`，背景为 `@color/ts_launcher_bg`（`#0C0F14`），前景为 `@drawable/ic_launcher_foreground`。
- APK 内 `aapt dump badging` 对 160/240/320/480/640/65534/65535 dpi 全部识别到同一个自适应图标资源。
- 前景 `1080×1080`；legacy 图标为 `48 / 72 / 96 / 144 / 192` 五档，尺寸与密度一一对应。
- 前景非透明像素包围盒为 `314,324–766,754`，约 `453×431`，中心 `540,539`，完整落在 66dp 安全区内。

## 六张卡片图标

- `assets/tools.json` 中 6 个内置工具的 `icon` 均指向 `assets/tool-icons/<id>.png`，APK 内无缺失路径。
- 6 张 PNG 与仓库 `assets/tool-icons/` 源文件 SHA-256 全部一致，大小分别为 10,585 / 10,547 / 10,346 / 7,620 / 7,573 / 10,725 B。
- 更新地址已编译进 `classes.dex`：`https://wj5666619.github.io/TinyShell/latest.json`；包内不再包含 `raw.githubusercontent.com`。

## 应用内界面与更新检查

在模拟器启动 0.6.4，6 张内置卡片的彩色图标全部正常渲染，页脚显示 `本机工具库 · v0.6.4`：

![Android 0.6.4 应用首页](android-0.6.4-home.png)

点击页脚「检查更新」，返回 Toast：

```
已是最新版本 v0.6.4
```

说明应用确实请求了 `https://wj5666619.github.io/TinyShell/latest.json`，JSON 解析和版本比较均完成；不是只编译进了 URL 字符串。

![Android 检查更新结果](android-0.6.4-update-check.png)

## 遮罩实测（2026-12-06）

在 Android 15（API 35，Pixel 6，1080×2400 / 420dpi）模拟器安装 0.6.4 release APK，逐一切换四种启动器遮罩并截图：

![小壳图标在圆形、圆角方形、方形和 Squircle 遮罩下的实际截图](android-icon-masks-actual.png)

- **圆形**：Pixel Launcher 应用抽屉默认遮罩，logo 完整、无裁切。
- **圆角方形 / 方形 / Squircle**：安装 Lawnchair 15 Beta 3，在 `General → Icons → Icon shape` 选择 `Rounded square`、`Square`、`Squircle` 后，于应用抽屉截图。
- 四张都是模拟器实际渲染，应用包没有改动；安全区外的背景随遮罩被切掉，logo 始终完整。
- `docs/android-icon-masks.png` 仍保留为按 108dp 画布 / 72dp 可见区 / 66dp 安全区生成的规范对照图，便于检查其他 OEM 的遮罩曲线。
