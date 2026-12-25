# "mode.ps1 pet" = just a snake on the screen; "mode.ps1 watch" = it watches Claude Code. Other settings are kept.
param([Parameter(Mandatory = $true)][ValidateSet('pet','watch')][string]$Mode)
$ErrorActionPreference = 'Stop'
$file = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'hud-settings.json'
$s = if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file -Raw | ConvertFrom-Json } else { New-Object PSObject }
$s | Add-Member -NotePropertyName pet -NotePropertyValue ($Mode -eq 'pet') -Force
[IO.File]::WriteAllText($file, ($s | ConvertTo-Json))
