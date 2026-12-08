# Android 1.0.0 验证记录

日期：2026-12-08
环境：Android 15 / API 35 模拟器 `emulator-5554`，JDK 17，Gradle 8.9，build-tools 34.0.0。

## 构建

- `assembleDebug` 与 `assembleRelease` 均通过。
- release APK：3,017,744 B，versionCode 1000，versionName 1.0.0，minSdk 28，targetSdk 35。
- SHA-256：`7402bb81d5b41ad8768c6661f0a28e41199f722eec4be544b2abd42630d15c46`。
- 构建过程中清理了损坏的 Gradle 8.9 transforms 缓存，并用 command-line tools 重新安装 `platforms;android-35` 与 `build-tools;34.0.0`。

## 系统分享

```text
adb shell am start -a android.intent.action.SEND -t text/plain \
  --es android.intent.extra.TEXT "https://example.com/" \
  -n com.wj5666619.tinyshell/.MainActivity
```

结果：应用回到前台，弹出「从手机分享添加」，显示 `example.com` 与 `https://example.com/`，按钮为「取消 / 添加」。截图：`android-1.0-share.png`。

## tinyshell:// 链接

```text
adb shell am start -a android.intent.action.VIEW \
  -d "tinyshell://link?url=https%3A%2F%2Ftinypng.com%2F&name=TinyPNG" \
  -n com.wj5666619.tinyshell/.MainActivity
```

结果：识别地址已在工具库中，弹出「已经在卡片里」，显示 `tinypng.com` 与 `https://tinypng.com/`，按钮为「取消 / 打开」。截图：`android-1.0-link.png`。

## 保留能力

- 首页 4 张在线卡片、状态点、搜索、同步与添加。
- 3 个工具标签、命令面板、阅读模式。
- 页脚显示 `v1.0.0`。

## 边界

- 模拟器无真实相机画面，扫码页只验证启动与提示，未验证真实二维码识别。
- 未在真机验证系统分享与链接冷启动。
