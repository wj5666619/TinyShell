# Windows 3.0.1 发布说明（2026-12-12）

3.0.1 是封版之后的补丁，只修问题，不加功能。

## 修了什么

**卡片缩放越界后改不了。** 加载 `tools.json` 时缩放夹在 0.5–3.0，但编辑器保存校验是 0.5–2.0、下拉最大 200%。于是一张 `zoom` 落在 2.1–3.0 的卡片（手工写的，或旧客户端留下的）能正常打开，可一改标题、网址、颜色就弹「缩放范围是 0.5 到 2.0」，等于锁死。这版加载时直接把值夹到 0.5–2.0，三处口径一致，卡片恢复正常编辑。

**文档数字对不上。** 对比文档三处体积还写着 5.20 MB，状态栏还写着「活跃，个人维护」，都改成现状。

**仓库卫生。** 运行时缓存目录 `app/offline/` 进 `.gitignore`；删掉一张没人引用的站点截图。

## 下载

| 文件 | 大小 | SHA-256 |
| --- | --- | --- |
| `TinyShell-3.0.1.exe` | 5,465,088 B（5.21 MB） | `3388839bc1b248f459328163e4bbd29f401c71aca954792b135a41eb4ee9f253` |
| `TinyShell-3.0.1.zip` | 5,118,046 B | `c46bfa079c93bf8138353e3562c00f1687a8ea2a9b00cb66e16fba5a5194f473` |

- 站点：<https://wj5666619.github.io/TinyShell/downloads/TinyShell-3.0.1.exe>
- Release：<https://github.com/wj5666619/TinyShell/releases/tag/v3.0.1>
- 清单：<https://wj5666619.github.io/TinyShell/latest.json>（`version` 已为 `3.0.1`，3.0.0 点「检查更新」会提示有新版本）

## 构建说明

exe 来自仓库自带的 CI（`build` 工作流，windows-latest，.NET Framework 4.8 + `build.ps1`），由 `3.0.1` 源码干净构建，PE 头里 FileVersion 是 `3.0.1.0`、ProductVersion 带提交 `1060261`。打包机这次不可用，所以没有在 Windows 上再点一遍界面；源码改动、清单数值与哈希都已逐项核对，过程记在 [windows-3.0.1-verification.md](windows-3.0.1-verification.md)。升级覆盖安装即可，`tools.json`、登录态与设置都在原位。

## 边界

功能仍然冻结。后续只接受 Bug 与使用反馈类修复，新能力请 fork 自己做。
