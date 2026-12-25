# Сборка Windows или APK для Quest через установленный Unity Editor.
param(
    [Parameter(Mandatory)][ValidateSet('Windows', 'Quest')][string]$Target,
    [string]$Unity,
    [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
$version = ((Get-Content "$root/ProjectSettings/ProjectVersion.txt" | Select-String 'm_EditorVersion: (\S+)').Matches[0].Groups[1].Value)
if (-not $Unity) { $Unity = "$env:ProgramFiles/Unity/Hub/Editor/$version/Editor/Unity.exe" }
if (-not (Test-Path $Unity)) { Write-Error "Unity $version не найден: $Unity. Установите его через Unity Hub или укажите -Unity." }
if ($root -match '[^\x20-\x7E]') { Write-Error "Путь к проекту содержит кириллицу, сборка Android с таким путём не работает: $root" }
New-Item -ItemType Directory -Force "$root/Logs" | Out-Null

function Invoke-Unity([string]$Step, [string[]]$Arguments) {
    $log = "$root/Logs/$Step.log"
    Write-Output "Unity: $Step"
    $all = @('-batchmode', '-projectPath', "`"$root`"", '-logFile', "`"$log`"") + $Arguments
    $process = Start-Process $Unity -ArgumentList $all -Wait -PassThru -NoNewWindow
    if ($process.ExitCode -ne 0) {
        if (Test-Path $log) { Get-Content $log -Tail 30 }
        Write-Error "Шаг $Step завершился с кодом $($process.ExitCode). Журнал: $log"
    }
}

$platform = if ($Target -eq 'Quest') { 'Android' } else { 'Win64' }
Invoke-Unity 'setup' @('-executeMethod', 'SymphonyVR.EditorTools.ProjectSetup.SetupBatch')
if (-not $SkipTests) {
    foreach ($mode in 'EditMode', 'PlayMode') { Invoke-Unity $mode @('-runTests', '-testPlatform', $mode, '-testResults', "`"$root/Logs/$mode.xml`"") }
}
$method = if ($Target -eq 'Quest') { 'BuildQuest' } else { 'BuildWindows' }
Invoke-Unity "build-$Target" @('-buildTarget', $platform, '-executeMethod', "SymphonyVR.EditorTools.ProjectBuild.$method")

$output = if ($Target -eq 'Quest') { "$root/Builds/Quest/SymphonyVR.apk" } else { "$root/Builds/Windows/SymphonyVR.exe" }
if (-not (Test-Path $output)) { Write-Error "Unity сообщил об успехе, но файла нет: $output" }
if ($Target -eq 'Windows') {
    & "$PSScriptRoot/clean-paths.ps1"
    & "$PSScriptRoot/smoke.ps1"
    if ($LASTEXITCODE -ne 0) { Write-Error 'Проверка собранной игры не пройдена, подробности в Logs/smoke.' }
    $output = "$root/Builds/SymphonyVR-Windows.zip"
    $files = Get-ChildItem "$root/Builds/Windows" | Where-Object Name -NotMatch 'DoNotShip|BackUpThisFolder'
    Compress-Archive -Path $files.FullName -DestinationPath $output -Force
}
Get-Item $output | Select-Object FullName, Length, LastWriteTime
Get-FileHash $output | Select-Object Algorithm, Hash
