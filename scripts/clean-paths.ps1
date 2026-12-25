# Компилятор записывает в библиотеки полный путь к папке проекта. Перед передачей игры он заменяется точками той же длины.
param([string]$Build)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = (Resolve-Path "$PSScriptRoot/..").Path
if (-not $Build) { $Build = "$root/Builds/Windows" }
$latin = [Text.Encoding]::Latin1
foreach ($file in Get-ChildItem "$Build/SymphonyVR_Data/Managed" -Filter 'SymphonyVR*.dll') {
    $text = $latin.GetString([IO.File]::ReadAllBytes($file.FullName))
    $clean = [regex]::Replace($text, [regex]::Escape($root), { param($m) '.' * $m.Length }, 'IgnoreCase')
    if ($clean -ne $text) { [IO.File]::WriteAllBytes($file.FullName, $latin.GetBytes($clean)); Write-Output "Путь убран: $($file.Name)" }
}
