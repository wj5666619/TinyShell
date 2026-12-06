# 小壳 TinyShell 打包脚本
#   1) 把 app/ 压成内置网页包 webapp.zip
#   2) 准备内置的原生 WebView2Loader.dll
#   3) 发布成单文件 exe（Costura 把托管依赖织进 exe），输出到 dist/
#
# 用法：
#   .\build.ps1                  # Release，完整打包到 dist/
#   .\build.ps1 -OutDir dist-next # 输出到别的目录（exe 正在运行时用）
#   .\build.ps1 -SkipPublish     # 只更新内置网页包
#   .\build.ps1 -Configuration Debug
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',
    [switch]$SkipPublish,
    [string]$OutDir = 'dist'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$appDir = Join-Path $root 'app'
$project = Join-Path $root 'src\TinyShell\TinyShell.csproj'
$zipPath = Join-Path $root 'src\TinyShell\webapp.zip'
$nativeDir = Join-Path $root 'src\TinyShell\native'
$dist = Join-Path $root $OutDir

if (-not (Test-Path (Join-Path $appDir 'home.html'))) {
    throw "app/home.html 不存在，没有可以打包的首页。"
}

Write-Host "› 还原依赖"
& dotnet restore $project | Out-Null
if ($LASTEXITCODE -ne 0) { throw "dotnet restore 失败" }

Write-Host "› 压缩网页目录 $appDir"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $appDir,
    $zipPath,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false)

$zipSize = [math]::Round((Get-Item $zipPath).Length / 1KB, 1)
Write-Host "  内置网页包 $zipSize KB"

Write-Host "› 准备 WebView2Loader.dll"
$loader = Get-ChildItem (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.web.webview2') `
    -Recurse -Filter 'WebView2Loader.dll' -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match 'runtimes\\win-x64\\native' } |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if (-not $loader) { throw "NuGet 缓存里找不到 win-x64 的 WebView2Loader.dll。" }

New-Item -ItemType Directory -Force -Path $nativeDir | Out-Null
Copy-Item $loader.FullName (Join-Path $nativeDir 'WebView2Loader.dll') -Force
Write-Host "  $($loader.FullName)"

if ($SkipPublish) {
    Write-Host "› 已跳过发布（-SkipPublish）" -ForegroundColor Yellow
    return
}

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Force -Path $dist | Out-Null

Write-Host "› 发布 $Configuration（net48 单文件）"
& dotnet publish $project -c $Configuration -o $dist -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败（退出码 $LASTEXITCODE）" }

$exe = Join-Path $dist 'TinyShell.exe'
if (-not (Test-Path $exe)) { throw "发布目录里没有 TinyShell.exe。" }

# 单文件分发：.config 由 SDK 自动生成，实测可以不带，删掉保持干净
$exeConfig = Join-Path $dist 'TinyShell.exe.config'
if (Test-Path $exeConfig) { Remove-Item $exeConfig -Force }

# 工具列表放在 exe 旁边，用户可以直接编辑；exe 里也内置了一份同样的列表
Copy-Item (Join-Path $root 'tools.json') (Join-Path $dist 'tools.json') -Force

# 发布配置也放一份，用户改窗口尺寸/热键/更新地址时不用拆 exe
Copy-Item (Join-Path $root 'app.json.example') (Join-Path $dist 'app.json') -Force

$leftovers = Get-ChildItem $dist -File |
    Where-Object { $_.Name -notin @('TinyShell.exe', 'tools.json', 'app.json') }
if ($leftovers) {
    Write-Warning "发布目录里还有其他文件，说明 Costura 没有把它们织进 exe：$($leftovers.Name -join ', ')"
}

$exeSize = [math]::Round((Get-Item $exe).Length / 1MB, 2)
Write-Host ""
Write-Host "› 完成：dist\TinyShell.exe  $exeSize MB" -ForegroundColor Green
Get-ChildItem $dist | Select-Object Name, Length | Format-Table -AutoSize
