# 在開始選單建立「Claude (ClaudeShell)」捷徑,點了就以注入模式啟動 Claude
$root = Split-Path -Parent $PSScriptRoot
$node = (Get-Command node -ErrorAction Stop).Source
$launcher = Join-Path $root 'dist\launcher.js'
if (-not (Test-Path $launcher)) { Write-Error '找不到 dist\launcher.js,請先執行 npm run build'; exit 1 }

$lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'Claude (ClaudeShell).lnk'
$ws = New-Object -ComObject WScript.Shell
$s = $ws.CreateShortcut($lnk)
$s.TargetPath = $node
$s.Arguments = "`"$launcher`""
$s.WorkingDirectory = $root
$s.WindowStyle = 7  # 最小化
$icon = Get-ChildItem "$env:ProgramFiles\WindowsApps\Claude_*\app\claude.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($icon) { $s.IconLocation = $icon.FullName }
$s.Save()
Write-Host "已建立捷徑:$lnk"
