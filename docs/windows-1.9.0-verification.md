# Windows 1.9.0 验证记录

日期：2026-12-08

## 构建

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

产物：`dist/TinyShell.exe`

- 大小：5,405,696 B
- SHA-256：`593fef494646991bdd25ddf059cf5ed9486b387d9cf95351b3c79518082145ce`
- 发布副本：`docs/downloads/TinyShell-1.9.0.exe` / `.bin`
- 一键包：`docs/downloads/TinyShell-1.9.0.zip`（5,105,241 B，SHA-256 `682C99AC34ACB150D896E2C297AEA7C8755A507DD68F6401055BF5BF1832F6F5`）

## 一键建卡

`window.tiny.probeUrl(url)` 实测：

| 地址 | 结果 |
| --- | --- |
| `https://example.com` | `name=Example Domain`，`icon=https://example.com/favicon.ico`，`ok=true` |
| `https://www.bilibili.com` | 标题、说明、`https://i0.hdslb.com/bfs/static/jinkela/long/images/512.png`，`ok=true` |
| `https://www.baidu.com` | 标题为空，回退 `baidu.com`，`icon=https://www.baidu.com/favicon.ico`，`ok=true` |

添加工具弹窗截图：`docs/windows-1.9-probe.png`。

## 权限与隐私

- 默认七项（摄像头、麦克风、剪贴板、通知、定位、传感器、其他）均为 `ask`。
- 设置 `camera=allow`、`microphone=deny` 后写入并回读一致。
- 首页权限模态正确显示「允许 / 拒绝」选中态。
- `notifications=allow` 后，在 Tinypng 页面执行 `Notification.requestPermission()` 返回 `granted`。

权限模态截图：`docs/windows-1.9-permissions.png`。

## 手机扫码

- `window.tiny.toolQr('caoliao')` 返回 `{ name, payload, dataUri }`。
- 生成 PNG 12,880 B，尺寸 360×360。
- 用宿主 `labScan` 解码，得到同一份 `tinyshell.tool` JSON：

```json
{"type":"tinyshell.tool","version":1,"name":"草料二维码","description":"生成、解码、批量制作二维码","url":"https://cli.im/","color":"#4F9BFF","icon":""}
```

- 首页右键菜单出现「手机扫码添加」；点击后弹窗显示二维码、名称、地址和「复制二维码内容」。

截图：`docs/windows-1.9-qr.png`；1.9.0 首页：`docs/windows-1.9.0.png`。

## 边界

- 权限策略是全局的，没有按工具单独覆盖。
- 扫码弹窗只编码工具地址与卡片信息，不含 Cookie、登录态或密码。
