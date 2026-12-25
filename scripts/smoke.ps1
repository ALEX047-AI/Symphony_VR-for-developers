# Проверка собранной Windows-версии: робот проходит игру событиями клавиатуры.
# Сначала композиция целиком (одна, чтобы измерения кадров были честными), затем режимы и творчество одновременно.
param([string]$Exe, [string[]]$Parts = @('song', 'modes', 'create'))
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
if (-not $Exe) { $Exe = "$root/Builds/Windows/SymphonyVR.exe" }
if (-not (Test-Path $Exe)) { Write-Error "Нет сборки: $Exe" }
$failed = 0

function Start-Part([string]$Part) {
    $folder = "$root/Logs/smoke/$Part"
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    Start-Process $Exe -PassThru -ArgumentList '-smoke', "`"$folder`"", '-part', $Part, '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720', '-logFile', "`"$root/Logs/smoke-$Part.log`""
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
