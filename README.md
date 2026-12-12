# PistonBlockMod
UCH-block-by-biba

# PistonBlockMod

Мод для **Ultimate Chicken Horse**, добавляющий поршни (`PistonBlock` и `TriggerPistonBlock`). Работает на базе CustomBlocksMod.

## Требования
Для работы мода обязательно должны быть установлены:
1. [BepInEx](https://thunderstore.io)
2. **CustomBlocksMod** (скачайте через менеджер модов или с официальной страницы автора)

## Установка

### Способ 1: Через r2modman (рекомендуется)
1. Откройте ваш профиль в **r2modman**.
2. Убедитесь, что в профиле уже установлены `BepInEx` и `CustomBlocksMod`.
3. Скачайте `PistonBlockMod.dll` из раздела [Releases](../../releases/latest).
4. В r2modman перейдите в **Settings -> Browse profile folder**.
5. Откройте папку `BepInEx\plugins\` и закиньте туда скачанный `PistonBlockMod.dll`.

### Способ 2: Вручную
1. Установите BepInEx и `CustomBlocksMod` в корневую папку игры.
2. Скачайте `PistonBlockMod.dll` из раздела [Releases](../../releases/latest).
3. Поместите файл в папку `Ultimate Chicken Horse\BepInEx\plugins\`.

## Сборка из исходников
Если вы хотите скомпилировать мод самостоятельно:
1. Откройте файл `PistonBlockMod.csproj`.
2. Укажите свои пути к игре и папке BepInEx в тегах `<GameDir>` и `<BepInExDir>`.
3. Соберите проект (`dotnet build` или через Visual Studio / Rider).
