# Формат музыкальной карты

JSON в UTF-8, текущая версия схемы — 2.

```json
{
  "schemaVersion": 2,
  "trackId": "example",
  "title": "Пример",
  "artist": "", "author": "", "license": "",
  "audioSource": "Music/example.wav",
  "duration": 30.0,
  "bpm": 120,
  "tempoChanges": [{ "time": 16.0, "bpm": 140 }],
  "timeSignature": "4/4",
  "difficulty": "normal",
  "instrumentProfile": "basic5",
  "timingOffset": 0,
  "previewStart": 8, "previewDuration": 10,
  "tags": ["demo"],
  "notes": [
    { "id": "n1", "time": 1.0, "instrument": "kick", "velocity": 1, "duration": 0 }
  ]
}
```

- Обязательны `trackId`, `title`, `duration`, `bpm`, а у ноты — `id`, `time` и `instrument`.
- Время указывается в секундах, ноты идут по возрастанию времени, `id` не повторяются.
- Профили инструментов: `basic5` (`kick`, `snare`, `hihat`, `tom`, `crash`), `kit7` (ещё `floor` и `ride`), `marimba` и `bells` (`bar1`–`bar8`), `timpani` (`timp1`–`timp4`). Карта с другим профилем не загружается.
- `pitch` — высота ноты MIDI от 1 до 127, только для мелодических инструментов; без неё дорожка звучит своим обычным тоном.
- `velocity` больше 0 и не больше 1. Значение от 0,9 — акцент.
- `duration` ноты сохраняется, но на оценку пока не влияет.
- `timingOffset` сдвигает карту относительно звука, в секундах.
- `audioSource` — относительный путь. Выход из каталога, диски и `\` запрещены.

Карты игрока лежат в папке `Songs` внутри данных игры: файл `.json` и рядом звук `.wav`. Папку `Songs/Import` открывает команда «Открыть папку» в редакторе.

Карта без `schemaVersion` считается версией 1 прототипа и преобразуется при чтении: дорожки 0–4 становятся инструментами. Проверка выводит сразу все найденные ошибки:

```powershell
dotnet run --project tools/SymphonyCli -- validate samples/legacy-v1.json
```
