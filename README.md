# WorkLapse

Quietly takes a snapshot of your screen every few seconds while you work in creative apps, then lets you scrub through your day and export timelapses. Your snapshots stay on this PC.

## Use it

1. Double-click **WorkLapse** in this folder. The first time, check the apps and press **Start**.
2. Work as usual. The tray icon shows a dot while recording and turns into a small camera when it takes a snapshot.
3. Click the tray icon to see your day. Right-click it to pause or quit. **Ctrl+Alt+P** also pauses.

In the window:

| Do this | To |
|---|---|
| Drag across the rows, or use the arrow keys | Scrub |
| Space, F | Play, full screen |
| Click **Apps**, then an app | See everything recorded in that app |
| Click **All apps**, or press Esc | Go back to your apps |
| Click a block | Select that session |
| Click an app name beside the timeline | Select all of that app |
| Drag along the times, or hold Shift and drag | Select any range |
| Esc | Clear the selection |

The gear opens Settings: apps, how often, image size, screen and folder. To record another app, use **Add an app or shortcut** there. If a shortcut only starts a launcher, open the app and use **Add an open app** instead.

Snapshots are in `Pictures\Worklapse`. The program is in `%USERPROFILE%\WorkLapse\App`, videos in `...\Exports`, and settings in `...\settings.json`.

Snapshots show the whole monitor, so check them before sharing client work. Windows may warn that the app isn't signed; that is expected for a personal app.

## Update it

When a new version is out, **Update to ...** appears at the top of the window. Settings also has **Check for updates**. WorkLapse closes, updates and opens again by itself.

This needs Git for Windows and a GitHub sign-in that can see this repository. If you're signed out, Settings shows a **Sign in** button.

## Publish a new version

```powershell
.\release.ps1 1.2.0 "What changed"
```

This builds, tests, uploads the code and publishes the release. WorkLapse can stay open. Anything saved in this folder is uploaded, except what `.gitignore` lists.

## Build it

Quit WorkLapse, then run `build.ps1` in PowerShell. Tests: `dotnet run --project tests\WorkLapse.Tests`.
