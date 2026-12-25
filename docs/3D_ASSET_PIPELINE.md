# Создание сцены

Меню **Symphony → Настроить проект** создаёт отсутствующие части:

1. конвейер URP в `Assets/Symphony/Generated`;
2. материал `SymphonySurface`;
3. сцену `Main.unity` с камерой, светом и `SymphonyApp`;
4. настройки Android;
5. загрузчик OpenXR, профиль Oculus Touch и поддержку Meta Quest.

Повторный запуск не меняет существующие конвейер, материал и сцену. Настройки игрока записываются заново. **Symphony → Проверить проект** показывает, чего не хватает.

Установка и площадка строятся при запуске из `StageModel`. Сейчас это 103 детали и 9128 треугольников. Тесты проверяют направление граней, вырожденные треугольники, крепление деталей и перекрытие зон удара.

Посмотреть геометрию без Unity:

```powershell
dotnet run --project tools/SymphonyCli -- scene build/scene.json
python tools/preview/render.py build/scene.json build/preview.png kit
```

Это упрощённый предпросмотр формы, а не кадр из игры. Скрипту нужны Playwright и Microsoft Edge.
