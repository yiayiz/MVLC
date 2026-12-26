# MVLC build / publish script
# Usage:
#   powershell -ExecutionPolicy Bypass -File build.ps1
#   powershell -ExecutionPolicy Bypass -File build.ps1 -Version 1.0 -Force
# Output: ..\EXE\v<version>\MVLC.exe (self-contained folder with mpv runtime)

[CmdletBinding()]
param(
    [string]$Version = "",
    [switch]$Force
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$appInfoPath = Join-Path $root "Services\AppInfo.cs"
$appInfo = Get-Content $appInfoPath -Raw -Encoding UTF8

if (-not $Version) {
    if ($appInfo -match 'Version\s*=\s*"([^"]+)"') {
        $Version = $Matches[1]
    } else {
        throw "Cannot detect version from AppInfo.cs"
    }
}

$mvlcRoot = Split-Path -Parent $root
$outDir = Join-Path $mvlcRoot "EXE\v$Version"

if (Test-Path $outDir) {
    if (-not $Force) {
        throw "Output folder already exists: $outDir (use -Force to overwrite)"
    }
    Remove-Item $outDir -Recurse -Force
}

Write-Host "[1/3] Publishing v$Version -> $outDir"
New-Item -ItemType Directory -Path $outDir | Out-Null
& dotnet publish (Join-Path $root "MVLC.csproj") -c Release -r win-x64 --no-self-contained -o $outDir --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

Write-Host "[2/3] Copying mpv runtime"
Copy-Item (Join-Path $root "third_party\mpv") (Join-Path $outDir "mpv") -Recurse -Force

Write-Host "[3/3] Done: $outDir"
Get-ChildItem $outDir | Select-Object Name, Length | Format-Table -AutoSize
