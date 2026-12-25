# Сборка для Meta Quest 3

> Сборка ещё ни разу не выполнялась: на машине разработки нет Unity.

1. Добавьте в Unity Hub модули Android Build Support, OpenJDK и Android SDK & NDK Tools.
2. Соберите APK:

```powershell
pwsh scripts/build.ps1 -Target Quest
```

3. Включите режим разработчика для шлема в приложении Meta Horizon и подключите шлем кабелем. Подтвердите отладку в шлеме.
4. Установите APK:

```powershell
adb install -r Builds/Quest/SymphonyVR.apk
```

`adb` находится в папке Android SDK, которую установил Unity Hub. Дальше следуйте [инструкции тестировщика](QUEST_TESTING_GUIDE.md).

Параметры: IL2CPP, ARM64, Vulkan, минимальный API 32. Проверьте их по требованиям Meta перед публикацией: для локальной установки они достаточны, магазин может требовать другие.
