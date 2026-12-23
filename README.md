# WorkLapse

A quiet timelapse recorder for creative work on Windows. It takes a snapshot of your screen every few seconds while you work in Blender, Houdini, Photoshop and other creative apps. Then you can scrub through your day and export timelapses.

## [Download WorkLapse for Windows](https://github.com/itmesato/WorkLapse/releases/latest/download/WorkLapse-Setup.exe)

> [!IMPORTANT]
> **Windows will probably show a blue "Windows protected your PC" message.** It appears because the installer isn't signed: a signing certificate costs money every year. If you downloaded it from this page, click **More info**, then **Run anyway**.

1. Open **WorkLapse-Setup.exe**. You don't need administrator rights or anything else installed.
2. If the blue message appears, click **More info**, then **Run anyway**.
3. Check the list of apps and press **Start**. Nothing is recorded before that.

Works on 64-bit Windows 11. It should also work on Windows 10 (2004 or later), but that hasn't been tested.

## Your privacy

- Snapshots stay on your PC, in `Pictures\Worklapse`. There is no account and no tracking.
- WorkLapse goes online only to check GitHub for updates, which you can turn off in Settings, and to install FFmpeg if you ask it to.
- Each snapshot shows the **whole monitor**, including notifications and other visible windows. Check them before sharing.

## Using it

The tray icon shows a dot while recording and turns into a small camera when it takes a snapshot. Click it to see your day. Right-click it to pause or quit. **Ctrl+Alt+P** also pauses.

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

The gear opens Settings: apps, how often, image size, screen and folder. To record another app, use **Add an app or shortcut**. If a shortcut only starts a launcher, open the app and use **Add an open app** instead.

Videos are saved in `%USERPROFILE%\WorkLapse\Exports`.

### If you don't have FFmpeg

Exporting videos needs [FFmpeg](https://ffmpeg.org), a free video tool. Recording and scrubbing work without it.

If it isn't on your PC, WorkLapse shows an **Install FFmpeg** button when you press **Export**, and in Settings. It downloads 114 MB from GitHub ([gyan.dev's build](https://github.com/GyanD/codexffmpeg/releases/tag/9.1)), checks that the file is the expected one, and puts it in `%USERPROFILE%\WorkLapse\FFmpeg` for WorkLapse only. A copy on your PATH, or the one that comes with Krita, is used if you already have it.

## Updating and removing

When a new version is out, **Update to ...** appears at the top of the window. To remove WorkLapse, use **Settings > Apps** in Windows. Your snapshots, videos and settings stay until you delete them, and so does FFmpeg if WorkLapse installed it.

## Changing and sharing it

WorkLapse is open source under the [Apache License 2.0](LICENSE). You can use it, change it and share your own version, also commercially.

If you share your version, keep the [LICENSE](LICENSE) and [NOTICE](NOTICE) files, say which files you changed, and give credit. This line is enough:

> A fork of [WorkLapse](https://github.com/itmesato/WorkLapse) by itmesato.

Also change `RepositoryUrl` in `Directory.Build.props` to your own repository. Otherwise your version will update itself back to this one.

## For developers

You need the .NET 10 SDK, the Visual Studio C++ tools and Inno Setup 6.

```powershell
.\build.ps1                          # build into %USERPROFILE%\WorkLapse\App (quit WorkLapse first)
dotnet run --project tests\WorkLapse.Tests
.\release.ps1 1.3.0 "What changed"   # build, test, upload the code and publish; WorkLapse can stay open
```

`release.ps1` uploads everything in this folder except what `.gitignore` lists. The plan is in [PLAN.md](PLAN.md), measurements and decisions are in [NOTES.md](NOTES.md).
