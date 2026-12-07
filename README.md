# MiniKeyboard 0.0.1

Replacement configuration software for the Chinese **MINI KeyBoard** USB macropad family (VID `0x1189` / PID `0x8890`).

This is a modern rewrite of the vendor utility ("MINI KeyBoard" 1.0.0.2): same functionality and byte-exact device protocol, but a clean codebase, a usable interface, dark/light themes and Russian/English localization. The original program was decompiled for reference only; the protocol was cross-verified against two independent open-source projects for the same hardware ([RSoft/MacroPad](https://github.com/rOzzy1987/MacroPad), [danieltobon/macro-key-setup](https://github.com/danieltobon21/macro-key-setup)).

## Features

- **KEY1–KEY12** buttons and **K1–K3 encoders** (left / press / right) — protocol slots 1–12 and 13–21.
- Assign **keyboard keys** (QWERTY catalog with symbols), **multimedia**, **mouse** and **backlight** actions to any button.
- **Write** — flashes *all* assignments to the device in one operation with a progress bar.
- **Backlight 1/2/3** buttons — instant write of the three LED modes (original codes: `[176, (layer<<4)|8, mode]` + `AA A1`).
- **Presets** stored per device type; the app offers to save them on exit.
- Dark/light theme and RU/EN interface (`lang\` folder next to the exe).

## How it works (device protocol)

| | |
|---|---|
| Config channel | HID interface `mi_01`, vendor usage page `FF00`, **ReportID 3**, 65-byte output reports (1 + 64 data) |
| Slot map | keys `1–12` → slots `1–12`; encoders `K1/K2/K3` → `13–15 / 16–18 / 19–21`; LED config → `176` |
| Key frames | `[type, (layer<<4)\|type, count, index, mods, key…]` + flash save `AA AA` |
| Layer switch | `A1 <layer>` (sent before packets, layer 1–3) |
| Backlight | `[176, (layer<<4)\|8, mode]` + LED flash `AA A1` |
| Media (ReportID 3) | standard HID consumer codes: `CD` play, `B5/B6` next/prev, `E2` mute, `E9/EA` volume |
| **Readback** | **not possible** — the config interface has no IN endpoint; the device never sends data back. The app keeps presets locally as the source of truth |

## Build, run, test

```powershell
dotnet build MiniKeyboard.sln -c Debug
dotnet run --project src\MiniKeyboard.Next\MiniKeyboard.Next.csproj
dotnet test MiniKeyboard.sln -c Debug          # 104 tests (83 legacy + 21 Next)
```

Requirements: Windows 10/11 x64, .NET 8 SDK to build. The release zip is self-contained (no .NET installation needed on the target machine).

## Structure

- `src/MiniKeyboard.Next/` — **the program** (WinForms .NET 8, HidLibrary);
- `src/MiniKeyboard.Core/`, `src/MiniKeyboard.WinForms/` — previous generation (kept working);
- `tests/` — xUnit projects;
- `tools/` — launch, screenshot and publish scripts;
- `reference/` — decompiled original utility (reference material, not shipped);
- `CHANGELOG.md` — release history.

## Data

`%APPDATA%\MiniKeyboard.Next\` — `presets.json`, `settings.json`. Language files live in `lang\` next to the executable (`ru.json`, `en.json`); the language/theme choice is stored in settings, and a missing language file falls back to English.
