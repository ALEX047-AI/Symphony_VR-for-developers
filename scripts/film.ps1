# Снимает ролик об игре: готовая сборка сохраняет кадры и звук отрывков, ffmpeg склеивает их с подписями.
# Время в игре идёт ровно по кадрам, поэтому плавность ролика не говорит о скорости игры на компьютере.
# Пример: pwsh scripts/film.ps1 -Language en    Только склеить уже снятое: -Cut
param([ValidateSet('ru', 'en')][string]$Language = 'en', [string]$Exe, [int[]]$Only, [switch]$Cut)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
if (-not $Exe) { $Exe = "$root/Builds/Windows/SymphonyVR.exe" }
$out = "$root/build/film/$Language"
New-Item -ItemType Directory -Force $out | Out-Null

# вид/композиция/сложность/инструмент/площадка/состав/начало/длина, подписи на двух языках
$scenes = @(
    @('menu/first-step/easy/kit7/arena/duo/1/3.5', 'Symphony VR', 'Symphony VR'),
    @('play/neon-avenue/normal/kit7/arena/duo/20/8', 'Бейте, когда нота касается барабана', 'Strike as the note reaches the drum'),
    @('watch/no-brakes/hard/kit7/arena/brass/24/8', 'Смотрите своё выступление с шести камер', 'Watch your performance from six cameras'),
    @('play/canon/normal/marimba/hall/strings/20/7.5', 'Маримба, колокольчики и литавры', 'Marimba, glockenspiel and timpani'),
    @('duel/granite-reef/normal/kit7/park/folk/24/7.5', 'Соперник играет рядом на сцене', 'A rival plays beside you on stage'),
    @('listen/can-can/normal/kit7/hall/orchestra/20/8', 'Играйте вместе с оркестром', 'Play with a full orchestra'),
    @('watch/salty-breeze/normal/kit7/park/dancers/24/8', 'Турне: шестнадцать концертов, четыре площадки', 'A tour of sixteen concerts on four stages')
)
$rate = 60
# Окно съёмки стоит за краем экрана: оно не мешает работать, и его нельзя случайно закрыть.
Add-Type -Name Window -Namespace Film -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);'
function Hide-Window($Game) {
    for ($wait = 0; $wait -lt 100 -and -not $Game.HasExited; $wait++) {
        $Game.Refresh()
        if ($Game.MainWindowHandle -ne [IntPtr]::Zero) { [Film.Window]::SetWindowPos($Game.MainWindowHandle, [IntPtr]1, -6000, 0, 0, 0, 0x11) | Out-Null; return } # без смены размера и без передачи фокуса
        Start-Sleep -Milliseconds 50
    }
}
for ($i = 0; $i -lt $scenes.Count -and -not $Cut; $i++) {
    if ($Only -and ($i + 1) -notin $Only) { continue }
    $folder = "$out/$($i + 1)"
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    $arguments = @('-smoke', "`"$folder`"", '-part', 'film', '-film', $scenes[$i][0], '-photo', '-popupwindow', '-screen-fullscreen', '0', '-screen-width', '1920', '-screen-height', '1080', '-logFile', "`"$out/$($i + 1).log`"")
    if ($Language -eq 'en') { $arguments += '-english' }
    $game = Start-Process $Exe -PassThru -ArgumentList $arguments
    Hide-Window $game
    if (-not $game.WaitForExit(240000)) { $game.Kill() }
    $need = [int]([double]::Parse($scenes[$i][0].Split('/')[7], [cultureinfo]::InvariantCulture) * $rate)
    $frames = @(Get-ChildItem $folder -Filter *.jpg -ErrorAction SilentlyContinue).Count
    Write-Output "$($i + 1): кадров $frames из $need"
    if ($frames -lt $need -or -not (Test-Path "$folder/sound.wav")) { Write-Error "Сцена $($i + 1) не снята, журнал $out/$($i + 1).log" }
}
if ($Only -and -not $Cut) { exit 0 }

$cross = 0.4
$text = if ($Language -eq 'ru') { 1 } else { 2 }
$font = 'C\:/Windows/Fonts/segoeuib.ttf'
$inputs = @(); $filter = @(); $total = 0.0; $video = ''; $audio = ''
$number = { param($v) ([double]$v).ToString('0.###', [cultureinfo]::InvariantCulture) }
for ($i = 0; $i -lt $scenes.Count; $i++) {
    $length = [double]::Parse($scenes[$i][0].Split('/')[7], [cultureinfo]::InvariantCulture)
    $inputs += '-framerate', "$rate", '-i', "$out/$($i + 1)/%05d.jpg", '-i', "$out/$($i + 1)/sound.wav"
    $words = "$out/caption-$i.txt"
    [IO.File]::WriteAllText($words, $scenes[$i][$text])
    $file = $words.Replace('\', '/').Replace(':', '\:')
    $place = if ($i -eq 0) { 'fontsize=130:x=(w-tw)/2:y=(h-th)/2:shadowx=4:shadowy=4' } else { 'fontsize=50:x=(w-tw)/2:y=h-128:box=1:boxcolor=0x0b1020@0.62:boxborderw=22' }
    $filter += "[$($i * 2):v]drawtext=fontfile='$font':textfile='$file':fontcolor=white:shadowcolor=black@0.7:$($place):alpha='if(lt(t,0.5),0,min(1,(t-0.5)*3))',format=yuv420p,setsar=1[v$i]"
    $filter += "[$($i * 2 + 1):a]aformat=sample_rates=48000:channel_layouts=stereo,atrim=0:$(& $number $length),apad=whole_dur=$(& $number $length)[a$i]"
    if ($i -eq 0) { $video = '[v0]'; $audio = '[a0]'; $total = $length; continue }
    $filter += "$video[v$i]xfade=transition=fade:duration=$($cross.ToString([cultureinfo]::InvariantCulture)):offset=$(& $number ($total - $cross))[x$i]"
    $filter += "$audio[a$i]acrossfade=d=$($cross.ToString([cultureinfo]::InvariantCulture))[y$i]"
    $video = "[x$i]"; $audio = "[y$i]"; $total += $length - $cross
}
$end = & $number ($total - 1)
$filter += "$($video)fade=t=out:st=$($end):d=1[outv]", "$($audio)afade=t=out:st=$($end):d=1[outa]"
$result = "$root/build/film/SymphonyVR-$Language.mp4"
& ffmpeg -v error -y @inputs -filter_complex ($filter -join ';') -map '[outv]' -map '[outa]' -c:v libx264 -preset medium -crf 20 -threads 4 -c:a aac -b:a 192k -movflags +faststart -metadata title='Symphony VR' $result
if ($LASTEXITCODE) { Write-Error 'ffmpeg не собрал ролик.' }
Write-Output ("Ролик: $result, {0:F0} с, {1:F1} МБ" -f $total, ((Get-Item $result).Length / 1MB))
