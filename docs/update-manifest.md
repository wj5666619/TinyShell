# 1.0 统一更新清单

`latest.json` 从单文件变成按平台分资产。Windows 0.5 的旧清单仍能读；新客户端按 `platforms.<平台>` 取版本、地址、SHA-256 和大小。

## 格式

```json
{
  "schema": 3,
  "version": "1.0.0",
  "updatedAt": "2026-12-06T12:00:00Z",
  "notes": "统一清单",
  "platforms": {
    "windows-x64": {
      "version": "1.0.0",
      "url": "https://github.com/wj5666619/TinyShell/releases/download/v1.0.0/TinyShell-1.0.0-windows-setup.exe",
      "downloadUrls": [
        "https://cdn.jsdelivr.net/gh/wj5666619/TinyShell@main/docs/downloads/TinyShell-1.0.0.bin",
        "https://wj5666619.github.io/TinyShell/downloads/TinyShell-1.0.0.exe"
      ],
      "sha256": "…64 位小写十六进制…",
      "size": 3167461,
      "notes": "Windows 安装版"
    },
    "android-arm64": {
      "version": "1.0.0",
      "url": "https://github.com/wj5666619/TinyShell/releases/download/v1.0.0/TinyShell-1.0.0.apk",
      "sha256": "…",
      "size": 2392070
    },
    "macos-x64": { "version": "1.0.0", "url": "…dmg", "sha256": "…", "size": 8675314 },
    "macos-arm64": { "version": "1.0.0", "url": "…dmg", "sha256": "…", "size": 0 },
    "linux-x64": { "version": "1.0.0", "url": "…AppImage", "sha256": "…", "size": 83327480 }
  }
}
```

完整约束见 [`manifest.schema.json`](../manifest.schema.json)。

## 平台标识

| 标识 | 产物 | 更新方式 |
| --- | --- | --- |
| `windows-x64` | Windows 原生 0.5 的 `TinyShell.exe` | 应用内下载、校验、替换并重启 |
| `windows-tauri-x64` | Tauri 桌面壳的 `TinyShell-*-windows-portable.exe` | 下载、校验、退出替换并重启 |
| `android-arm64` | `TinyShell-*.apk` | 应用内下载、校验 SHA-256、交给系统安装器 |
| `macos-x64` | Intel DMG | 下载、校验后打开 DMG |
| `macos-arm64` | Apple Silicon DMG | 同上 |
| `linux-x64` | AppImage | 下载、校验、退出替换并重启 |
| `ios` | App Store / TestFlight | 交给系统商店，不进清单 |

`ios` 不做自更新，避免与 App Store 规则冲突。清单里可以不放 iOS 条目。

## 兼容规则

- `schema: 3` 的清单顶层仍保留 `version` / `url` / `sha256` / `size`，旧客户端读不到 `platforms` 时继续用旧字段。
- 新 Windows 客户端优先读 `platforms.windows-x64`；没有该键才回退顶层。
- 每个平台必须有自己的 `sha256` 和 `size`。只提示、不校验的条目不能用于自动更新。
- 清单本身不签名。信任来自 HTTPS、GitHub Release 和每个资产独立的 SHA-256；这写进 [`SECURITY.md`](../SECURITY.md)。
- 版本号按平台各自比较，不假设所有平台同时发布。1.0 发布时可以让所有平台同版本，也可以像 0.5/0.6.2/0.7 一样各自独立。

## 清单地址竞速

Windows 1.4.5 起支持 `updateUrls` 配置多个清单地址；1.4.7 起不再逐个等待，而是并行请求所有地址：

- 第一个返回合法清单的源直接采用，避免 Pages 或 jsDelivr 某一方慢时固定等待 12 秒。
- 1.4.8 起，清单版本低于当前版本的源会被忽略（日志 `update check source stale`），避免 CDN 分支缓存返回旧版本后提前结束检查。
- 全部源都失败时才报错，并逐项列出主机/路径与失败原因。
- 成功返回后，其它未完成请求会在后台观察异常，不阻塞主流程。

## 下载地址回退

可选的 `downloadUrls` 是该平台更新包的候选地址，按数组顺序尝试：

- 缺省时只使用 `url`，旧清单仍能升级。
- Windows 1.4.6 与 Android 0.6.6 起支持逐源下载；某个源失败后删除该源的 `.part`，再试下一个。
- Windows 1.4.7 起手动检查更新会显示下载进度窗，包含来源 `n/m`、百分比与已下载/总大小。
- 每个源下载完都校验 `size` 与 `sha256`，不通过不会覆盖旧版本；全部失败才弹窗并列出每项原因。
- 地址必须是 `https`；本机调试允许 `http://127.0.0.1` 与 `http://localhost`。
- jsDelivr 会拒绝 `.exe` 扩展名，Windows 的 jsDelivr 副本以 `.bin` 托管，内容不变；客户端按版本号命名落盘文件，不依赖 URL 后缀。

## 生成

用仓库脚本从 GitHub Release 资产生成：

```powershell
.\scripts\generate-latest.ps1 -Tag v1.0.0 -Version 1.0.0 -Output dist/latest.json
```

脚本会：

1. 读取 release 的资产列表；
2. 按 `windows-x64` → setup/portable、`android-arm64` → apk、`linux-x64` → AppImage/deb、`macos-x64` / `macos-arm64` → dmg 匹配；
3. 优先使用 GitHub 资产摘要，没有摘要时下载后本地算 SHA-256；
4. 写出顶层兼容字段和 `platforms`。

发布 1.0 时把生成的 `latest.json` 作为 Release 资产上传，并在仓库根保留一份供检查。当前根目录的 `latest.json` 是混合版本清单：Windows 1.4.8、Android 0.6.6、桌面 0.7.2，各平台独立比较版本。

## 发布后刷新 jsDelivr

Windows 1.4.5 起，Pages 主源失败时会尝试 jsDelivr。jsDelivr 的 `@main` 分支解析有缓存，发布新清单后需要主动刷新一次：

```powershell
Invoke-RestMethod 'https://purge.jsdelivr.net/gh/wj5666619/TinyShell@main/latest.json'
```

返回 `status: finished` 后，再请求 `https://cdn.jsdelivr.net/gh/wj5666619/TinyShell@main/latest.json` 确认版本号已更新。未刷新时，镜像可能仍返回上一版清单，导致只读镜像的客户端看不到新版本。


## 各客户端接入顺序

1. Windows：1.4.7 起并行请求所有清单源，1.4.8 起忽略低于当前版本的过期清单；优先读 `platforms.windows-x64`，并回退旧字段。
2. Android：0.6.6 已接入 `platforms.android-arm64`，检查更新按 Pages → jsDelivr → raw 顺序回退；下载 APK 按 `downloadUrls` 的 jsDelivr → Pages → ghfast → GitHub 顺序回退，每个源校验大小与 SHA-256 后交给系统安装器。
3. macOS / Linux：0.7.2 起桌面壳读取同一清单；Windows 便携版与 Linux AppImage 自动替换，macOS 打开 DMG，安装版不可写时回退下载页。
4. iOS：只显示 App Store / TestFlight 提示，不做自更新。

## 验收

- 旧版 Windows 0.5 对 `schema: 3` 清单仍能判断版本，读不到平台键时回退顶层。
- Android 0.6.6、桌面 0.7.2 的资产 URL、SHA-256、大小与 `latest.json` 一致。
- 删掉 `platforms.windows-x64` 后，Windows 客户端仍按顶层字段工作。
- 任一资产哈希不符时，自动更新拒绝安装。
- 清单中不出现 Cookie、密码、本机路径或窗口状态。







