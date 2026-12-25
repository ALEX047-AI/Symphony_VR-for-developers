# Быстрая проверка Unity-кода компилятором редактора по настоящим библиотекам, без запуска редактора.
# Нужны установленный Unity и хотя бы одно открытие проекта (каталог Library).
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
$version = ((Get-Content "$root/ProjectSettings/ProjectVersion.txt" | Select-String 'm_EditorVersion: (\S+)').Matches[0].Groups[1].Value)
$data = "$env:ProgramFiles/Unity/Hub/Editor/$version/Editor/Data"
if (-not (Test-Path $data)) { Write-Error "Unity $version не найден." }
if (-not (Test-Path "$root/Library/ScriptAssemblies")) { Write-Error 'Сначала откройте проект в Unity: нет Library/ScriptAssemblies.' }
$refs = @(Get-ChildItem "$data/Managed/UnityEngine" -Filter *.dll) + @(Get-ChildItem "$root/Library/ScriptAssemblies" -Filter *.dll | Where-Object Name -NotMatch '^SymphonyVR')
$refs += Get-ChildItem "$data/NetStandard/ref/2.1.0", "$data/NetStandard/compat/2.1.0/shims" -Recurse -Filter *.dll
$refs += Get-Item "$root/Library/PackageCache/com.unity.ext.nunit@*/net40/unity-custom/nunit.framework.dll"
$files = Get-ChildItem "$root/Assets/Symphony" -Recurse -Filter *.cs
$rsp = Join-Path ([IO.Path]::GetTempPath()) "symphony-check-$PID.rsp"
$lines = @('/nologo', '/target:library', '/langversion:9', '/nostdlib', '/nowarn:1701,1702', '/define:UNITY_STANDALONE;UNITY_EDITOR;UNITY_INCLUDE_TESTS', "/out:`"$([IO.Path]::ChangeExtension($rsp, 'dll'))`"")
$lines += $refs | ForEach-Object { "/r:`"$($_.FullName)`"" }
$lines += $files | ForEach-Object { "`"$($_.FullName)`"" }
Set-Content $rsp $lines -Encoding utf8
$output = & "$data/netcorerun/netcorerun.exe" "$data/DotNetSdkRoslyn/csc.dll" /noconfig "@$rsp" 2>&1
$code = $LASTEXITCODE
Remove-Item $rsp, ([IO.Path]::ChangeExtension($rsp, 'dll')) -ErrorAction SilentlyContinue
$output | Select-Object -Unique
if ($code -ne 0) { exit 1 }
Write-Output "Ошибок компиляции нет ($($files.Count) файлов, Unity $version)."
