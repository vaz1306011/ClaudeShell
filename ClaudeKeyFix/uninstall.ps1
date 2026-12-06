# 停止 ClaudeKeyFix 並移除開機自動執行
Get-Process ClaudeKeyFix -ErrorAction SilentlyContinue | Stop-Process
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'ClaudeKeyFix.lnk'
if (Test-Path $lnk) { Remove-Item $lnk }
Write-Host '已停止並移除開機自動執行。'
