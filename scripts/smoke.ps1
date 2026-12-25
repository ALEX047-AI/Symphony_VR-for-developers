# Проверка собранной Windows-версии: робот проходит игру событиями клавиатуры.
# Сначала композиция целиком (одна, чтобы измерения кадров были честными), затем режимы и творчество одновременно.
# Снимки для сайта и документов: smoke.ps1 -Parts look -Photo (1920x1080, без подстройки размера картинки).
param([string]$Exe, [string[]]$Parts = @('song', 'modes', 'create'), [switch]$Photo)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
if (-not $Exe) { $Exe = "$root/Builds/Windows/SymphonyVR.exe" }
if (-not (Test-Path $Exe)) { Write-Error "Нет сборки: $Exe" }
$failed = 0
$width, $height = if ($Photo) { 1920, 1080 } else { 1280, 720 }
$extra = if ($Photo) { '-photo', '-popupwindow' } else { @() }

function Start-Part([string]$Part) {
    $folder = "$root/Logs/smoke/$Part"
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    Start-Process $Exe -PassThru -ArgumentList (@('-smoke', "`"$folder`"", '-part', $Part, '-screen-fullscreen', '0', '-screen-width', $width, '-screen-height', $height, '-logFile', "`"$root/Logs/smoke-$Part.log`"") + $extra)
}

function Wait-Part([string]$Part, $Game) {
    if (-not $Game.WaitForExit(150000)) { $Game.Kill(); Write-Output "$Part`: не завершилась за 150 с"; $script:failed++; return }
    $result = "$root/Logs/smoke/$Part/smoke.txt"
    if (Test-Path $result) { Get-Content $result } else { Write-Output "$Part`: нет результата, журнал Logs/smoke-$Part.log" }
    if ($Game.ExitCode -ne 0) { $script:failed++ }
}

if ($Parts -contains 'song') { Wait-Part 'song' (Start-Part 'song') }
$rest = $Parts | Where-Object { $_ -ne 'song' } | ForEach-Object { [pscustomobject]@{ Part = $_; Game = (Start-Part $_) } }
$rest | ForEach-Object { Wait-Part $_.Part $_.Game }
exit [int]($failed -gt 0)
