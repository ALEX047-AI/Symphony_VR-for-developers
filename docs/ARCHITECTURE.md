# Архитектура

Вся музыкальная логика находится в ядре, которое ничего не знает о Unity. Unity отвечает за ввод, звук и изображение.

```mermaid
flowchart TB
  subgraph Unity
    D[DesktopInput: клавиши, геймпад, мышь]
    H[Hands: OpenXR и сценарии симулятора]
    A[SymphonyApp: состояние игры]
    AU[AudioDirector]
    ST[StageView]
    UI[ScreenView]
  end
  subgraph Core[Ядро, C# без Unity]
    SD[StrikeDetector]
    GS[GameSession]
    RE[RhythmEngine]
    BM[Beatmap]
    CO[Coach и VirtualPlayer]
  end
  D --> A
  H --> SD --> A
  A --> GS --> RE
  BM --> RE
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
