# Android 0.6.6 安装包与下载回退校验

0.6.6 只改更新链路：清单读取继续多源回退，新增 APK 下载多源回退。每个下载源都必须通过大小和 SHA-256 校验，失败就删除半成品换下一个地址。

## 构建信息

| 项目 | 值 |
| --- | --- |
| versionCode / versionName | `606` / `0.6.6` |
| 包名 | `com.wj5666619.tinyshell` |
| 安装包大小 | 2,724,716 B（2.60 MB） |
| SHA-256 | `06cd932da2c9113b4058fbd61c63edaf8bdf54d9714055e39c04c0f53e0bf570` |
| 签名证书 SHA-256 | `75d022a4660a2a78f9f3880c2e34554781216122db4b1877754223063e62dc87` |
| minSdk / targetSdk | 28 / 35 |
| 对齐校验 | `zipalign -c -v 4`，`Verification succesful` |

## 下载源顺序

清单 `platforms.android-arm64.downloadUrls` 按以下顺序尝试：

1. `https://cdn.jsdelivr.net/gh/wj5666619/TinyShell@main/docs/downloads/TinyShell-0.6.6.apk`
2. `https://wj5666619.github.io/TinyShell/downloads/TinyShell-0.6.6.apk`
3. `https://ghfast.top/https://github.com/wj5666619/TinyShell/releases/download/v0.6.6-android/TinyShell-0.6.6.apk`
4. `https://github.com/wj5666619/TinyShell/releases/download/v0.6.6-android/TinyShell-0.6.6.apk`

- `url` 字段仍指向 GitHub Release，旧客户端和网页不受影响。
- 传输层不可信的第三方镜像也必须通过大小与 SHA-256 校验，哈希不一致的文件会被删除，不会交给系统安装器。
- 下载失败后删除 `.part`，避免下一次安装误用半成品。

## 仪器测试：第二源回退

在 `androidTest` 中直接调用 `UpdateManager.download()`，把第一个地址设为不可达的 `https://127.0.0.1:9/TinyShell-0.6.6.apk`，第二个地址设为 jsDelivr：

```text
com.wj5666619.tinyshell.UpdateDownloadTest:
...
Time: 25.815
OK (1 test)
```

测试断言文件存在、大小等于 `2724716`；`UpdateManager` 内部还校验了 SHA-256。也就是说：第一源连接失败后，第二源完成下载并通过哈希校验。

## 安装与检查更新

Android 15（API 35）模拟器安装 release APK 后：

- 页脚显示 `本机工具库 · v0.6.6`，6 张卡片图标正常。
- 点击「检查更新」，Pages 返回 0.6.6，提示「已是最新版本 v0.6.6」。

![Android 0.6.6 应用首页](android-0.6.6-home.png)

![Android 0.6.6 检查更新](android-0.6.6-update-check.png)

## 已知限制

- 0.6.5 的下载逻辑仍是单一 GitHub 直链。实测从 0.6.5 升级时，直链在当前网络下等待约 60 秒后失败；0.6.5 无法使用 0.6.6 新增的 `downloadUrls`。0.6.6 起才会走多源下载。
- 完整「0.6.6 → 更高版本」的 UI 升级流程尚未再用下一版触发；本轮以仪器测试覆盖下载回退与哈希校验，安装器调用沿用 0.6.5 已验证的路径。
- jsDelivr `@main` 有 CDN 缓存。APK 文件变更后需要访问 `https://purge.jsdelivr.net/gh/wj5666619/TinyShell@main/docs/downloads/TinyShell-0.6.6.apk` 刷新，或使用提交号地址。
