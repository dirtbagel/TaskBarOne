# TaskBarOne

A lightweight replacement taskbar for Windows 11. It's simple like macOS's dock and bar, but has full Windows taskbar parity.

Built with C# / .NET 9 / WPF and [ManagedShell](https://github.com/cairoshell/ManagedShell).

## Project status

> [!NOTE]
> I made TaskBarOne for myself, with my own setup and habits in mind. I'm sharing it in case it's useful to someone else, but long-term support is not guaranteed.
>
> - **It's being worked on again.** 1.0.0 was the redesign and 1.1.0 added app groups and a real fan, 1.1.1 made everything move smoothly, and 1.1.2 keeps the icons steady under the cursor. What comes next depends on what turns up in daily use.
> - **I decide what goes in.** You're welcome to open an issue, but it may stay open if it doesn't come up on my machines.
>
> You're welcome to fork it and change it however you like.

## Download

Get `TaskBarOne-Setup-<version>.exe` from the [Releases](../../releases) page and run it. It installs per user, needs no admin rights and no .NET, and works on Windows 10 (2004+) and Windows 11, x64.

### Updates

TaskBarOne looks for a new version on GitHub once a day and downloads it. When one is ready, a small download button appears by the tray. Nothing is installed until you click it, or **Install** in settings under **General**. The taskbar goes away for a few seconds while it's replaced.

The download is checked against the SHA-256 fingerprint GitHub holds for it, and thrown away if it doesn't match. The only thing sent is an ordinary request to GitHub for the latest release. You can turn the automatic part off and check by hand. Version 0.1.0 can't update itself, so install the next one from the Releases page.

## Build from source

Requirements: the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0), and [Inno Setup 6](https://jrsoftware.org/isinfo.php) for the installer (`winget install JRSoftware.InnoSetup`).

```powershell
pwsh ./install.ps1
```

This builds a precompiled Release build, installs it to `%LOCALAPPDATA%\Programs\TaskBarOne` and starts it. Run it again after pulling changes. If **Start with Windows** is on, it's pointed at the installed copy. `./install.ps1 -Uninstall` removes the program; settings and pins stay.

For another PC, `pwsh ./build-installer.ps1` makes a single setup file in `artifacts\` (needs Inno Setup 6). It installs per user, without admin rights, and doesn't need .NET.

To make a release, change `<Version>` in `src/TaskBarOne/TaskBarOne.csproj`, merge that, then push the matching tag (`v0.2.0` for 0.2.0). The release stops if the two differ.

## Run from source (development)

```powershell
dotnet run --project src/TaskBarOne   # uses your everyday settings and pins
pwsh ./install.ps1 -Test              # a test copy with its own settings, pins and log
dotnet test tests/TaskBarOne.Tests    # the checks that don't need a taskbar
```

Only one taskbar can run at a time. `-Test` closes the installed TaskBarOne, runs the new build, and starts the installed one again when you quit. The test copy keeps its files in `%LOCALAPPDATA%\TaskBarOne Test`; delete that folder to start afresh. It leaves updates and **Start with Windows** alone.

## Quit

- Right-click the bar → **Quit TaskBarOne**, or
- press **Ctrl+Alt+Shift+Q**.

Quitting brings the stock Windows taskbar back. If TaskBarOne crashes or is killed, a small watchdog process restores the stock taskbar too. After a crash it also starts TaskBarOne again, up to three times in a row. As a last resort, restarting Windows Explorer from Task Manager also restores it.

Errors are logged to `%LOCALAPPDATA%\TaskBarOne\error.log` (over 1 MB, it moves to `error.old.log`).

## Using it

- **Apps:** click to switch or minimize, Shift+click or middle-click for a new window, right-click for the app's own actions (such as a new private window), recent items, window list, pin/unpin and close. Scroll on an app with several windows to go through them. Drag icons to reorder, or hold a dragged file over an app to bring it forward and drop the file there.
- **App groups:** drag an app onto another and hold it there for a moment, or right-click it → **Group with**. The group opens as a fan. Right-click a group to rename it, open everything in it or take it apart.
- **Volume per app:** right-click an app that's playing sound for its own volume and mute.
- **Dividers and spacers:** right-click the bar → **Add divider** or **Add spacer**, then drag it where you want it. Right-click it to change or remove it.
- **More apps than fit:** the last ones move behind a **…** button.
- **Start:** click for the Start menu, right-click for Windows' menu of system tools.
- **Previews:** hover an open app to see live previews of its windows, or a closed one to see its name. Rest on a preview to see that window at full size where it is, click to switch to it, middle-click to close it, or drag it to another display to move it there.
- **Notifications:** pop-ups that older apps send through their tray icon appear by the main bar, one at a time. Click one to open it. They stay away during full-screen games.
- **Folder stacks:** right-click the bar → **Add folder stack…**, or drop a folder from File Explorer onto the apps. A stack sits after the apps; click it to fan out its newest files, click one to open it or drag it out to another app. Right-click a stack to open it as a grid of 30 files instead, sort by name, move it, open the folder or remove it.
- **Keyboard:** Win+1…9 (and Win+0) switch to the app at that position; add Shift for a new window.
- **Status area:** click network/volume/battery for quick settings, scroll on it to change volume, middle-click to mute; the level shows as you do. The clock opens the calendar and notifications.

## Settings

Right-click an empty part of the bar → **TaskBarOne settings…**, or start TaskBarOne again while it's running. Changes apply immediately and are saved to `%LOCALAPPDATA%\TaskBarOne\settings.json`. If that file is ever damaged, only the unreadable values go back to their defaults, and the damaged file is kept beside it as `settings.damaged.json`. The same goes for `pins.json`.

- **Look:** six ready-made looks, or your own: dark, light or the same as Windows; solid, glass or frosted; colour and opacity. Open apps light up in their icon's own colour, blue or the Windows accent. A window you pick on the bar can settle, rise or fade into view.
- **Taskbar:** bar or floating dock, bottom or top, alignment, size (or drag the bar's inner edge), icon size, magnify on hover, the dock's roundness and distance from the edge, and the dock sitting over windows (per display).
- **Auto-hide:** per display, with an optional clock that stays in the corner, the animation and its speed, and the hide delay.
- **Widgets:** System monitor (RAM, CPU, GPU, ping) and Now playing, next to the apps or the tray. Now playing can ignore an app, such as a browser.
- **Displays** and **General:** bars on every display, which apps each shows, the same physical size everywhere, the clock, start with Windows, updates, and a backup of your settings and pins in one file.

The first start opens a small window with the looks and the few other choices worth making at the beginning. Everything stops moving when Windows' **Animation effects** are off, and high contrast is respected.

### What the window animations can't do

They play when you switch to a window from the bar or its previews. Opening, minimising and restoring keep Windows' own animations, and so does Alt+Tab. Windows doesn't let one app replace another's animations. Version 1.1.0 moved windows about as they opened, but that can only begin once a window is already on screen, which showed as a jolt.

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
- `TASKBARONE_DEBUG_MOTION=1` logs how evenly the animations ran: the number of steps, the longest wait between two and the most work in one.
- `TASKBARONE_DEBUG_UPDATE=1` takes this copy for an old one, so the latest published version is always offered. It installs for real, even if it is older.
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
- **1.0: the redesign.** One material everywhere, light and dark looks, app colours, new settings, first-start window.
- **1.1: movement.** App groups and folder stacks in a real fan, animated windows, better previews, volume per app, dividers, and picking everything up again after sleep.
- **1.1.1: smoother movement.** Everything moves in step with the screen, and windows you switch to come into view without a jolt.
- **1.1.2: steady hover.** Magnified icons no longer tremble along with your hand, moving takes less memory and processor time, and hidden tray icons can be double-clicked.

## License

[MIT](LICENSE). Uses [ManagedShell](https://github.com/cairoshell/ManagedShell) (Apache-2.0).
