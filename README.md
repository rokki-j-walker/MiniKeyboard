# MiniKeyboard 0.1.0

Конструктор и прошивальщик USB-макропадов семейства VID `0x1189` / PID `0x8890`.
Основной интерфейс — **WinForms .NET 8**; WPF 0.0.3 оставлен как fallback. Общая логика — `MiniKeyboard.Core`, без сторонних NuGet-зависимостей.

## Сборка и запуск

```powershell
dotnet build MiniKeyboard.sln -c Debug
dotnet run --project src\MiniKeyboard.WinForms\MiniKeyboard.WinForms.csproj
```

WPF-fallback:

```powershell
dotnet run --project src\MiniKeyboard\MiniKeyboard.csproj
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

`%APPDATA%\MiniKeyboard\` — `projects\`, `drafts\`, `templates\`, `snapshots\`, `langs\`, `logs\`, `settings.json`.

Имена файлов проектов/шаблонов содержат короткий хэш имени (`name-<hash8>.json`) — разные имена не конфликтуют; битые JSON уходят в подпапку `corrupt\`; рядом с проектом хранится `.bak`.

## Структура

- `src/MiniKeyboard.Core/` — модели, протокол, HID, заливка, хранение, локализация, ViewModel (в решении);
- `src/MiniKeyboard.WinForms/` — основной UI 0.1.0 (owner-draw поле/каталог/палитра, редактор шаблонов);
- `src/MiniKeyboard/` — WPF 0.0.3 fallback (заморожен);
- `tests/MiniKeyboard.Tests/` — xUnit;
- `tools/launch-test.ps1` — запуск на втором экране и скриншот;
- `Directory.Build.props` — единая версия проекта (0.1.0).

## Документация

База проекта: `V:\_obsidian\MiniKeyboard` — начните с `README.md`, `Планы и задачи.md`, `Аудит 2026-12-03.md`.

> **Известные ограничения (ревизия 2026-12-03):** динамическая локализация `{0}` и часть строк не работают (MK-30/31); строки-триггеры выше ACTION (MK-32); отмена заливки может считаться успехом (MK-33); Ctrl+Z в TextBox отменяет проект (MK-34); LoadSnapshot/Undo (MK-35); нет валидации JSON (MK-36); редактор шаблонов обрезан/не работает удаление (MK-37/38); WPF fallback сломан (MK-39); палитра скрывает плитки (MK-40). «Сверка» — наблюдение, не readback. Подробности — в Obsidian `Планы и задачи.md`.
