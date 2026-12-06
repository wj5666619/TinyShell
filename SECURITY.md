# 安全说明

## 支持范围

当前维护 Windows `0.5.x`、Android `0.6.x` 与桌面 `0.7.x`。更早版本不再单独修复安全问题，建议升级到最新 Release。

## 报告问题

请通过仓库 **Security** 标签页的 **Report a vulnerability** 私密提交，不要直接开公开 Issue。报告里请附：

- 受影响版本
- 复现步骤或最小样例
- 影响范围（例如任意文件替换、更新源绕过、工具页 XSS）
- 你希望公开披露的时间

我会在 7 天内确认收到，并在修复发布后更新本文件。默认披露窗口为 90 天；如果已有公开利用，可以提前披露。

## 更新链路

小壳的自动更新不是“静默升级”，流程是：

1. 读取 `app.json` 的 `updateUrl`，只允许 `https`，本机调试允许 `http://127.0.0.1` 和 `http://localhost`
2. 读取版本清单的 `version`、`url`、`sha256`、`size`
3. 下载到 `updates\TinyShell-<version>.exe.part`
4. 校验文件大小与 SHA-256
5. 用户确认“重启并安装”后，由临时 PowerShell 助手备份旧 exe、替换并重启

当前**没有** Authenticode 代码签名，也**没有**对版本清单做签名。SHA-256 只能保证“下载到的文件与清单一致”，不能证明清单本身没有被篡改；如果 Release 资产里的 `latest.json` 被替换，攻击者可以同时替换哈希。

因此：

- 仓库必须保持 Public 且开启分支保护，避免 `main` 被随意改写
- 不要把 `updateUrl` 指向不可信域名
- 对高安全场景，建议自行构建并核对 Release 的 SHA-256
- 后续版本计划加入代码签名与清单签名，届时会更新本说明

## 本地网页与工具

小壳为每个工具使用独立的 WebView2 数据目录。工具页仍运行在 WebView2 中，具备普通网页能力；只添加你信任的在线地址或本地页面。

本地工具路径必须位于网页根目录内，且文件必须存在。不要从未知来源导入 `tools.json` 或本地工具页。

## 0.7 Tauri 桌面壳

0.7 的 Tauri capability 只声明 `main` 工作台窗口，`tiny_call` 还会校验调用窗口来源；外网工具页直接 `invoke` 会被 ACL 拒绝。因此在线工具页只能做普通网页能做的事，不能读写本地工具库、密钥库或触发同步。

0.7 的多窗口共享应用级 WebView 会话，没有 Windows 0.5 那种每工具独立 Cookie 仓。不要把互相不信任的账号放进同一个 0.7 实例；需要严格隔离时用 Windows 0.5。

0.7 安装包没有 Authenticode / Apple 代码签名。macOS 首次打开需右键「打开」或移除 quarantine；请只从本仓库 Release 下载并核对 `SHA256SUMS-0.7.0-desktop.txt`。

## 数据与日志

小壳不收集遥测。运行数据、工具库、日志和更新缓存都在：

```text
%LOCALAPPDATA%\TinyShell\apps\<appId>\
```

日志文件为 `logs\tiny-shell.log`，更新助手日志为 `updates\update-helper.log`。提交问题时请先删除其中的个人路径、链接和剪贴板内容。

## 不在范围内

- 第三方网页工具自身的漏洞
- Windows SmartScreen 对未签名 exe 的提示
- 用户自行添加的恶意工具页或恶意 `tools.json`
- 已停止维护的旧版本

## 致谢

负责任披露的问题会在修复后征得报告者同意，在 Release Notes 中致谢。
