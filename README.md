# MiniKeyboard 0.1.0

Конструктор и прошивальщик USB-макропадов семейства VID `0x1189` / PID `0x8890`.
Интерфейс — **WinForms .NET 8** (единственный UI). Общая логика — `MiniKeyboard.Core`, без сторонних NuGet-зависимостей.

> WPF-версия (0.0.3) удалена 2026-12-03: от неё сознательно отказались в пользу WinForms ради оперативности. Код сохранён в `archive/` (не в git), из решения исключён.

## Сборка и запуск

```powershell
dotnet build MiniKeyboard.sln -c Debug
dotnet run --project src\MiniKeyboard.WinForms\MiniKeyboard.WinForms.csproj
```

Portable-сборка (self-contained, без установки):

```powershell
.\tools\publish-portable.ps1
# результат: artifacts\portable\MiniKeyboard.WinForms.exe
```

## Тесты

```powershell
dotnet test tests\MiniKeyboard.Tests\MiniKeyboard.Tests.csproj -c Debug --nologo
```

83 passed, 0 skipped: модели, протокол, план заливки, JSON-сериализация, палитра темы, Raw Input, аллокаторы, undo, паспорт.

## Требования

- Windows 10/11 x64, .NET 8 SDK (сборка), .NET 8 Runtime (запуск).
- Устройство: VID `0x1189`, PID `0x8890`, канал конфига `MI_01`.

## Данные

`%APPDATA%\MiniKeyboard\` — `projects\`, `drafts\`, `templates\`, `snapshots\`, `logs\`, `settings.json`.

**Языки** — папка `lang\` рядом с exe (MK-42): файлы `*.json` с переводами; выбранный язык хранится в `settings.json`; если файла языка из настроек нет — запуск на английском. При первом запуске создаются `ru.json` и `en.json`; старые файлы из `%APPDATA%\MiniKeyboard\langs\` мигрируются автоматически.

Имена файлов проектов/шаблонов содержат короткий хэш имени (`name-<hash8>.json`) — разные имена не конфликтуют; битые JSON уходят в подпапку `corrupt\`; рядом с проектом хранится `.bak`.

## Структура

- `src/MiniKeyboard.Core/` — модели, протокол, HID, заливка, хранение, локализация, ViewModel;
- `src/MiniKeyboard.WinForms/` — UI 0.1.0 (owner-draw поле/каталог/палитра, редактор шаблонов);
- `tests/MiniKeyboard.Tests/` — xUnit;
- `tools/launch-test.ps1` — запуск на втором экране и скриншот;
- `tools/publish-portable.ps1` — portable-сборка;
- `Directory.Build.props` — единая версия проекта (0.1.0);
- `archive/` — архив (в том числе бывший WPF), не в git.

## Документация

База проекта: `V:\_obsidian\MiniKeyboard` — начните с `README.md`, `Планы и задачи.md`, `Аудит 2026-12-03.md`.

> **Известные ограничения:** «Сверка с устройством» — наблюдение, не readback (команды чтения конфига нет). Оставшиеся задачи ревизии 2026-12-03 (MK-30…MK-40) закрыты кодом; живая приёмка RU/EN/DPI и тесты — в Obsidian `Планы и задачи.md` (MK-26/MK-27).
