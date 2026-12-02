# MiniKeyboard 0.0.1

Программа-конструктор и прошивальщик USB-клавиатур (макропадов) семейства VID `0x1189` / PID `0x8890`.

## Сборка и запуск

```powershell
dotnet build MiniKeyboard.sln
dotnet run --project src\MiniKeyboard\MiniKeyboard.csproj
```

Релиз:

```powershell
dotnet publish src\MiniKeyboard\MiniKeyboard.csproj -c Release -r win-x64 --self-contained false
```

## Требования

- Windows 10/11 x64, .NET 8 SDK (для сборки), .NET 8 Runtime (для запуска).

## Данные

- Проекты/черновики/логи: `%APPDATA%\MiniKeyboard\` (`projects\`, `drafts\`, `templates\`, `logs\`).

## Структура

- `src/MiniKeyboard/Themes/DarkBlue.xaml` — тёмно-синяя тема (токены KCbot, архитектура стилей по WallLift);
- `Models.cs` — проекты, шаблоны, назначения;
- `Protocol.cs` — пакеты протокола (по результатам разбора оригинала);
- `DeviceService.cs` — HID: обнаружение, подключение, запись;
- `FlashService.cs` — последовательность заливки;
- `Storage.cs` — JSON-хранилище;
- `MainViewModel.cs` / `MainWindow.xaml` — UI (одно окно).

См. базу проекта: `V:\_obsidian\MiniKeyboard`.
