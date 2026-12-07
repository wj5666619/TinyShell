# Android 0.7.0 多工具页校验

0.7.0 把 Android 从「一次一个工具页」改成「最多 3 个工具页」：`ToolActivity`、`ToolActivity1`、`ToolActivity2` 分别固定到 `:tool0`、`:tool1`、`:tool2`，每个槽仍调用自己的 `WebView.setDataDirectorySuffix`，所以 Cookie 与 DOM Storage 互不共享。

## 构建产物

| 项目 | 值 |
| --- | --- |
| versionCode / versionName | `700` / `0.7.0` |
| Release APK | `android/app/build/outputs/apk/release/app-release.apk` |
| 大小 | 2,739,292 B |
| SHA-256 | `11db4b48012169321cae017a7803682dd928d12a069433ced504fbaa7daae1f5` |
| 签名 DN | `CN=TinyShell, OU=TinyShell, O=WJ5666619, L=Shiyan, ST=Hubei, C=CN` |
| 证书 SHA-256 | `75d022a4660a2a78f9f3880c2e34554781216122db4b1877754223063e62dc87` |
| minSdk / targetSdk | 28 / 35 |

## 模拟器实测

环境：Android 15 / API 35，AVD `TinyShell_API35`，release APK 覆盖安装（先卸载旧 debug 包）。

1. 首页底部显示 `本机工具库 · v0.7.0`，6 张卡片与图标正常；首次打开没有已打开标签条。
2. 点「草料二维码」→ `:tool0`，顶部出现 1 个标签。
3. 返回首页，再点「TinyPNG」→ 新起 `:tool1`，顶部标签变成 2 个，TinyPNG 用高亮色。
4. 点顶部「草料二维码」标签 → 回到 `:tool0`，页面仍在，标签跟随切换。
5. 返回首页，再点「Excalidraw」→ 新起 `:tool2`，顶部 3 个标签。
6. 再点「Photopea」→ 已满 3 个，按 `lastActive` 淘汰最久未用的「草料二维码」；`:tool0` 进程 PID 从旧值变为新值，标签变为「Photopea / TinyPNG / Excalidraw」，页面正常加载。
7. 强制停止应用后重新打开，`files/open-tabs.json` 里的 3 个标签恢复；点标签会重新拉起对应进程和页面。

进程快照（第 6 步之后）：

```
com.wj5666619.tinyshell
com.wj5666619.tinyshell:tool1
com.wj5666619.tinyshell:tool2
com.wj5666619.tinyshell:tool0   ← Photopea 复用，PID 已变
```

Debug 包用 `run-as` 检查到每个工具各自的数据目录，例如：

```
app_webview_ts_20ddddbc
app_webview_ts_b1c67f29
app_webview_ts_b40c6d9a
app_webview_ts_d6a0abd2
```

`open-tabs.json` 同时只保留 3 条，字段为 `id / name / target / partition / slot / lastActive`。

## 界面截图

![Android 0.7.0 首页](android-0.7.0-home.png)

![Android 0.7.0 两个工具标签](android-0.7.0-tabs-2.png)

![Android 0.7.0 三个工具标签](android-0.7.0-tabs-3.png)

![Android 0.7.0 第 4 个工具替换最久未用标签](android-0.7.0-evict.png)

## 边界

- 上限是 3，不是无限标签；第 4 个会替换最久未用的一个。
- 每个工具页是独立进程，3 个同时打开会多占内存。
- 被替换掉的工具会保留它自己的 `app_webview_ts_*` 数据目录；再次打开同一工具仍能恢复该工具的 Cookie，但旧的未使用目录不会自动删除。
- Release 包不可 `run-as`，因此 release 侧只验证了进程、标签与页面；数据目录字段来自同版本 debug 包。
