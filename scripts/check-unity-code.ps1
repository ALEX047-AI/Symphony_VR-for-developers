# Проверка типов Unity-кода по заглушкам API без установленного редактора.
# Успех означает только отсутствие опечаток и ошибок типов, а не успешную сборку в Unity.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
$files = Get-ChildItem "$root/Assets/Symphony/Core", "$root/Assets/Symphony/Runtime", "$root/Assets/Symphony/Editor", "$root/Assets/Symphony/Tests/PlayMode" -Filter *.cs | ForEach-Object FullName
$files += "$root/scripts/local/UnityStubs.cs"
Add-Type -Path $files -CompilerOptions '/langversion:9' -IgnoreWarnings -WarningAction SilentlyContinue
Write-Output "Ошибок типов по заглушкам нет ($($files.Count) файлов)."
