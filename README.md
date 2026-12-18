# NoMess Language Switcher

Switch keyboard languages on Windows with keys you choose — instantly and reliably.
A small tray app (`NoMessLanguageSwitcher.exe`, ~400 KB) that replaces the slow, flaky `` ` `` / Win+Space switching.
Free to use at home and at work — see [License](#license).

## Why it's faster than Windows' own hotkeys
- **Fires on key-down.** Windows' grave-accent toggle waits for key-up and silently cancels if you start typing too fast.
- **Never waits for the app.** The switch request is posted to the window that actually receives typing, so a busy app can't stall it.
- **Works in WebView2 / Electron apps** (Teams, Slack, VS Code…): it targets the focused child window, which lives in a different process than the main window.
- **One key per language.** "Switch to TH" always lands on Thai, however many times you press it — no guessing what the current language is.

## Features
| | |
|---|---|
| Shortcuts | Single keys and combos (`CapsLock`, `` ` ``, `Ctrl+Space`, `F13`…) fire on press and can be swallowed. Modifier taps (tap `Right Shift`, `Left Ctrl`, `Right Alt`…) fire on release if nothing else was pressed or clicked. |
| Actions | Cycle through chosen languages, or switch straight to one language. |
| Badge position | At the text cursor, at the mouse pointer, centre / top / bottom of the screen with the active window, or a fixed spot you drag into place (remembered per screen as a fraction of it, so it survives resolution changes). Size 50 – 300 %. |
| Badge style | Per keyboard language: label text, font, bold, text colour, solid or gradient background, background opacity (text stays opaque) and overall opacity, with a live preview on light and dark and a contrast check. Paste any gradient CSS from [webgradients.com](https://webgradients.com) or [coolors.co/gradients](https://coolors.co/gradients) — linear, radial and multi-layer — or pick from all 464 gradients of both sites built in (180 WebGradients + 284 Coolors), filtered by site or searched by name or colour. The tray icon uses the same colours. |
| Start with Windows | On by default; stored in the config (`StartWithWindows`) and kept in sync with `HKCU\…\Run`, re-pointed automatically if the exe moves. At sign-in it starts quietly in the tray. |
| Themes | System / Light / Dark, follows Windows live in System mode. Colour pairs meet WCAG AA (body text ≥ 13:1, secondary ≥ 6.5:1, accent buttons ≥ 5.3:1). Dark title bar and scroll bars. |
| Interface size | 80 – 200 % on top of Windows display scaling, per-monitor DPI aware. |
| Interface language | English by default. 26 built-in: English, ไทย, 简体中文, 繁體中文, 日本語, 한국어, Tiếng Việt, Bahasa Indonesia, Bahasa Melayu, Filipino, हिन्दी, বাংলা, العربية, فارسی, עברית, Türkçe, Русский, Українська, Polski, Čeština, Deutsch, Français, Español, Português (Brasil), Italiano, Nederlands — plus "Match Windows". Arabic, Persian and Hebrew use a mirrored right-to-left layout. |
| Any other language | Appearance → Interface language → **Add a translation…** opens a `lang` folder with an English template. Save it as `<code>.json` (e.g. `sw.json`, `km.json`), translate, restart. A file with a built-in code overrides that translation. |

## Use
1. Run `NoMessLanguageSwitcher.exe` (needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)). Settings open on first launch; afterwards click the tray icon.
2. **Add shortcut** → press the key(s) → choose what it does → **Save**. Changes apply immediately.
3. Default: `CapsLock` = cycle languages (`Shift+CapsLock` still toggles Caps Lock). Try tap `Left Shift` = EN and tap `Right Shift` = TH.
4. If you reuse `Alt+Shift` / `Ctrl+Shift`, turn the Windows hotkey off (General → Windows' built-in hotkeys → Open), or the language switches twice.

Settings live in `NoMess.config.json` next to the exe (or `%APPDATA%\NoMess Language Switcher` if that folder isn't writable). Settings from the earlier *LangKey* build are migrated automatically. Run with `--debug` to write `NoMess.log`.

## Known limits
- Windows running as Administrator only accept the switch if this app also runs as Administrator (Windows security rule).
- Sign-in, lock and UAC screens are off-limits to every app.
- Built-in translations other than English and Thai were machine-drafted; corrections are welcome via a `lang\<code>.json` file.

## Code (`NoMess/`)
- `HotkeyEngine.cs` — low-level keyboard/mouse hook, tap/combo detection, shortcut recording
- `LayoutSwitcher.cs` — finds the window that receives typing, reads and switches its layout
- `TrayContext.cs` — tray icon and menu, theme/language changes, start-with-Windows sync
- `Badge.cs` — badge renderer (per-pixel alpha), positions, the on-screen badge, drag-to-place picker
- `CssBackground.cs` — CSS colour/gradient parser and painter; `BadgeStyleDialog.cs`, `BadgeControls.cs` — the style editor
- `SettingsForm.cs`, `BindingDialog.cs` — the windows (explicit layout, mirrored for RTL)
- `Controls.cs` — owner-drawn toggle, segmented control, stepper, dropdown, key caps, cards
- `Theme.cs` — palettes, scaling, fonts, dark title bar/scroll bars, themed menus
- `I18n.cs`, `Lang/*.json` — translations (embedded) + user `lang` folder
- Build: `dotnet publish NoMess -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist`
- Dev: `--render <folder> [--theme light|dark] [--lang th] [--scale 150]` saves screenshots of the windows and a badge sample sheet; `--dev-instance` runs a second copy for tests (own single-instance lock, never touches the Run registry entry); `--make-icon app.ico` regenerates the icon.

## Credits
Gradient presets from [WebGradients](https://webgradients.com) by itmeo (MIT licence) and [Coolors](https://coolors.co/gradients). `NoMess/GradientPresets.cs` is generated from both sites.

## License
Free and **source-available** under [MIT + Commons Clause](LICENSE) — not an OSI "open source" license.

| ✅ Allowed, free of charge | ❌ Not allowed |
|---|---|
| Use it at home, at work, in a company or school | Selling the program, or a product whose value comes mainly from it |
| Read, modify and build the code | Charging for installing, configuring, deploying or supporting it |
| Share it, original or modified, keeping the `LICENSE` file | Removing the license notice |

**ภาษาไทย:** ใช้ได้ฟรีทั้งที่บ้านและที่ทำงาน (รวมถึงในบริษัท) ดูโค้ด แก้ไข และแจกต่อได้โดยต้องแนบไฟล์ `LICENSE` ไปด้วย
แต่**ห้ามนำไปขาย** และ**ห้ามเก็บค่าบริการติดตั้ง ตั้งค่า หรือดูแล**โปรแกรมนี้ ไม่ว่าจะคิดแยกหรือรวมอยู่ในบริการอื่น

For a commercial license, open an issue on this repository.
