# 小壳 Windows Authenticode 签名
# 需要一张带私钥的代码签名证书（.pfx/.p12）。证书和密码都不要提交到仓库。
#
# 用法：
#   $env:TINYSHELL_SIGN_PFX = 'C:\certs\tinyshell.pfx'
#   $env:TINYSHELL_SIGN_PASSWORD = '...'
#   .\scripts\sign-windows.ps1 -Exe dist\TinyShell.exe
#
# 未设置 TINYSHELL_SIGN_PFX 时脚本以退出码 2 结束，调用方可据此跳过签名，
# 不会生成“看起来已签名”的假产物。
[CmdletBinding()]
param(
    [string]$Exe = 'dist\TinyShell.exe',
    [string]$Pfx = $env:TINYSHELL_SIGN_PFX,
    [string]$PfxPassword = $env:TINYSHELL_SIGN_PASSWORD,
    [string]$TimestampUrl = 'https://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$exePath = if ([System.IO.Path]::IsPathRooted($Exe)) { $Exe } else { Join-Path $root $Exe }

if ([string]::IsNullOrWhiteSpace($Pfx)) {
    Write-Host '未设置 TINYSHELL_SIGN_PFX，跳过 Authenticode 签名。' -ForegroundColor Yellow
    exit 2
}
if (-not (Test-Path -LiteralPath $Pfx)) {
    throw "找不到代码签名证书：$Pfx"
}
if (-not (Test-Path -LiteralPath $exePath)) {
    throw "找不到待签名文件：$exePath"
}

$signtool = (Get-Command signtool.exe -ErrorAction SilentlyContinue).Source
if (-not $signtool) {
    $candidates = @(
        "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe",
        "$env:ProgramFiles\Windows Kits\10\bin\*\x64\signtool.exe"
    ) | ForEach-Object { Get-ChildItem $_ -ErrorAction SilentlyContinue }
    $signtool = ($candidates | Sort-Object FullName -Descending | Select-Object -First 1).FullName
}
if (-not $signtool) {
    throw '找不到 signtool.exe，请安装 Windows SDK 或 Visual Studio Build Tools。'
}

Write-Host "› 签名 $exePath"
& $signtool sign /fd SHA256 /f $Pfx /p $PfxPassword /tr $TimestampUrl /td SHA256 $exePath
if ($LASTEXITCODE -ne 0) { throw "signtool sign 失败（退出码 $LASTEXITCODE）" }

Write-Host '› 校验签名'
& $signtool verify /pa /v $exePath
if ($LASTEXITCODE -ne 0) { throw "signtool verify 失败（退出码 $LASTEXITCODE）" }

$signature = Get-AuthenticodeSignature -LiteralPath $exePath
if ($signature.Status -ne 'Valid') {
    throw "Authenticode 状态不是 Valid：$($signature.Status)"
}
$signature | Select-Object Status, StatusMessage, SignerCertificate, TimeStamperCertificate | Format-List
