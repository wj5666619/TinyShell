# 参与开发

参与本项目即表示同意遵守 [贡献者公约](CODE_OF_CONDUCT.md)。

## 环境

- Windows 10 / 11
- .NET SDK 10
- PowerShell 7

## 开发循环

```powershell
# 一次性构建
pwsh -File .\build.ps1

# 之后改页面不用重新打包
.\dist\TinyShell.exe --dev --app .\app
```

`--dev` 会打开开发者工具、允许右键菜单，并监听 `app/` 目录做热重载。

只改了 `app/` 下的内容时，也可以只更新内置包：

```powershell
pwsh -File .\build.ps1 -SkipPublish
```

## 代码约定

- C# 代码保持 `internal`，只有 `AppConfig` 对外公开（它同时也是配置结构的文档）。
- 任何平台相关的调用都集中在一个文件里，方便日后替换。
- 所有可能失败的桌面能力（托盘、热键、开机启动、更新检查）只记日志，不打断主流程；只有配置、运行库、入口文件这三类问题才弹窗。
- 日志中文即可，但要带足够定位信息（路径、原因、退出码）。
- 注释写“为什么”，不写“做了什么”。

## 提交前

```powershell
pwsh -File .\build.ps1
```

确认：

- 构建无报错，`dist` 里是 `TinyShell.exe`、`tools.json`、`app.json` 三个文件
- 示例页正常加载，右上角显示“外壳已连接”
- 新增的桌面能力已经手动验证过失败路径（比如热键被占用）
- 新增实验室能力必须在 PR 里写清外部依赖、安装路径和许可证；不能把 GPL / AGPL 代码或二进制并入 MIT 主程序

## 提交信息

`feat: 新增多窗口 API` / `fix: 热键被占用时不再重复提示` / `docs: 补充更新清单示例`
