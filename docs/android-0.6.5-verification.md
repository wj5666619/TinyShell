# Android 0.6.5 安装包与多源更新校验

日期：2026-12-06  
产物：`android/app/build/outputs/apk/release/app-release.apk`

## 安装包

| 项目 | 结果 |
| --- | --- |
| 包名 | `com.wj5666619.tinyshell` |
| versionCode / versionName | `605` / `0.6.5` |
| 大小 | 2,723,036 B |
| SHA-256 | `a76194df7ad107be5ee7a005745eebc8d67733df948589b1b3ec8a74aa219ce5` |
| 签名 | APK Signature Scheme v2，1 个签名者 |
| 证书 | `CN=TinyShell, OU=TinyShell, O=WJ5666619, L=Shiyan, ST=Hubei, C=CN` |
| 证书 SHA-256 | `75d022a4660a2a78f9f3880c2e34554781216122db4b1877754223063e62dc87` |
| zipalign | `zipalign -c -p -v 4` 通过 |
| minSdk / targetSdk | 28 / 35 |

构建命令：

```powershell
cd D:\myq\TinyShell\android
$env:JAVA_HOME = 'C:\Users\Administrator\AppData\Local\Temp\tinyshell-android\jdk17-full\jdk17.0.21_1'
$env:Path = "$env:JAVA_HOME\bin;$env:Path"
.\gradlew.bat assembleRelease --no-daemon
```

## 多源更新

`BuildConfig.UPDATE_URLS` 以 `|` 分隔三个地址，`UpdateManager.check()` 按顺序尝试：

1. `https://wj5666619.github.io/TinyShell/latest.json`
2. `https://cdn.jsdelivr.net/gh/wj5666619/TinyShell@main/latest.json`
3. `https://raw.githubusercontent.com/wj5666619/TinyShell/main/latest.json`

任一源返回比当前版本新的清单就立即采用；某个源失败只记录原因，继续检查下一个；全部源都读不到时才抛 `UpdateCheckException`，弹窗逐项显示「host:port/path：原因」。所有源都能读但版本不新时，返回「已是最新版本」。

### 正常检查

在 Android 15（API 35）模拟器安装 0.6.5，页脚显示 `本机工具库 · v0.6.5`，6 张内置卡片图标正常：

![Android 0.6.5 应用首页](android-0.6.5-home.png)

点击「检查更新」，Pages 与 jsDelivr 都返回当前清单 0.6.4（比 0.6.5 旧），raw.githubusercontent.com 在当前网络下 DNS/连接失败；因为已有源成功读到清单，应用返回：

```
已是最新版本 v0.6.5
```

![Android 0.6.5 检查更新](android-0.6.5-update-check.png)

日志：

```
I TinyShellUpdate: update source is current or older: https://wj5666619.github.io/TinyShell/latest.json -> 0.6.4
I TinyShellUpdate: update source is current or older: https://cdn.jsdelivr.net/gh/wj5666619/TinyShell@main/latest.json -> 0.6.4
W TinyShellUpdate: update check source failed: https://raw.githubusercontent.com/wj5666619/TinyShell/main/latest.json: ConnectException: Failed to connect to raw.githubusercontent.com/[::]:443
```

### 主源失败回退

用测试构建把第一源替换为 `https://127.0.0.1:9/latest.json`，第二源保留 Pages，安装后点击「检查更新」：

```
W TinyShellUpdate: update check source failed: https://127.0.0.1:9/latest.json: ConnectException: Failed to connect to /127.0.0.1:9
I TinyShellUpdate: update source is current or older: https://wj5666619.github.io/TinyShell/latest.json -> 0.6.4
I TinyShellUpdate: update source is current or older: https://cdn.jsdelivr.net/gh/wj5666619/TinyShell@main/latest.json -> 0.6.4
```

第一源连接失败后，Pages 继续完成检查；说明多源顺序回退在真机运行路径里生效，不是只编译进字符串。

### 全部源失败

用测试构建保留两个不可达地址（`127.0.0.1:9` 与 `127.0.0.1:8`），点击「检查更新」后弹窗：

```
检查更新失败

更新检查失败，已尝试以下地址：

127.0.0.1:9/latest.json：无法连接
127.0.0.1:8/latest.json：无法连接
```

![Android 0.6.5 全部更新源失败](android-0.6.5-update-failure.png)

## 顺带修复：深色弹窗

0.6.5 把 `Theme.TinyShell` 的父主题从 `Theme.Material3.DayNight.NoActionBar` 改为 `Theme.Material3.Dark.NoActionBar`。此前系统处于浅色模式时，Material 弹窗使用浅色 surface，而应用把 `textColorPrimary` 固定成浅色，导致「白底白字」。修改后，浅色系统下弹窗仍为深色底、浅色字；上图即为修复后的实际截图。

## 发布后线上校验

- Release：`v0.6.5-android`，id `471291205`，APK asset id `841418337`。
- GitHub 返回的资产 `digest` 为 `sha256:a76194df7ad107be5ee7a005745eebc8d67733df948589b1b3ec8a74aa219ce5`，与本地 APK 一致；大小 2,723,036 B。
- GitHub Pages 清单在发布后返回 Android 0.6.5；安装 0.6.5 的应用再点「检查更新」，Pages 源日志为 `0.6.5`，最终提示「已是最新版本 v0.6.5」。
- jsDelivr 的 `@main` 地址仍有 CDN 缓存，发布后短时间仍返回旧的 0.6.4 / Windows 1.4.4；按提交号 `@3c12b864003d08b59ba44e222dcb2bdc2c7c8cde` 访问已返回 0.6.5 / 1.4.5。应用默认先读 Pages，因此不影响主路径。

## 与 Windows 的差异

Windows 1.4.5 的多源回退已经发布；Android 0.6.5 把同一套顺序尝试与逐项失败说明补齐。两端都只解决「读清单」失败，下载仍使用清单里的单个 `url`。
