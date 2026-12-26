# Собирает сайт в build/site. Нужны PowerShell 7 и ffmpeg.
# Страница открывается и с сервера, и двойным щелчком по index.html: звук и карты лежат в файлах .js.
param([string]$Download = '', [string]$Out)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
$data = "$root/build/site-data"
if (-not $Out) { $Out = "$root/build/site" }
if (Test-Path $data) { Remove-Item $data -Recurse -Force }
if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
& pwsh -NoProfile -Command "& '$PSScriptRoot/test-local.ps1' -Cli site, '$data'"
if ($LASTEXITCODE) { exit 1 }
if (Get-Command node -ErrorAction SilentlyContinue) { node "$root/site/tests/engine.test.js" $data; if ($LASTEXITCODE) { exit 1 } }

New-Item -ItemType Directory -Force "$Out/songs" | Out-Null
Copy-Item "$root/site/*" $Out -Recurse -Exclude tests -Force
function Convert-Media([string[]]$Arguments) { & ffmpeg -v error -y @Arguments; if ($LASTEXITCODE) { throw "ffmpeg: $Arguments" } }
function Get-Data([string]$File) { 'data:audio/mpeg;base64,' + [Convert]::ToBase64String([IO.File]::ReadAllBytes($File)) }
foreach ($map in Get-ChildItem $data -Filter *.json | Where-Object Name -ne 'vectors.json') {
    $id = $map.BaseName
    Convert-Media '-i', "$data/$id.wav", '-ac', '1', '-b:a', '80k', "$data/$id.mp3"
    Convert-Media '-f', 'rawvideo', '-pix_fmt', 'rgba', '-s', '384x384', '-i', "$data/$id.rgba", '-vf', 'vflip', '-frames:v', '1', '-q:v', '3', "$Out/img/$id.jpg"
    "Symphony.addSong($(Get-Content $map -Raw), '$(Get-Data "$data/$id.mp3")');" | Set-Content "$Out/songs/$id.js" -Encoding utf8NoBOM
}
Convert-Media '-f', 'rawvideo', '-pix_fmt', 'rgba', '-s', '384x384', '-i', "$data/mark.rgba", '-vf', 'vflip', '-frames:v', '1', "$Out/img/mark.png"
$drums = foreach ($id in 'kick', 'snare', 'hihat', 'tom', 'crash', 'floor', 'ride') { Convert-Media '-i', "$data/drum-$id.wav", '-b:a', '96k', "$data/drum-$id.mp3"; "'$(Get-Data "$data/drum-$id.mp3")'" }
"Symphony.drums = [$($drums -join ',')];" | Set-Content "$Out/songs/drums.js" -Encoding utf8NoBOM

$version = (Get-Content "$root/VERSION.txt" -Raw).Trim()
$page = (Get-Content "$Out/index.html" -Raw).Replace('{{VERSION}}', $version).Replace('{{DOWNLOAD}}', $Download)
$page | Set-Content "$Out/index.html" -Encoding utf8NoBOM
$size = (Get-ChildItem $Out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
Write-Output ("Сайт готов: $Out, {0:F1} МБ" -f $size)
