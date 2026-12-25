# Запуск тестов ядра и CLI без .NET SDK: нужен только PowerShell 7.
# Примеры:  pwsh scripts/test-local.ps1
#           pwsh scripts/test-local.ps1 -Cli generate, build/content
param([string[]]$Cli)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
$dirs = @("$root/Assets/Symphony/Core")
$dirs += if ($Cli) { "$root/tools/SymphonyCli" } else { "$root/Assets/Symphony/Tests/EditMode", "$root/scripts/local/NUnitShim.cs" }
$files = Get-ChildItem $dirs -Filter *.cs -File | ForEach-Object FullName
Add-Type -Path $files -CompilerOptions '/langversion:9', '/optimize+' -IgnoreWarnings -WarningAction SilentlyContinue
$code = if ($Cli) { [SymphonyVR.Cli.Program]::Main($Cli) } else { [NUnit.Framework.Runner]::Run() }
exit $code
