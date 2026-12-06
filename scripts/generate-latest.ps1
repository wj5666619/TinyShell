param(
    [Parameter(Mandatory = $true)]
    [string]$Tag,
    [string]$Version,
    [string]$Notes = "",
    [string]$Repo = "wj5666619/TinyShell",
    [string]$Output = "latest.json",
    [string]$Token = "",
    [string]$DownloadsDir = (Join-Path $env:TEMP ("tinyshell-manifest-" + [guid]::NewGuid().ToString("N")))
)

$ErrorActionPreference = "Stop"

if (-not $Version) {
    $Version = $Tag.TrimStart("v") -replace "-android$", "" -replace "-desktop$", "" -replace "-ios$", ""
}

$headers = @{
    Accept = "application/vnd.github+json"
    "User-Agent" = "TinyShell/manifest"
}
if ($Token) { $headers.Authorization = "Bearer $Token" }

$release = Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases/tags/$Tag" -Headers $headers
$assets = @($release.assets | Where-Object { $_.state -eq "uploaded" })
if ($assets.Count -eq 0) { throw "Release $Tag 没有已上传资产。" }

New-Item -ItemType Directory -Force -Path $DownloadsDir | Out-Null

function Find-Asset {
    param([string[]]$Patterns)
    foreach ($pattern in $Patterns) {
        $match = $assets | Where-Object { $_.name -like $pattern } | Select-Object -First 1
        if ($match) { return $match }
    }
    return $null
}

function Get-Sha256 {
    param($Asset)
    if ($Asset.digest -and $Asset.digest -match "^sha256:([a-f0-9]{64})$") {
        return $Matches[1]
    }
    $path = Join-Path $DownloadsDir $Asset.name
    if (-not (Test-Path -LiteralPath $path)) {
        Invoke-WebRequest -Uri $Asset.browser_download_url -OutFile $path -UseBasicParsing
    }
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    Remove-Item -LiteralPath $path -Force
    return $hash
}

$specs = @(
    @{ Key = "windows-x64"; Patterns = @("*-windows-setup.exe", "*-windows-portable.exe", "TinyShell.exe") },
    @{ Key = "windows-tauri-x64"; Patterns = @("*-windows-portable.exe") },
    @{ Key = "android-arm64"; Patterns = @("*.apk") },
    @{ Key = "linux-x64"; Patterns = @("*-linux-amd64.AppImage", "*.AppImage", "*.deb") },
    @{ Key = "macos-x64"; Patterns = @("*-macos-intel.dmg", "*-x64.dmg", "*.dmg") },
    @{ Key = "macos-arm64"; Patterns = @("*-macos-arm64.dmg", "*-aarch64.dmg") }
)

$platforms = [ordered]@{}
foreach ($spec in $specs) {
    $asset = Find-Asset -Patterns $spec.Patterns
    if (-not $asset) { continue }

    # 避免 macos-arm64 在只有通用 dmg 时重复占用 x64 的资产。
    if ($spec.Key -eq "macos-arm64" -and $platforms.Contains("macos-x64") -and
        $platforms["macos-x64"]["url"] -eq $asset.browser_download_url) {
        continue
    }

    $platforms[$spec.Key] = [ordered]@{
        version = $Version
        url = $asset.browser_download_url
        sha256 = Get-Sha256 -Asset $asset
        size = [int64]$asset.size
        notes = $(if ($Notes) { $Notes } elseif ($release.body) { $release.body } else { "" })
    }
}

if ($platforms.Count -eq 0) { throw "没有匹配到可写入清单的资产。" }

$windows = $platforms["windows-x64"]
$manifest = [ordered]@{
    schema = 3
    version = $Version
    updatedAt = [DateTime]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
    notes = $(if ($Notes) { $Notes } elseif ($release.body) { $release.body } else { "" })
    url = $(if ($windows) { $windows["url"] } else { $null })
    sha256 = $(if ($windows) { $windows["sha256"] } else { $null })
    size = $(if ($windows) { $windows["size"] } else { $null })
    platforms = $platforms
}
if (-not $windows) {
    $manifest.Remove("url")
    $manifest.Remove("sha256")
    $manifest.Remove("size")
}

$json = $manifest | ConvertTo-Json -Depth 8
$full = [IO.Path]::GetFullPath($Output)
$parent = Split-Path -Parent $full
if ($parent) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }
[IO.File]::WriteAllText($full, $json + [Environment]::NewLine, (New-Object Text.UTF8Encoding($false)))

"已写入 $full"
"平台：" + (($platforms.Keys) -join "、")

