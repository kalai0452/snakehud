# Builds SnakeHud.exe with the C# compiler that ships with Windows (C# 5). Nothing to install.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
$sources = @(Get-ChildItem -LiteralPath $here -Filter *.cs | ForEach-Object { $_.FullName })
$out = Join-Path $here 'SnakeHud.exe'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /unsafe /warn:4 "/win32manifest:$here\app.manifest" /r:System.Drawing.dll /r:System.Windows.Forms.dll "/r:$wpf\UIAutomationClient.dll" "/r:$wpf\UIAutomationTypes.dll" "/r:$wpf\WindowsBase.dll" "/out:$out" $sources
if ($LASTEXITCODE -ne 0) { Write-Error "build failed"; exit 1 }
Write-Output "built $out"
