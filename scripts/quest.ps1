# Помощник тестировщика Quest: проверка связи, установка, запуск, журнал, отчёт и сравнение запусков.
# Полная последовательность: pwsh scripts/quest.ps1 All
param(
    [Parameter(Position = 0)][ValidateSet('Check', 'Install', 'Start', 'Log', 'Report', 'Analyze', 'Compare', 'All')][string]$Command = 'Check',
    [string]$Apk,
    [string]$Adb,
    [string]$First,
    [string]$Second
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
$package = 'com.symphonyvr.game'
$reports = "$root/QuestReports"

function Find-Adb {
    if ($Adb) { return $Adb }
    $found = Get-Command adb -ErrorAction SilentlyContinue
    if ($found) { return $found.Source }
    $unity = Get-Item "$env:ProgramFiles/Unity/Hub/Editor/*/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe" -ErrorAction SilentlyContinue | Select-Object -Last 1
    if ($unity) { return $unity.FullName }
    Write-Error 'adb не найден. Установите Android Platform Tools или укажите путь: -Adb C:\platform-tools\adb.exe'
}

function Invoke-Adb([string[]]$Arguments) {
    $output = & $script:adbPath @Arguments 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { Write-Error "adb $($Arguments -join ' '): $($output -join "`n")" }
    $output
}

function Test-Headset {
    $script:adbPath = Find-Adb
    Write-Output "adb: $script:adbPath"
    # Служба adb запускается отдельно: иначе она удерживает вывод этого окна и команда не завершается.
    (Start-Process $script:adbPath 'start-server' -WindowStyle Hidden -PassThru).WaitForExit(20000) | Out-Null
    $devices = @(Invoke-Adb 'devices' | Where-Object { $_ -match "`t" })
    if ($devices.Count -eq 0) { Write-Error 'Шлем не найден. Включите режим разработчика, подключите кабель USB и наденьте шлем.' }
    if ($devices.Count -gt 1) { Write-Error 'Подключено несколько устройств. Оставьте только шлем.' }
    if ($devices[0] -match 'unauthorized') { Write-Error 'Наденьте шлем и разрешите отладку по USB в появившемся окне.' }
    if ($devices[0] -notmatch "`tdevice") { Write-Error "Шлем не готов: $(($devices[0] -split "`t")[1])" }
    $model = (Invoke-Adb 'shell', 'getprop', 'ro.product.model') -join ''
    $system = (Invoke-Adb 'shell', 'getprop', 'ro.build.version.release') -join ''
    Write-Output "Устройство: $model, Android $system"
    if ($model -notmatch 'Quest') { Write-Warning 'Это не похоже на Quest.' }
}

function Install-Game {
    if (-not $Apk) { $script:Apk = "$root/Builds/Quest/SymphonyVR.apk" }
    if (-not (Test-Path $Apk)) { Write-Error "Нет файла $Apk. Соберите его: pwsh scripts/build.ps1 -Target Quest" }
    Write-Output "Установка: $Apk, SHA-256 $((Get-FileHash $Apk).Hash)"
    Invoke-Adb 'install', '-r', $Apk
}

function Start-Game {
    Invoke-Adb 'logcat', '-c'
    Invoke-Adb 'shell', 'monkey', '-p', $package, '-c', 'android.intent.category.LAUNCHER', '1' | Out-Null
    Start-Sleep 3
    $process = & $script:adbPath shell pidof $package
    if (-not $process) { Write-Error 'Приложение закрылось сразу после запуска. Сохраните журнал: pwsh scripts/quest.ps1 Log' }
    Write-Output 'Игра запущена. Наденьте шлем и выберите «Диагностика Quest».'
}

function Save-Report([switch]$LogOnly) {
    $folder = "$reports/$(Get-Date -Format 'yyyyMMdd-HHmmss')"
    New-Item -ItemType Directory -Force $folder | Out-Null
    # Только сообщения Unity и аварийные записи: в общем журнале шлема бывают личные сведения.
    Invoke-Adb 'logcat', '-d', '-s', 'Unity:V', 'AndroidRuntime:E', 'DEBUG:F', 'libc:F' | Set-Content "$folder/logcat.txt" -Encoding utf8
    if (-not $LogOnly) {
        $names = @(& $script:adbPath shell ls "/sdcard/Android/data/$package/files" 2>$null | ForEach-Object { "$_".Trim() } | Where-Object { $_ -match '^(diagnostics-[\w-]+|last-replay)\.json$' })
        if ($names -notmatch '^diagnostics') { Write-Warning 'Отчёта диагностики ещё нет. Пройдите «Диагностика Quest» в игре.' }
        foreach ($name in $names) { Invoke-Adb 'pull', "/sdcard/Android/data/$package/files/$name", "$folder/$name" | Out-Null }
    }
    Compress-Archive "$folder/*" "$folder.zip" -Force
    Write-Output "Сохранено: $folder.zip"
    $last = Get-ChildItem $folder -Filter 'diagnostics-*.json' | Sort-Object Name | Select-Object -Last 1
    if ($last) { Show-Report $last.FullName }
}

function Get-LastReports([int]$Count) {
    @(Get-ChildItem $reports -Recurse -Filter 'diagnostics-*.json' -ErrorAction SilentlyContinue | Sort-Object Name -Unique | Select-Object -Last $Count)
}

function ConvertTo-Status([string]$Value) {
    switch ($Value) { 'Passed' { 'PASS' } 'Failed' { 'FAIL' } 'Blocked' { 'BLOCKED' } default { 'NOT RUN' } }
}

function Show-Report([string]$Path) {
    $r = Get-Content $Path -Raw -Encoding utf8 | ConvertFrom-Json
    Write-Output "`nОтчёт: $Path"
    Write-Output "Версия $($r.environment.app), $($r.environment.device), экран $($r.environment.refreshRate) Гц"
    $r.checks | ForEach-Object { [pscustomobject]@{ Проверка = $_.id; Итог = ConvertTo-Status $_.status; Подробности = $_.details } } | Format-Table -Wrap | Out-String -Width 160 | Write-Output
    $passed = @($r.checks | Where-Object status -eq 'Passed').Count
    Write-Output "Пройдено $passed из $(@($r.checks).Count), ошибок в журнале игры: $(@($r.errors).Count)"
}

function Compare-Reports([string]$Old, [string]$New) {
    $a = Get-Content $Old -Raw -Encoding utf8 | ConvertFrom-Json
    $b = Get-Content $New -Raw -Encoding utf8 | ConvertFrom-Json
    Write-Output "Было:  $Old (версия $($a.environment.app))`nСтало: $New (версия $($b.environment.app))"
    $rows = foreach ($check in $b.checks) {
        $before = $a.checks | Where-Object id -eq $check.id
        $from = ConvertTo-Status $before.status; $to = ConvertTo-Status $check.status
        [pscustomobject]@{ Проверка = $check.id; Было = $from; Стало = $to; Изменение = if ($from -eq $to) { '' } elseif ($to -eq 'PASS') { 'лучше' } elseif ($from -eq 'PASS') { 'ХУЖЕ' } else { 'иначе' }; 'Подробности было' = $before.details; 'Подробности стало' = $check.details }
    }
    $rows | Format-Table -Wrap | Out-String -Width 200 | Write-Output
    if ($rows.Изменение -contains 'ХУЖЕ') { Write-Warning 'Есть ухудшения.' }
}

switch ($Command) {
    'Check' { Test-Headset }
    'Install' { Test-Headset; Install-Game }
    'Start' { Test-Headset; Start-Game }
    'Log' { Test-Headset; Save-Report -LogOnly }
    'Report' { Test-Headset; Save-Report }
    'Analyze' {
        $file = if ($First) { $First } else { (Get-LastReports 1).FullName }
        if (-not $file) { Write-Error 'Отчётов нет. Сначала: pwsh scripts/quest.ps1 Report' }
        Show-Report $file
    }
    'Compare' {
        if (-not $First -or -not $Second) {
            $last = Get-LastReports 2
            if ($last.Count -lt 2) { Write-Error 'Нужно два отчёта. Укажите их: -First старый.json -Second новый.json' }
            $First = $last[0].FullName; $Second = $last[1].FullName
        }
        Compare-Reports $First $Second
    }
    'All' {
        Test-Headset; Install-Game; Start-Game
        Read-Host 'Пройдите «Диагностика Quest» в шлеме до слова «Готово», затем нажмите Enter здесь'
        Save-Report
    }
}
