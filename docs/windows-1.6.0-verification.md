# Windows 1.6.0 验证记录

日期：2026-12-07
版本：Windows 1.6.0
类型：实验室功能版

## 新增范围

8 个功能共用 `app/tools/lab/index.html`，每张卡片按 `window.tiny.getTool().id` 进入自己的分区：

| 卡片 id | 功能 | 宿主入口 |
| --- | --- | --- |
| `lab-lan` | 局域网快传 | `StartLan` / `StopLan` |
| `lab-whisper` | 语音转文字 | `TranscribeAsync` |
| `lab-hardware` | 硬件监控 | `GetHardware` |
| `lab-qr` | 扫码识别 | `ScanBarcode` |
| `lab-api` | API 调试 | `HttpRequestAsync` |
| `lab-syncthing` | Syncthing | `SyncthingStatus` / `StartSyncthing` / `StopSyncthing` |
| `lab-tts` | 朗读 | `GetVoices` / `Speak` / `StopSpeak` |
| `lab-ollama` | 本地 AI | `OllamaModelsAsync` / `OllamaChatAsync` |

## 构建

```text
dotnet build src/TinyShell/TinyShell.csproj -c Release --no-restore
已成功生成。0 个警告，0 个错误。
```

发布：

```text
pwsh -File build.ps1 -OutDir dist-160
TinyShell.exe 1,669,120 B
```

## 端到端验证

### 局域网快传

单独反射加载 `TinyShell.exe` 的 `LabService`，选 `docs` 目录、端口 8765：

```text
start: {"running":true,"url":"http://192.168.1.20:8765/?k=35187837","port":8765,...}
PUT: OK
download: hello tinyshell
stop: {"running":false}
```

根页返回 10,516 B；`PUT` 写入 `smoke.txt`，再 `GET /download` 读回 `hello tinyshell`。测试后删除 `smoke.txt`。

### 硬件监控

```text
cpuName: Intel(R) Core(TM) i5-14600KF
memTotal: 34,127,572,992
memPercent: 51.0
uptimeMinutes: 301
```

显卡 RTX 5060 Ti、C/D 固定磁盘容量正常；页面截图 `docs/windows-1.6.0.png`。

### 扫码识别

用 ZXing 生成指向 `https://wj5666619.github.io/TinyShell/` 的 QR，再交给 `ScanBarcode`：

```text
{"ok":true,"text":"https://wj5666619.github.io/TinyShell/","format":"QR_CODE","points":4}
```

### 朗读

```text
voices: Microsoft Huihui Desktop (zh-CN), Microsoft Zira Desktop (en-US)
speak: {"speaking":true}
stopSpeak: {"speaking":false}
```

页面截图 `docs/windows-1.6.0-tts.png`。

### API 代理

```text
GET https://example.com/ → status 200，响应体 577 B
```

说明宿主 `HttpClient` 能绕过网页 CORS；页面截图未单独保存，接口返回结构在 `LabService.HttpRequestAsync`。

### Ollama 未启动路径

```text
HttpRequestException 发送请求时出错。
```

页面显示「还没有读取模型」与安装入口，不弹崩溃框；截图 `docs/windows-1.6.0-ai.png`。

### Whisper / Syncthing 未安装路径

页面显示约定目录与安装提示，不自动下载，不误报成功。实际安装后的调用未在本轮验证。

## 旧工具库升级

本机旧库 6 张卡（caoliao、tinypng、excalidraw、photopea、timer、notes）。启动 1.6.0 后自动补进 8 张 lab 卡，数量变为 14；写入 `lab-tools-1.6` 标记。原库备份为 `tools.json.bak-1.6`。

## 发布版验收

直接运行 `dist-160\TinyShell.exe`（不带 `--app`、不带 `--tools`），首页显示：

- 14 个工具
- 4 在线 / 10 本地
- 8 张实验室卡片
- 页脚 `v1.6.0`

截图 `docs/windows-1.6.0.png`。

## 产物

```text
TinyShell-1.6.0.exe  1,669,120 B
SHA-256 0a9859ec1d16037e367665c4c8853f1ff52bc41ca017c4ff0454ed30af84882e
TinyShell-1.6.0.zip  1,411,343 B
SHA-256 dbfd3535366ba32f234a4a96690aeb5e64e17a0fbcb5a2e333e3c31a0068a2da
```

## 已知边界

- 8 项只在 Windows 宿主实现，Android / iOS / Tauri 无 `lab*` 桥接。
- 局域网为自有 HTTP 服务，不是 LocalSend 协议；扫码只支持图片；TTS 为 SAPI。
- Whisper / Syncthing / Ollama 需用户自行安装，未做自动下载。
- 未做 Authenticode 签名，首次运行可能触发 SmartScreen。

