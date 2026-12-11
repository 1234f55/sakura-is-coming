# ❀ Sakura Is Coming

Petals drift down over your Windows desktop, settle on the top edge of every window, and you can sweep them into little hills.

樱花落满桌面，堆在每一个窗口的上沿，还能用鼠标把它们扫成一座座小丘。

<!-- 录一段 10 秒动图放到 assets/demo.gif，然后把下面这行的注释去掉，这是别人点进仓库第一眼看到的东西 -->
<!-- ![demo](assets/demo.gif) -->

## What it does

- **Petals fall in four depth layers** — small and faint in the back, big and crisp up front, each one drifting on its own sine path.
- **They pile up** on the top edge of every visible window and along the taskbar, growing into soft pink drifts.
- **Drag a window** and the petals sitting on it slide off.
- **Minimise or close a window** and the drift on top of it loses its support: the whole strip falls, lands on the window edge below or on the floor, and spreads out there.
- **Drifts never bleed through other windows.** A small window tucked behind a big one only grows petals on the part that is actually visible.
- **Full-screen and maximised windows stay clean.** Nothing piles on the top edge of a window that covers the whole screen — the petals just fall through to the floor.
- **Click a drift** and petals at the contact point bounce up and rain back down, leaving a dent in the pile.
- **Sweep the mouse sideways** across a drift and the petals gather under the cursor, slowly building a hill.
- **Double-click anywhere** and a gust of wind sweeps the screen, blowing every drift away.
- **Tray menu** — pause, petal density (few / medium / lots), clear, quit.

## Download

Windows 10 / 11, x64. Grab `SakuraIsComing.exe` from the Releases page and double-click it. Self-contained — no installer, no .NET runtime needed.

Unsigned exe, so SmartScreen may complain the first time: **More info → Run anyway**.

## Run from source

Needs the [.NET 9 SDK](https://dotnet.microsoft.com/download).

```
cd SakuraIsComing
dotnet run -c Release
```

## Build a single exe

```
powershell -ExecutionPolicy Bypass -File build.ps1
```

The exe lands in `dist/`.

## Notes

- The overlay window is **click-through**: it never blocks your clicks, double-clicks or typing. Mouse position is read through a global low-level hook instead.
- Everything runs locally. The app makes no network calls and stores only one small `settings.json` under `%APPDATA%\SakuraIsComing`.
- Petal count, fall speed, drift height and petal size all live in the constants at the top of `SakuraWorld.cs` — change a number and run it again.

## License

MIT.