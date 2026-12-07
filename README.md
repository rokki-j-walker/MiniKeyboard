# MiniKeyboard 0.0.2b

**A friendly configurator for the MINI KeyBoard USB macropad.**

Made on the basis of the original vendor utility — it does the same job, but looks
modern and has a few extra conveniences.

The idea is simple: pick a button, choose what it should do, press **Write** —
and the keypad remembers it. The setup lives inside the keypad itself, so it keeps
working on any computer without software.

## What it does

- **Pick a button** — KEY1–KEY12, or any encoder position (left / press / right) —
  and **choose an action**: a keyboard key or shortcut with modifiers, a multimedia
  key (play, volume, …), a mouse click or wheel, or a backlight mode.
- **One click assigns, one more click removes.** Modifiers (Ctrl / Shift / Alt / Win,
  left and right) combine freely.
- **Layers** — three extra layouts inside one preset: switch them with a hotkey
  (set in Settings), the switched layer is flashed to the keypad at once. The layer
  that is currently on the keypad is underlined green; the layer you are editing is
  highlighted. Disabled layers are skipped by the hotkey.
- **Write** saves everything to the keypad in one operation, with progress.
- **Backlight 1/2/3** switches the LED mode instantly.
- **Clear** wipes all assignments; **Reset** brings back the last saved preset.
- **Presets** — save whole layouts (with all layers); the last used preset loads
  itself at startup; on exit the app offers to save your work.
- **Settings** (button in the title bar): start with Windows, minimize/close to
  tray, the layer hotkey, theme and language.
- **Tray** — the app can live in the tray: restore it from the icon menu.
- Six themes, dark and light included.

## Download

Four packages in [Releases](https://github.com/rokki-j-walker/MiniKeyboard/releases):

| Package | For whom |
|---|---|
| `MiniKeyboard-0.0.2b-win-x64-setup.exe` | installer, .NET 8 runtime already installed |
| `MiniKeyboard-0.0.2b-win-x64-setup-self-contained.exe` | installer, everything included |
| `MiniKeyboard-0.0.2b-win-x64-framework.zip` | portable, .NET 8 runtime already installed — small download |
| `MiniKeyboard-0.0.2b-win-x64-self-contained.zip` | portable, nothing else needed |

Unpack (or install) and run `MiniKeyboard.Next.exe`. Windows 10/11 x64.

## Requirements

Windows 10/11 x64. The `-self-contained` packages need nothing else installed.
