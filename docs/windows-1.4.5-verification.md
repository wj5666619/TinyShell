# Windows 1.4.5 校验

日期：2026-12-06

## 构建

- 项目：`src/TinyShell/TinyShell.csproj`
- 配置：Release / net48 / 单文件
- 本地构建：`dist-win-1.4.5/TinyShell.exe`
- 本地大小：1,290,240 B
- 本地 SHA-256：`aa0dc3d6cb94396ac6ddfd72a56625bfa9d168c5ed9eb398add0d36964bc5587`
- Release 构建由 GitHub Actions 重新打包，资产为 `TinyShell-1.4.5.exe`
- Release 大小：1,290,752 B
- Release SHA-256：`c6c47adb9ab0b2e684d5d399fec58cc804df092f4c036dd2646f6b29c0418309`
- 压缩包：`TinyShell-1.4.5.zip`，1,085,328 B，SHA-256 `12e905948ba8533fe987c3caad31b34bf812dd4e1dc0dd21c3a2319b760eb41b`
- 签名：`Get-AuthenticodeSignature` 仍为 `NotSigned`

## 多源回退逻辑

`UpdateChecker.CheckAsync(IReadOnlyList<string>)` 按候选地址顺序请求：

1. 成功解析清单后立即返回，并记录实际命中的 `SourceUrl` 与已尝试的地址列表。
2. 某个地址失败时写入日志，继续下一个地址。
3. 全部失败时抛 `UpdateCheckException`，消息按「host:port/path：原因」逐项列出。

`AppConfig.ResolveUpdateUrls()` 的行为：

- 先加入 `updateUrl`，再加入 `updateUrls` 中的非空项并去重。
- 显式配置了 `updateUrls` 时，尊重用户顺序，不再自动追加镜像。
- 只配置 GitHub Pages 主地址时，从 `owner.github.io/repo/file` 派生 `cdn.jsdelivr.net/gh/owner/repo@main/file` 与 `raw.githubusercontent.com/owner/repo/main/file`。

## 自动化探针

探针通过反射加载 `TinyShell.exe`，直接调用 `UpdateChecker.CheckAsync` 与 `AppConfig.ResolveUpdateUrls`。

| 场景 | 结果 |
| --- | --- |
| 主源 `http://127.0.0.1:9/latest.json` 失败，备用源 `http://127.0.0.1:8765/latest.json` 成功 | `OK version=1.4.4 source=http://127.0.0.1:8765/latest.json` |
| 两个源都失败 | 抛出 `UpdateCheckException`，逐项输出 `127.0.0.1:9/latest.json：网络错误：无法连接到远程服务器` 与 `127.0.0.1:9/other.json：网络错误：无法连接到远程服务器` |
| 仅配置 `https://wj5666619.github.io/TinyShell/latest.json` | 解析出 Pages、jsDelivr、raw 三个地址 |

## 应用内实测

测试配置把 `updateUrl` 指向 `http://127.0.0.1:9/latest.json`，`updateUrls` 第二项为 jsDelivr 线上清单。

应用日志：

```text
[2026-12-06 22:33:41.128] update check source failed: http://127.0.0.1:9/latest.json: HttpRequestException: 发送请求时出错。
[2026-12-06 22:33:42.013] update check source ok: https://cdn.jsdelivr.net/gh/wj5666619/TinyShell@main/latest.json
[2026-12-06 22:33:42.014] update check: latest is 1.4.5 via https://cdn.jsdelivr.net/gh/wj5666619/TinyShell@main/latest.json
```

页脚「检查更新」弹出：

![回退成功](windows-1.4.5-update-fallback.png)

全部源不可用时，弹窗逐项显示原因：

![全部失败](windows-1.4.5-update-failure.png)

## 未覆盖

- 更新下载仍只使用清单里的单个 `url`，没有按源回退下载；镜像只解决「清单读不到」。
- 未做 Authenticode 签名；Windows SmartScreen 仍可能提示未知发布者。
- 未在真实断网、DNS 污染和代理环境下逐项复测；本轮验证以本机拒绝连接模拟主源失败。
