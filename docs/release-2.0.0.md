# 小壳 2.0.0

Windows 2.0.0 / Android 1.0.0 / iOS 1.0 源码。

这一版把“添加工具”继续往前推了一步：商店里点一下就能加入，场景一次打开一组；权限能按站点单独设置并留下审计；WebDAV 同步会提示双端冲突，还能恢复历史快照；在线工具加载后自动留一份离线正文；手机收到分享链接也能直接建卡。

## 下载

| 平台 | 版本 | 文件 | 大小 |
| --- | --- | --- | --- |
| Windows x64 | 2.0.0 | `TinyShell-2.0.0.exe` | 5,433,344 B |
| Windows 一键包 | 2.0.0 | `TinyShell-2.0.0.zip` | 5,121,497 B |
| Android 9+ | 1.0.0 | `TinyShell-1.0.0.apk` | 3,017,744 B |
| iOS | 1.0 源码 | `ios/` | 未出包 |

SHA-256：

- `TinyShell-2.0.0.exe`：`4aad8a8f45a9b7bcf814bca471f199a1f7a723e4d9a810ea916842739c0299e2`
- `TinyShell-2.0.0.zip`：`99aba65f63f9c4c3e324cb8d4c5cd108373c6bf24b1e828bd900623d8592baaa`
- `TinyShell-1.0.0.apk`：`7402bb81d5b41ad8768c6661f0a28e41199f722eec4be544b2abd42630d15c46`

## Windows 2.0 新增

- **工具商店**：首页顶栏「商店」打开 12 个常用网页工具，分图像 / 开发 / 设计 / 效率四类，可搜索、筛选、一键加入。已加入的条目会显示「已在工作台」，加入时按地址查重并写回工具库。
- **场景**：首页 Hero 下方四个场景，一次打开一组工具；场景可引用商店条目，打开后返回成功数量与缺失项。
- **按站点权限**：权限中心新增「按站点覆盖」，支持 `example.com` 与 `*.example.com`。站点规则优先于全局七项策略，每次放行 / 拒绝 / 询问都写入审计，保留最近 60 条。
- **同步冲突与历史回滚**：同步时检测本地与远端都改过的卡片，按较新时间合并并提示冲突数量；每次同步保存合并后与同步前远端快照，最多 20 条，可在同步面板恢复。
- **扫码互传**：在线卡片右键「手机打开链接」生成 `tinyshell.link` 二维码，只包含名称与地址；手机扫码、系统分享或 `tinyshell://` 链接均可建卡，已有同地址卡片会提示直接打开。
- **离线工作台**：在线工具加载成功后自动抽取正文，保存为本机离线副本；断网时右键「离线副本」打开最近一次快照。
- 版本号、页脚、UA、更新清单与下载资产更新为 2.0.0。

## Android 1.0 新增

- 接受系统分享的 `text/plain`，从其他应用把网址分享到小壳，弹出「从手机分享添加」。
- 接受 `tinyshell://link?url=...&name=...` 与 `tinyshell.link` JSON；地址已在卡片里时提示「已经在卡片里」并可直接打开。
- 版本号 1000 / 1.0.0，release APK 3,017,744 B，保留 3 个工具标签、命令面板、状态点与阅读模式。

## iOS 1.0 源码

- `project.yml` 增加 `CFBundleURLTypes`，scheme 为 `tinyshell`。
- `HomeView` 增加 `.onOpenURL` 与 `handleOpenURL`，可从 `tinyshell://...?url=...&name=...` 添加卡片。
- 本机没有 macOS / Xcode，未编译，也未生成 `.ipa`。

## 验证

- Windows 商店打开 12 张卡、5 个分类；安装第一项后工具数 14→15。
- `openScene('scene-focus')` 返回 `opened=2, missing=[]`。
- 站点规则 `example.com geolocation=deny` 生效，页面定位返回 `denied:1`，审计来源 `site:example.com`。
- 同步历史快照 `sh-test` 可列出并恢复 1 张卡。
- `shareQr('caoliao')` 返回合法 `tinyshell.link` payload 与二维码 dataUri。
- 草料二维码生成 9,771 B 离线快照，`openOfflineCache('caoliao')` 可打开。
- Android 模拟器实测分享与 `tinyshell://` 两种入口，截图见 `android-1.0-share.png` 与 `android-1.0-link.png`。

## 已知边界

- macOS / Linux Tauri 壳仍为 0.7.4，2.0 的商店、站点权限、同步历史尚未移植。
- iOS 未出包。
- 同步冲突只做了本地快照验证，未用真实 WebDAV 双端并发写入复现。
- 离线缓存只覆盖桌面在线页，复杂 Web 应用可能抽不到正文。
