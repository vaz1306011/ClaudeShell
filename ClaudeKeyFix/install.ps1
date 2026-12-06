# 編譯 ClaudeKeyFix,並在「啟動」資料夾建立捷徑,開機自動執行
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$out = Join-Path $here 'publish'
dotnet publish (Join-Path $here 'ClaudeKeyFix.csproj') -c Release -o $out --nologo | Out-Host
$exe = Join-Path $out 'ClaudeKeyFix.exe'

Get-Process ClaudeKeyFix -ErrorAction SilentlyContinue | Stop-Process
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'ClaudeKeyFix.lnk'
$ws = New-Object -ComObject WScript.Shell
$s = $ws.CreateShortcut($lnk)
$s.TargetPath = $exe
$s.WorkingDirectory = $out
$s.Save()
Start-Process $exe
Write-Host "已安裝並啟動。開機會自動執行:$lnk"
Write-Host '要停用:系統匣圖示按右鍵 →「啟用」取消勾選,或「結束」。'
