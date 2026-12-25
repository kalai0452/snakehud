# "autostart.ps1 on" starts SnakeHUD when you sign in to Windows; "off" undoes it.
param([ValidateSet('on','off','menu','nomenu')][string]$Mode = 'on')
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$folder = if ($Mode -like '*menu') { 'Programs' } else { 'Startup' }     # Programs = the Start menu
$link = Join-Path ([Environment]::GetFolderPath($folder)) 'SnakeHUD.lnk'
if ($Mode -in 'off','nomenu') { if (Test-Path -LiteralPath $link) { Remove-Item -LiteralPath $link }; exit 0 }
$s = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
$s.TargetPath = 'powershell.exe'
$s.Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$here\run-hud.ps1`""
$s.WorkingDirectory = $here
$s.WindowStyle = 7
$s.Save()
