# 移除中英快譯小幫手。「中英快譯」頁面請從 Claude 桌面版另外解除安裝。
param([string]$Destination = (Join-Path $env:USERPROFILE 'InputTranslator'))
$running = Get-Process InputTranslator -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($Destination, [StringComparison]::OrdinalIgnoreCase) }
if ($running) { Write-Host '小幫手正在執行。請先在「中英快譯」視窗按「暫停」或關閉它，再重新執行。' -ForegroundColor Yellow; exit 1 }
if (-not (Test-Path $Destination)) { Write-Host '沒有找到已安裝的小幫手。'; exit 0 }
Remove-Item $Destination -Recurse -Force
Remove-Item (Join-Path ([IO.Path]::GetTempPath()) 'InputTranslator.log') -ErrorAction SilentlyContinue
Write-Host "已移除 $Destination" -ForegroundColor Green
