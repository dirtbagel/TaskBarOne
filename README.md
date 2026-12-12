# TaskBarOne

A lightweight replacement taskbar for Windows 11. It's simple like macOS's dock and bar, but has full Windows taskbar parity.

Built with C# / .NET 9 / WPF and [ManagedShell](https://github.com/cairoshell/ManagedShell).

## Project status

> [!NOTE]
> I made TaskBarOne for myself, with my own setup and habits in mind. I'm sharing it in case it's useful to someone else, but long-term support is not guaranteed.
>
> - **It's feature-complete.** It does what I need, and I don't plan to add new features. Feature requests will likely go unanswered.
> - **Updates will be limited to:** major bug fixes, crashes or breakage caused by Windows updates, and performance improvements.
> - **Bugs get fixed if they affect me or are serious enough to need it.** Smaller issues that don't come up on my machines may stay open.
>
> You're welcome to fork it and change it however you like.

## Download

Get `TaskBarOne-Setup-<version>.exe` from the [Releases](../../releases) page and run it. It installs per user, needs no admin rights and no .NET, and works on Windows 10 (2004+) and Windows 11, x64.

## Build from source

Requirements: the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0), and [Inno Setup 6](https://jrsoftware.org/isinfo.php) for the installer (`winget install JRSoftware.InnoSetup`).

```powershell
pwsh ./install.ps1
```

This builds a precompiled Release build, installs it to `%LOCALAPPDATA%\Programs\TaskBarOne` and starts it. Run it again after pulling changes. If **Start with Windows** is on, it's pointed at the installed copy. `./install.ps1 -Uninstall` removes the program; settings and pins stay.

For another PC, `pwsh ./build-installer.ps1` makes a single setup file in `artifacts\` (needs Inno Setup 6). It installs per user, without admin rights, and doesn't need .NET.

## Run from source (development)

```powershell
dotnet run --project src/TaskBarOne
```

## Quit

- Right-click the bar → **Quit TaskBarOne**, or
- press **Ctrl+Alt+Shift+Q**.

Quitting brings the stock Windows taskbar back. If TaskBarOne crashes or is killed, a small watchdog process restores the stock taskbar too. As a last resort, restarting Windows Explorer from Task Manager also restores it.

Errors are logged to `%LOCALAPPDATA%\TaskBarOne\error.log` (over 1 MB, it moves to `error.old.log`).

## Using it

- **Apps:** click to switch or minimize, Shift+click or middle-click for a new window, right-click for recent items, window list, pin/unpin and close. Drag icons to reorder.
- **Previews:** hover an open app to see live previews of its windows.
- **Folder stacks:** right-click the bar → **Add folder stack…**, or drop a folder from File Explorer onto the apps. A stack sits after the apps; click it to fan out its newest 30 files, click one to open it or drag it out to another app. Right-click a stack to sort by name, move it, open the folder or remove it.
- **Keyboard:** Win+1…9 (and Win+0) switch to the app at that position; add Shift for a new window.
- **Status area:** click network/volume/battery for quick settings, scroll on it to change volume, middle-click to mute. The clock opens the calendar and notifications.

## Settings

Right-click an empty part of the bar → **TaskBarOne settings…**, or start TaskBarOne again while it's running. Changes apply immediately and are saved to `%LOCALAPPDATA%\TaskBarOne\settings.json`.

- **Appearance:** bar or floating dock, bottom or top, solid/glass/frosted background, colour and opacity, size (or drag the bar's inner edge), icon size, alignment, the open-app marker, the highlight colour (blue or the Windows accent), magnify on hover.
- **Dock:** roundness, distance from the edge, and sitting over windows (per display).
- **Auto-hide:** per display, with an optional clock that stays in the corner, the animation and its speed, and the hide delay.
- **Widgets:** System monitor (RAM, CPU, GPU, ping) and Now playing, next to the apps or the tray.
- **Displays** and **General:** bars on every display, which apps each shows, the same physical size everywhere, the clock, start with Windows.

## Multiple displays

There is a bar on every display, or only on the main one. Apps show on every bar, or only on the bar of the display their window is on, matching Windows' "Show my taskbar apps on" option. Other displays' bars carry the apps, the clock and show-desktop; the tray is on the main bar.

With **Same physical size on every display** on, every bar is as tall in millimetres as the main display's. Each monitor's real size comes from its EDID. If a monitor doesn't report its size, its bar follows Windows scaling instead.

## Pins

On first run, TaskBarOne imports the stock taskbar's pins in the same order. After that it keeps its own list in `%LOCALAPPDATA%\TaskBarOne\pins.json`:

- Pins added or removed in Windows (for example Start → **Pin to taskbar**) show up as soon as Windows writes them.
- Pinning, unpinning and dragging to reorder in TaskBarOne only change TaskBarOne's list. Windows' own pins are never modified.

## Resource use

Measured on the installed build with two monitors, after start-up:

| | |
|---|---|
| Memory (Task Manager) | ~30 MB, plus ~4 MB for the watchdog |
| Idle CPU | ~0.1–0.2 % of one core |

The bar draws in software: its surfaces are tiny, and this keeps the graphics driver out of the process. Changes to pins and tray settings arrive as Windows notifications, not polling.

## Troubleshooting

- `TASKBARONE_DEBUG_WINDOWS=1` logs each window's app ID, path, monitor and progress. This helps when a window doesn't join its pinned icon.
- `TASKBARONE_DEBUG_FULLSCREEN=1` logs the bar stepping behind fullscreen apps and coming back. This helps when a game or video still shows the bar.
- `TASKBARONE_DEBUG_MEMORY=1` logs the managed heap size 10 seconds after start.

## Known rough edges

Worth reporting as an issue if you hit them:

- [ ] An app's window doesn't join its pinned icon, or one app shows two icons.
- [ ] An icon looks blurry, cropped or fringed.
- [ ] A tray icon's left, right or double click does nothing, or its menu opens in the wrong place.
- [ ] Previews show black or the wrong window (common for minimized windows of some apps).
- [ ] After sleep, a resolution change or plugging in a monitor, a bar is missing, the wrong size or overlapping.
- [ ] A full-screen game or video still shows the bar.
- [ ] Win+number opens the Start menu or goes to the wrong app.
- [ ] Anything that feels slow, jumpy or "not quite right".

## Roadmap

- **v1: parity.** Open and pinned apps, the tray and status area, icon size, alignment, multiple monitors, the same physical size on every monitor.
- **v2: looks.** Floating dock, glass/frosted/solid styles, resizing, magnification.
- **v3: widgets.** Auto-hide for the bar, the top edge, System monitor and Now playing widgets.
- **v4: polish.** Lowest resource use: Windows events instead of polling, fewer repaints.

## License

[MIT](LICENSE). Uses [ManagedShell](https://github.com/cairoshell/ManagedShell) (Apache-2.0).
