# 產生可發布的 zip：內含 .NET 執行環境，同事不必另外安裝。
param([string]$Version = '1.0.0')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist 'InputTranslator'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory $stage | Out-Null

dotnet publish (Join-Path $root 'helper\InputTranslator.csproj') -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:Version=$Version `
  -o $stage --nologo
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish 失敗' }

Copy-Item (Join-Path $root 'install.ps1'), (Join-Path $root 'uninstall.ps1'), (Join-Path $root 'page\index.html') $stage
$zip = Join-Path $dist "InputTranslator-$Version-win-x64.zip"
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Write-Host "完成：$zip"
