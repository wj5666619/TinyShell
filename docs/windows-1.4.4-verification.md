# Windows 1.4.4 更新修复验证

日期：2026-12-06

## 问题

Windows 1.4.3 已把更新清单地址从 `raw.githubusercontent.com` 切到 GitHub Pages，但实际检查更新仍可能失败。用与客户端相同的 `HttpClient` + `Newtonsoft.Json` 代码路径复现，未启用 TLS 1.2 时请求 Pages 报：

```
System.Net.WebException: 请求被中止: 未能创建 SSL/TLS 安全通道。
```

启用 TLS 1.2 后同一请求返回 `version=1.4.4`、Windows `1.4.4`、Android `0.6.4`。

## 修复

`src/TinyShell/Program.cs` 在进程启动的最早阶段设置：

```csharp
ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
```

这条设置覆盖更新清单请求和更新 exe 下载，不再依赖系统的默认 TLS 协议。

## 发布资产

- Release：`https://github.com/wj5666619/TinyShell/releases/tag/v1.4.4`
- 文件：`TinyShell-1.4.4.exe`
- 大小：1,284,608 B
- SHA-256：`20b5c16989f1197648c4cdf87c4ff3ab849735024999b2361175b8604508165c`

## 实际界面验证

将 1.4.4 exe 与带 `updateUrl=https://wj5666619.github.io/TinyShell/latest.json` 的 `app.json` 放在同一目录，启动后点击页脚“检查更新”，弹窗返回：

```
当前已是最新版本 v1.4.4。
```

说明清单请求、JSON 解析和版本比较均已完成，更新检查链路恢复。

实际 1.4.4 首页截图（1936×1048，页脚 `v1.4.4`，6 张卡片图标均已渲染）：

![小壳 1.4.4 首页](home-1.4.4.png)

## 对 1.4.3 用户的说明

1.4.3 自身缺少 TLS 1.2 设置，在默认 TLS 不支持 1.2 的系统上无法自动检查到 1.4.4；需要手动下载 1.4.4 覆盖安装。从 1.4.4 起自动更新恢复。
