# MiniKeyboard 0.0.1

Replacement configuration software for the Chinese **MINI KeyBoard** USB macropad family (VID `0x1189` / PID `0x8890`).

A modern rewrite of the original utility: pick any button or encoder position, assign an action, and flash it to the device — with presets, backlight control and a proper interface.

## Features

- **KEY1–KEY12** buttons and **K1–K3 encoders** (left / press / right)
- Assign **keyboard keys**, **multimedia**, **mouse** and **backlight** actions to any button
- **Write** — flashes all assignments to the device in one operation, with a progress bar
- **Backlight 1/2/3** — instant write of the three LED modes
- **Presets** stored per device type; the app offers to save your work on exit
- Dark/light theme

## Download

Two package types in [Releases](https://github.com/rokki-j-walker/MiniKeyboard/releases):

| Package | For whom |
|---|---|
| `MiniKeyboard-0.0.1-win-x64-framework.zip` | .NET 8 runtime already installed — small download |
| `MiniKeyboard-0.0.1-win-x64-self-contained.zip` | no .NET required — the runtime is bundled into the app |

Unpack and run `MiniKeyboard.Next.exe`. Windows 10/11 x64.

## Device protocol (write-only)

| | |
|---|---|
| Config channel | HID interface `mi_01`, usage page `FF00`, ReportID 3, 65-byte output reports |
| Slots | keys `1–12`; encoders `13–21`; LED config `176` |
| LED select | `A1 <led>` (sent before each write; historically called "layer") |
| Flash save | `AA AA` (backlight: `AA A1`) |
| Readback | not possible — the config interface has no IN endpoint |

## Requirements

Windows 10/11 x64 (the self-contained package needs nothing else).
