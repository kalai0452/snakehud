# "autostart.ps1 on" starts SnakeHUD when you sign in to Windows; "off" undoes it.
param([ValidateSet('on','off')][string]$Mode = 'on')
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$link = Join-Path ([Environment]::GetFolderPath('Startup')) 'SnakeHUD.lnk'
if ($Mode -eq 'off') { if (Test-Path -LiteralPath $link) { Remove-Item -LiteralPath $link }; exit 0 }
$s = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
$s.TargetPath = 'powershell.exe'
$s.Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$here\run-hud.ps1`""
$s.WorkingDirectory = $here
$s.WindowStyle = 7
$s.Save()
