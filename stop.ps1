# Stops the collector and the snake that were started from this folder, and nothing else.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -and $_.CommandLine.Contains($here) -and ($_.Name -in 'pythonw.exe','python.exe','SnakeHud.exe') } |
  ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
# hud.json holds session titles; the collector writes it again at the next start
Remove-Item -LiteralPath (Join-Path $here 'hud.json'), (Join-Path $here 'hud.json.tmp') -Force -ErrorAction SilentlyContinue
exit 0
