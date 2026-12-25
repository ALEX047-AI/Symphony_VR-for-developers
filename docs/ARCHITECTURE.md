# Архитектура

Вся музыкальная логика находится в ядре, которое ничего не знает о Unity. Unity отвечает за ввод, звук и изображение.

```mermaid
flowchart TB
  subgraph Unity
    D[DesktopInput: клавиши, геймпад, мышь]
    H[Hands: OpenXR и сценарии симулятора]
    A[SymphonyApp: состояние и режимы]
    SV[StudioView и PatternView: редактор и мастерская]
    LAB[XrLab: палочки от мыши]
    AU[AudioDirector]
    ST[StageView]
    UI[ScreenView]
  end
  subgraph Core[Ядро, C# без Unity]
    SD[StrikeDetector]
    GS[GameSession]
    RE[RhythmEngine]
    BM[Beatmap и MapTools]
    TR[Track: карта и звук]
    UL[UserLibrary: карты игрока]
    ED[BeatmapStudio]
    CO[Coach, VirtualPlayer, TrainingPlan, DuoSession]
    PS[PatternSong]
  end
  D --> A
  LAB --> H
  H --> SD --> A
  A --> GS --> RE
  BM --> TR --> RE
  UL --> TR
  SV --> ED --> BM
  SV --> PS --> UL
  A --> SV
  RE --> CO
  A --> AU & ST & UI
  CLI[symphony-cli] --> Core
  T[Тесты .NET и Unity] --> Core
```

## Путь удара

1. Источник сообщает инструмент и системное время события.
2. `AudioDirector.SongTimeAt` переводит его в позицию композиции.
3. `GameSession` упорядочивает действия, вычитает задержку и записывает их.
4. `RhythmEngine` находит ноту и начисляет очки.
5. Звук и вспышка запускаются сразу и не ждут оценки.

Клавиатура, контроллеры, запись и соперник создают одинаковые `GameAction`, поэтому правила для всех общие.

## Режимы

Все игровые режимы сводятся к одному описанию `Performance`: трек, соперник, что сделать с результатом и куда вернуться. Урок, испытание, номер концерта, фрагмент практики и пробная игра из редактора различаются только этими данными, а исполняет их один и тот же код.

`Track` объединяет карту и способ получить звук. Сложность, скорость и практика создают новый `Track` из существующего, поэтому сочетаются друг с другом.

`SymphonyApp` разделён на файлы: состояние и ход игры, `Modes` — меню и режимы, `Create` — свободная игра и редактор, `Growth` — соперник под уровень, дуэт, план занятий, программа концерта и мастерская, `Settings` — настройки и проверки.

В дуэте один и тот же поток действий идёт в общую сессию и в две личные, у каждой своя часть карты.

## Сборки

| Сборка | Зависимости |
| --- | --- |
| `SymphonyVR.Core` | нет |
| `SymphonyVR.Runtime` | Core, Input System, uGUI |
| `SymphonyVR.Editor` | Runtime, URP, XR Management, OpenXR |
| `SymphonyVR.EditModeTests` | Core |
| `SymphonyVR.PlayModeTests` | Core, Runtime |

## Принятые решения

- **Сцена строится кодом.** Модели и звуки не хранятся как бинарные файлы, а в сцене нужен один компонент `SymphonyApp`.
- **Собственный разбор JSON.** Он не использует рефлексию, поэтому не зависит от вырезания кода в IL2CPP.
- **XR без XR Interaction Toolkit.** Игре нужны положение контроллеров, кнопки и вибрация, их даёт `UnityEngine.XR.InputDevices`. Пакет стоит добавить, если появится захват предметов.
