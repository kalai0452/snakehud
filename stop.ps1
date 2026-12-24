# Stops the collector and the snake that were started from this folder, and nothing else.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -and $_.CommandLine.Contains($here) -and ($_.Name -in 'pythonw.exe','python.exe','SnakeHud.exe') } |
  ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
