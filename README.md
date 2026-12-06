# Snaptap

Rapid-trigger-style movement for any keyboard on Windows. Snaptap does SOCD cleaning (the same idea as "Snap Tap"): when you hold both keys of an opposing pair (A + D, W + S), only one is sent to the game. Switching direction is instant and needs no full key release, which is what Rapid Trigger keyboards are used for when counter-strafing.

> True Rapid Trigger needs analog (Hall-effect) switches that report how far a key is pressed. A normal keyboard only reports on/off, so software can't copy that part. Snaptap copies the effect that matters in games: instant direction changes.

## Use

Run `Snaptap.exe`. It has no dependencies (.NET Framework 4, which comes with Windows 10/11).

- **Enabled**: on/off. You can also use the global hotkey **Ctrl+Alt+S** or the tray icon.
- **Modes**
  - *Last input wins* (default, Snap Tap): the newest key wins. Let go of it and the key you're still holding comes back right away.
  - *Neutral*: both keys held means no movement.
  - *First input wins*: the newer key is ignored until the first one is released.
- **Key pairs**: click a box, press a key, then click **Add pair**. Any keys work (arrows, etc.).
- **Live view**: an outline means you're holding the key. A filled box means the game sees it as held.

Settings are saved to `Snaptap.ini` next to the exe. You can change the toggle key there (`Hotkey=Ctrl+Alt+S`).

## Notes

- If a game runs as administrator, run Snaptap as administrator too. Otherwise Windows won't let it see keys in that game.
- **Check the game's rules.** Some games and anti-cheats ban SOCD/Snap Tap tools. For example, CS2 kicks players for it on Valve servers. Use at your own risk.

## Build

`build.bat` compiles with the built-in `csc.exe`, runs the engine tests (`tests/EngineTests.cs`), and writes `Snaptap.exe`.

| File | Purpose |
|---|---|
| `src/SocdEngine.cs` | Pure key-resolution logic (unit tested) |
| `src/Native.cs` | Low-level keyboard hook + `SendInput` (scan codes) |
| `src/MainForm.cs` | UI, tray icon, live view |
| `src/Config.cs` | `Snaptap.ini` load/save |
