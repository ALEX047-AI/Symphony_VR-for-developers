# Symphony VR

Ритм-игра с виртуальной ударной установкой для Windows и Meta Quest 3. Игрок бьёт по барабанам палочками (в шлеме) или клавишами (на компьютере), а программа оценивает точность каждого удара.

Версия: **1.2.0**.

![Игра на арене](site/img/arena-2.jpg)

| Часть | Состояние |
| --- | --- |
| Игра для Windows | Собрана, готовую сборку автоматически проходит робот |
| Сайт с игрой в браузере | Собирается командой `scripts/build-site.ps1` |
| Музыкальное ядро | Проверено тестами в .NET и в Unity |
| APK для Meta Quest 3 | Собран, на шлеме **ещё не запускался** |

Что есть в игре:

- шесть композиций с тремя уровнями сложности и «Композитор», который сочиняет новые по стилю и номеру;
- обучение, практика фрагмента, план занятий, «Эхо» — повтор ритма на слух;
- испытания, ритм дня, концерт со своей программой, соперник, игра вдвоём;
- редактор карт для своей музыки и мастерская ритмов;
- лаборатория для проверки виртуальных палочек без шлема;
- русский и английский языки.

Подробности — в [docs/DEVELOPMENT_STATUS.md](docs/DEVELOPMENT_STATUS.md).

## Проверить без Unity

Нужен только PowerShell 7:

```powershell
pwsh scripts/test-local.ps1
```

С .NET SDK 8 те же тесты выполняет NUnit:

```powershell
dotnet test tests/Core.Tests
```

Создать карты и звуки, сыграть композицию виртуальным соперником:

```powershell
dotnet run --project tools/SymphonyCli -- generate build/content
dotnet run --project tools/SymphonyCli -- rival build/content/Beatmaps/neon-avenue.json
```

## Открыть в Unity

1. Установите Unity 6.3 LTS (6000.3) с модулями Windows и Android.
2. Откройте папку репозитория в Unity Hub. Путь к папке должен быть без кириллицы и пробелов.
3. Выполните меню **Symphony → Настроить проект**. Оно создаст материал, конвейер URP, сцену и настройки OpenXR.
4. Откройте `Assets/Symphony/Scenes/Main.unity` и нажмите Play.

Собрать готовую игру: `pwsh scripts/build.ps1 -Target Windows`. Собрать сайт: `pwsh scripts/build-site.ps1` (нужен ffmpeg). Подробнее — [BUILD_WINDOWS.md](docs/BUILD_WINDOWS.md) и [BUILD_QUEST.md](docs/BUILD_QUEST.md).

Клавиши: `A` бас-барабан, `S` малый барабан, `D` хай-хэт, `F` том, `G` крэш, `H` напольный том, `J` райд. Стрелки, Enter или пробел — меню, Esc — пауза, F11 — полный экран. Мышь тоже работает: щёлкайте по строкам меню и по барабанам.

## Структура

- `Assets/Symphony/Core` — ядро на C# без зависимости от Unity;
- `Assets/Symphony/Runtime` — игра в Unity;
- `Assets/Symphony/Editor` — настройка проекта и сборка;
- `Assets/Symphony/Tests` — тесты, общие для Unity и .NET;
- `site` — сайт и игра в браузере;
- `tools/SymphonyCli` — консольная утилита;
- `docs` — документация, начните с [ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Команда

Александр Сухарев — автор и куратор проекта. Участники команды: Фёдор Телепнёв, Ярослав Ожерельев, Прохор Сергеев.

Лицензия проекта не назначена. Сведения о сторонних компонентах — в [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
