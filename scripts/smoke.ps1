# Проверка собранной Windows-версии: робот проходит игру событиями клавиатуры.
# Часть input нажимает настоящие клавиши и мышь Windows, поэтому идёт отдельно; около минуты компьютер трогать нельзя.
# Сначала композиция целиком (одна, чтобы измерения кадров были честными), затем режимы и творчество одновременно.
# Снимки для сайта и документов: smoke.ps1 -Parts look -Photo (1920x1080, без подстройки размера картинки).
param([string]$Exe, [string[]]$Parts = @('input', 'song', 'modes', 'create'), [switch]$Photo)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
if (-not $Exe) { $Exe = "$root/Builds/Windows/SymphonyVR.exe" }
if (-not (Test-Path $Exe)) { Write-Error "Нет сборки: $Exe" }
$failed = 0
$width, $height = if ($Photo) { 1920, 1080 } else { 1280, 720 }
$extra = if ($Photo) { '-photo', '-popupwindow' } else { @() }

# При съёмке большое окно уходит за край экрана, чтобы не мешать работать. Проверка плавности идёт в обычном окне.
Add-Type -Name Window -Namespace Smoke -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);'
function Hide-Window($Game) {
    for ($wait = 0; $wait -lt 100 -and -not $Game.HasExited; $wait++) {
        $Game.Refresh()
        if ($Game.MainWindowHandle -ne [IntPtr]::Zero) { [Smoke.Window]::SetWindowPos($Game.MainWindowHandle, [IntPtr]1, -6000, 0, 0, 0, 0x11) | Out-Null; return }
        Start-Sleep -Milliseconds 50
    }
}

function Start-Part([string]$Part) {
    $folder = "$root/Logs/smoke/$Part"
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    $game = Start-Process $Exe -PassThru -ArgumentList (@('-smoke', "`"$folder`"", '-part', $Part, '-screen-fullscreen', '0', '-screen-width', $width, '-screen-height', $height, '-logFile', "`"$root/Logs/smoke-$Part.log`"") + $extra)
    if ($Photo) { Hide-Window $game }
    $game
}

function Wait-Part([string]$Part, $Game) {
    if (-not $Game.WaitForExit(240000)) { $Game.Kill(); Write-Output "$Part`: не завершилась за 240 с"; $script:failed++; return }
    $result = "$root/Logs/smoke/$Part/smoke.txt"
    if (Test-Path $result) { Get-Content $result } else { Write-Output "$Part`: нет результата, журнал Logs/smoke-$Part.log" }
    if ($Game.ExitCode -ne 0) { $script:failed++ }
}

foreach ($one in 'input', 'song') { if ($Parts -contains $one) { Wait-Part $one (Start-Part $one) } }
$rest = $Parts | Where-Object { $_ -notin 'input', 'song' } | ForEach-Object { [pscustomobject]@{ Part = $_; Game = (Start-Part $_) } }
$rest | ForEach-Object { Wait-Part $_.Part $_.Game }
exit [int]($failed -gt 0)
