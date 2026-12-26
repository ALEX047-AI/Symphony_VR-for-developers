# Помощник проверки Symphony VR на шлеме Quest. Работает во встроенном Windows PowerShell 5.1, ничего не ставит на компьютер.
param([ValidateSet('Install', 'Report')][string]$Do = 'Install')
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$here = $PSScriptRoot
$package = 'com.symphonyvr.game'

function Stop-Here([string]$Text) { Write-Host "`n$Text" -ForegroundColor Yellow; exit 1 }

# adb — официальная программа Google для связи с устройством. Она уже есть у тех, кто поставил Meta Quest Developer Hub или SideQuest.
function Find-Adb {
    $places = "$here\platform-tools\adb.exe", "$env:ProgramFiles\Meta Quest Developer Hub\resources\bin\adb.exe", "$env:LOCALAPPDATA\Programs\Meta Quest Developer Hub\resources\bin\adb.exe",
        "$env:APPDATA\SideQuest\platform-tools\adb.exe", "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
    foreach ($file in $places) { if (Test-Path $file) { return $file } }
    $found = Get-Command adb -ErrorAction SilentlyContinue
    if ($found) { return $found.Source }
    Stop-Here "Не найдена программа adb. Скачайте её с сайта Google: https://developer.android.com/tools/releases/platform-tools
Распакуйте архив сюда, чтобы рядом с этим файлом появилась папка platform-tools, и запустите снова.
Второй путь, без adb: перетащите файл SymphonyVR.apk в окно Meta Quest Developer Hub."
}

function Invoke-Adb([string[]]$Arguments) {
    # adb пишет обычные сообщения в поток ошибок, поэтому успех определяется кодом выхода.
    $ErrorActionPreference = 'Continue'
    $output = & $script:adb @Arguments 2>&1 | ForEach-Object { "$_" }
    if ("$output" -match 'UPDATE_INCOMPATIBLE') { Stop-Here 'В шлеме стоит версия с другой подписью. Удалите Symphony VR в библиотеке шлема и запустите файл снова.' }
    if ($LASTEXITCODE -ne 0) { Stop-Here "Команда не выполнилась: $($output -join ' ')" }
    $output
}

$adb = Find-Adb
(Start-Process $adb 'start-server' -WindowStyle Hidden -PassThru).WaitForExit(20000) | Out-Null
$devices = @(Invoke-Adb 'devices' | Where-Object { $_ -match "`t" })
if ($devices.Count -eq 0) { Stop-Here 'Шлем не найден. Включите режим разработчика, подключите шлем кабелем USB-C с передачей данных и наденьте его.' }
if ($devices.Count -gt 1) { Stop-Here 'Подключено несколько устройств. Оставьте только шлем.' }
if ($devices[0] -match 'unauthorized') { Stop-Here 'Наденьте шлем и в появившемся окне разрешите отладку по USB, затем запустите файл снова.' }
if ($devices[0] -notmatch "`tdevice") { Stop-Here "Шлем не готов: $(($devices[0] -split "`t")[1]). Переподключите кабель." }
Write-Host "Шлем подключён: $((Invoke-Adb 'shell', 'getprop', 'ro.product.model') -join '')"

if ($Do -eq 'Install') {
    $apk = Get-ChildItem $here -Filter '*.apk' | Select-Object -First 1
    if (-not $apk) { Stop-Here 'Рядом нет файла SymphonyVR.apk.' }
    Write-Host 'Устанавливаю игру, это займёт до минуты...'
    Invoke-Adb 'install', '-r', $apk.FullName | Out-Null
    Write-Host "`nГотово. В шлеме откройте библиотеку приложений, раздел «Неизвестные источники», и запустите Symphony VR." -ForegroundColor Green
    exit 0
}

$folder = "$here\Отчёт $(Get-Date -Format 'yyyy-MM-dd HH-mm')"
New-Item -ItemType Directory -Force $folder | Out-Null
$ErrorActionPreference = 'Continue'
$files = @(& $adb shell ls "/sdcard/Android/data/$package/files" 2>$null | ForEach-Object { "$_".Trim() } | Where-Object { $_ -match '^(diagnostics-[\w-]+\.(json|txt)|last-replay\.json)$' })
foreach ($name in $files) { & $adb pull "/sdcard/Android/data/$package/files/$name" "$folder\$name" 2>&1 | Out-Null }
# Только сообщения игры и аварийные записи: в общем журнале шлема бывают личные сведения.
& $adb logcat -d -s 'Unity:V' 'AndroidRuntime:E' 'DEBUG:F' 'libc:F' 2>$null | Set-Content "$folder\журнал.txt" -Encoding UTF8
$ErrorActionPreference = 'Stop'
Compress-Archive "$folder\*" "$folder.zip" -Force
if (-not ($files -match '^diagnostics')) { Write-Host "`nОтчёта проверки ещё нет: в игре выберите «Проверить шлем» и дойдите до слова «Готово». Журнал игры сохранён." -ForegroundColor Yellow }
$last = Get-ChildItem $folder -Filter 'diagnostics-*.txt' | Sort-Object Name | Select-Object -Last 1
if ($last) { Get-Content $last.FullName -Encoding UTF8 | Write-Host }
Write-Host "`nПришлите автору файл: $folder.zip" -ForegroundColor Green
