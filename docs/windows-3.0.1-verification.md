# Windows 3.0.1 构建与校验记录

日期：2026-12-12　提交：`1060261`（含 `75c326e` 缩放修复、`96da388` 版本号）

## 一、改了什么（源码层）

| 文件 | 改动 |
| --- | --- |
| `src/TinyShell/ToolCatalog.cs` | `Compat.Clamp(tool.Zoom.Value, 0.5, 2.0)`（原上限 3.0） |
| `src/TinyShell/TinyShell.csproj` | `Version` → `3.0.1`，`FileVersion` → `3.0.1.0` |
| `docs/comparison.md` | 5.20 MB → 实际值（3 处）；状态改「封版（3.0.1 后不再更新）」 |
| `.gitignore` | 追加 `app/offline/` |
| `docs/site-3.0.0-top.png` | 删除（无引用） |

对齐后的三处口径：加载夹值 0.5–2.0、保存校验 0.5–2.0、下拉 50%–200%。此前 2.1–3.0 的卡片会出现「能打开、改任何字段都报错」。

## 二、怎么构建的

打包机（`D:\myq\TinyShell`）本次不可访问，改用仓库自带的 GitHub Actions：

- 工作流 `build`（`.github/workflows/ci.yml`），`windows-latest`，dotnet `10.0.x` 驱动 `./build.ps1`，产物以 artifact `TinyShell` 上传（`dist/TinyShell.exe`、`tools.json`、`app.json`）。
- `75c326e`、`96da388`、`1060261` 三次构建均 success；取 `1060261` 的 artifact（5,124,252 B）解出 exe。
- 一键包在 Linux 侧用 `zip -9` 现场打包。

## 三、核对结果

| 项 | 值 |
| --- | --- |
| exe 大小 | 5,465,088 B（5.21 MB） |
| FileVersion | `3.0.1.0` |
| ProductVersion | `3.0.1+106026198285b0b7eece35f2e8efa5b526c98c2d`（带提交号，说明确实由该源码构建） |
| exe SHA-256 | `3388839bc1b248f459328163e4bbd29f401c71aca954792b135a41eb4ee9f253` |
| zip 大小 | 5,118,046 B |
| zip SHA-256 | `c46bfa079c93bf8138353e3562c00f1687a8ea2a9b00cb66e16fba5a5194f473` |
| `latest.json` | `version=3.0.1`、`size=5465088`、`sha256` 同上，`downloadUrls` 指向 `v3.0.1` |

体积从 3.0.0 的 5,468,672 B 变为 5,465,088 B（-3,584 B），与「只改一个夹值常量 + 版本号」相符。

## 四、没做到的

- 没有在 Windows 上双击运行这版 exe 做界面回归（打包机不可用）。修复点属于单值边界调整，逻辑路径与 3.0.0 完全一致，风险集中在「2.1–3.0 的卡片现在会被夹到 2.0」这一步预期行为。
- 升级链未实机演练：`IsNewer("3.0.1","3.0.0")` 为真、`IsNewer("3.0.1","3.0.1")` 为假，清单侧的判断已核对，运行时行为沿用 3.0.0 的同一段代码。
- exe 未做 Authenticode 签名（与历史版本一致，`scripts/sign-windows.ps1` 未执行）。

## 五、后续

打包机恢复后建议补一次：`git pull` → `build.ps1` → 打开一张手写 `zoom: 2.5` 的卡片，确认打开值为 2.0 且改字段能保存。若 CI 构建与本地构建哈希不同属正常（时间戳差异），以本地构建为最终校验依据。
