# 安裝（或更新）中英快譯小幫手。請在解壓縮後的資料夾裡執行。
param([string]$Destination = (Join-Path $env:USERPROFILE 'InputTranslator'))
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'InputTranslator.exe'
if (-not (Test-Path $exe)) { Write-Host '找不到 InputTranslator.exe，請先把 zip 解壓縮，再從解壓縮的資料夾執行。' -ForegroundColor Red; exit 1 }

$running = Get-Process InputTranslator -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($Destination, [StringComparison]::OrdinalIgnoreCase) }
if ($running) { Write-Host '小幫手正在執行。請先在「中英快譯」視窗按「暫停」，再重新執行安裝。' -ForegroundColor Yellow; exit 1 }

New-Item -ItemType Directory -Force $Destination | Out-Null
# 舊版的元件檔，新版已合併成單一 exe
foreach ($old in 'InputTranslator.dll', 'InputTranslator.deps.json', 'InputTranslator.runtimeconfig.json', 'InputTranslator.pdb') {
  Remove-Item (Join-Path $Destination $old) -ErrorAction SilentlyContinue
}
Copy-Item $exe $Destination -Force
Unblock-File (Join-Path $Destination 'InputTranslator.exe')
Write-Host "已安裝到 $Destination" -ForegroundColor Green
Write-Host '接著打開「中英快譯」，按「啟用」（已啟用的話按「暫停」再按「啟動」）。'
