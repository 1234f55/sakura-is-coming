# ❀ Sakura Is Coming

Petals drift down over your Windows desktop, settle on the top edge of every window, and you can sweep them into little hills.

樱花落满桌面，堆在每一个窗口的上沿，还能用鼠标把它们扫成一座座小丘。

![Sakura Is Coming](docs/screenshot.png)

## What it does

- **A cherry tree grows in the corner.** A sakura tree sits in the bottom-left of the screen, and about half of all petals are born inside its crown — so the petals have a source instead of appearing out of nowhere.
- **Petals fall in four depth layers** — small and faint in the back, big and crisp up front, each one drifting on its own sine path and tumbling on its own axis.
- **They pile up** on the top edge of every visible window and along the taskbar, growing into soft pink drifts.
- **Drag a window** and the petals sitting on it slide off.
- **Minimise or close a window** and the drift on top of it loses its support: the whole strip falls, lands on the window edge below or on the floor, and spreads out there.
- **Drifts never bleed through other windows.** A small window tucked behind a big one only grows petals on the part that is actually visible.
- **Full-screen and maximised windows stay clean.** Nothing piles on the top edge of a window that covers the whole screen — the petals just fall through to the floor.
- **Petals are shy of the cursor.** Move the mouse near them and they get shoved aside and spin away; sweep fast and you can drag a little vortex behind you.
- **Click a drift** and petals at the contact point bounce up and rain back down, leaving a dent in the pile.
- **Sweep the mouse sideways** across a drift and the petals gather under the cursor, slowly building a hill.
- **Double-click anywhere** and a gust of wind sweeps the screen, blowing every drift away.
- **Typing stirs the petals.** Every keystroke nudges the petals around it, and hitting Enter sends a small puff of wind across them. Company for long writing sessions.
- **Double-click** also sets off a heart-shaped burst of petals at the cursor.
- **Tray menu** — pause, petal density (few / medium / lots), clear, show/hide the tree, petal style (simple / realistic), quit.

## Download

Windows 10 / 11, x64. Grab `SakuraIsComing-win64.zip` from [Releases](https://github.com/1234f55/sakura-is-coming/releases/latest), unzip it anywhere and run `SakuraIsComing.exe`. Self-contained — no installer, no .NET runtime needed.

Unsigned exe, so SmartScreen may complain the first time: **More info → Run anyway**.

You can also let an agent do it for you:

> 豆包你好，帮我安装 GitHub 上 1234f55/sakura-is-coming，并且创建桌面快捷方式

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
- Two petal styles ship together: a clean flat-pink petal drawn in code (default) and a photographic one loaded from `assets/petal.png`. Switch with **Petal style** in the tray menu. The tree artwork lives in `assets/sakura_tree.png`.

## License

MIT.