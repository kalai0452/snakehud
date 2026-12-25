# Starts SnakeHUD: builds it if the program is missing, starts the collector and the snake, then exits.
# Both have their own single-instance lock, so running this twice does no harm. The collector restarts a snake that died.
# START.cmd, INSTALL.cmd and the Startup shortcut (autostart.ps1) come in through this file.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $here 'snake\SnakeHud.exe'
if (-not (Test-Path -LiteralPath $exe)) {
  $ErrorActionPreference = 'Continue'
  & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'snake\build.ps1') *>&1 | Out-File (Join-Path $here 'build.log') -Encoding utf8
  if (-not (Test-Path -LiteralPath $exe)) { Write-Error "Snake HUD build failed, see $here\build.log"; exit 1 }
  $ErrorActionPreference = 'Stop'
}
$settings = Join-Path $here 'hud-settings.json'
$pet = (Test-Path -LiteralPath $settings) -and (Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json).pet
if (-not $pet) { Start-Process pythonw -ArgumentList '-I', "`"$here\collector.py`"" -WindowStyle Hidden }
Start-Process -FilePath $exe -WorkingDirectory $here
