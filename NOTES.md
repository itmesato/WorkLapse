# WorkLapse: measurements and decisions

## This PC (23 Dec 2026)

- Windows 11 Pro 25H2, build 26200.8653. RTX 5070 Ti, plus Intel graphics.
- No version 1 code existed.

| Monitor | Resolution | Scaling | Refresh | HDR |
|---|---|---|---|---|
| A (main) | 2560x1440 | 100% | 200 Hz | **On** |
| B | 2560x1080 | 100% | 60 Hz | Off |
| C | 1920x1080 | 100% | 60 Hz | Off |

Windows reports an LG UltraWide, a GAOMON PD1320 pen display and a BenQ EW270Q. There is no 4K monitor, so 4K numbers can't be measured here.

Apps found: Houdini 22 (`houdini.exe`, seen running), Krita, After Effects 2026, Photoshop 2026, Substance 3D Painter, Blender Launcher. Resolve and `blender.exe` were not found in the usual places; check where Blender Launcher keeps its versions.

## Milestone 1: capture methods

Native AOT build. JPEG quality 92, 4:4:4. Houdini in front with a heightfield. 20 snapshots per method, 1 second apart, monitor A.

| | GDI `BitBlt` | `Windows.Graphics.Capture` (wgc) |
|---|---|---|
| Capture time, median | 22 ms | 81 ms (mostly waiting, not working) |
| Save time, median | 18 ms | 17 ms |
| **Late screen refreshes during snapshots** | **19 in 20 snapshots, worst 20.7 ms** | **1 in 20 snapshots, worst 12.4 ms** |
| Normal refresh gap | 5.0 ms | 5.0 ms |
| Private memory between snapshots | 1.7 MB | 26 MB (45 MB after using all 3 monitors) |
| Private memory, peak | 16 MB | 26 MB (45 MB) |
| CPU, whole processor, 1 s interval | 0.15% | 0.11% |
| Memory growth | None seen | About 9 KB per snapshot (225 snapshots) |

- With all three monitors every 2 seconds: GDI had 59 late refreshes in 60 captures (worst 23.8 ms). wgc had 0 in 18.
- "Late" means the desktop's refresh took over 1.5 times its normal gap. It measures the desktop, not the app's own viewport, so the by-hand orbit and sculpt test still decides.
- Both methods give the same colours on the HDR monitor (identical averages over a static area). Houdini's viewport is captured correctly by both.
- Image sizes match the true resolution on all three monitors.
- One GDI capture failed with "handle is invalid" on two monitors, while Windows Security was open. Probably an admin prompt. The next snapshot worked.

**Recommendation, waiting for the hand test: wgc, in the helper process the plan describes.** GDI delays the desktop at almost every snapshot, and "no stutter" outranks memory. The tray process stays tiny either way.

For Milestone 2:
- The helper must close when not Recording. Also restart it every few hours, or find the cause of the 9 KB growth.
- Helper memory (26 MB on one monitor) is slightly over the 25 MB "between snapshots" target, before counting the tray process.

### JPEG colour detail

4:4:4 works through WIC (checked in the file headers). Same frame on monitor A: 4:4:4 533 KB, 4:2:2 490 KB, 4:2:0 472 KB. 4:4:4 costs about 13%, so keep it unless the comparison by eye says otherwise.

### Disk space

Houdini frames on monitor A were 470 to 715 KB. At 2,900 frames a day that is about 1.4 to 2 GB, below the plan's guess of 3 to 5 GB. Busy viewports and textures will be larger.

## Decisions

- **Folders.** Controlled Folder Access (Windows ransomware protection) can block builds from writing in Documents, so builds go to `%USERPROFILE%\WorkLapse`. The finished app should default to a captures folder outside Documents, Pictures, Videos and Desktop, and explain this if a write is refused.
- **Sounds** are generated in code. The test program uses about 0.7 MB more memory after playing one.

## Build

Needs the .NET 10 SDK and the Visual Studio C++ tools, both installed. In PowerShell:

```powershell
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
dotnet publish src\WorkLapse.CaptureTest -c Release -o "$env:USERPROFILE\WorkLapse\CaptureTest"
```

Without the first line, the build can't find Visual Studio's linker.

## Not tested yet

Blender, After Effects, Resolve and Krita; hitching judged by eye; pen movement as cursor position; PresentMon; HDR content brighter than normal white.

## The app (23 Dec 2026)

Milestones 2 to 5 were built together, at the user's request, so the app could be reviewed directly. The hand test of Milestone 1 (hitching) is still open. The Recorder uses wgc; `"CaptureMethod": "gdi"` in `settings.json` switches it.

| Measure | Target | Measured |
|---|---|---|
| Tray program, private working set | under 15 MB | 1 to 2.5 MB |
| Capture helper, while recording a 1080p screen | under 25 MB together | 20 MB |
| Viewer, private memory | under 300 MB | 96 MB empty, 266 MB with sample days (in the test program) |
| Double-click to a usable first-run window | under 1.5 s | 0.6 s |
| Reading 50,000 capture names | | 71 ms |
| Scrub jump to picture, median | | 22 ms |

- The helper runs only around Recording, stops 30 seconds after leaving an app, and restarts every 500 snapshots because of the 9 KB growth.
- Sounds play in a short-lived copy of the program, so the tray program never loads audio code.
- All preset apps are on by default, including ones not found on this PC. An app that isn't installed never records, and a newly installed one works at once.
- Scrubbing and range selection both needed dragging. Dragging the rows scrubs; dragging the time labels, or Shift, selects.
- Export finds FFmpeg next to the app, on the PATH, or inside Krita. Krita's copy has no NVENC or x264, so it uses Intel Quick Sync or Windows' own encoder. Encoders are tried at the real size first. A 5120x2160 HEVC export works.
- Another Claude session controlling the screen draws an orange outline, which is captured like anything else on screen.

Tested automatically: state, screen choice, matching, names, sessions, export and settings logic (31 tests); recording Houdini; pause, resume, quit; first run; damaged settings; export with mixed sizes, vertical, very wide, and cancel; Recycle Bin.

In 50 seconds with only other apps in front (terminal, search, Explorer), nothing was recorded.

Not tested yet: recovery when the capture helper is killed, sounds inside the app, tray icon and menu by eye, real Alt+Tab and full-screen games, lock, sleep, unplugging a monitor, pen input, start with Windows after a reboot, 150% scaling on a real monitor, a full workday.

## Settings crash and second round (23 Dec 2026)

- **Settings closed the Viewer** because it was built with `InvariantGlobalization`, and WPF needs the en-US culture. The window tests passed since they ran in another program without that setting. Always run `WorkLapse.ViewerShots` with the published `WorkLapse.Viewer.runtimeconfig.json` (command at the top of its `Program.cs`).
- Unexpected errors now show a message and go to `error.log` in the data folder instead of closing the window.
- Also fixed: new snapshots brought the timeline back in full screen; a custom interval left "Normal" marked; captures deleted in Explorer stayed in the timeline; adding an app during the installed-apps scan could crash; a protected folder now gives a clear message.
- Scaling to 1080p averages the covered pixels. On one 1440p screen: 460 KB full, 268 KB at 1080p, average colour difference 0.13 of 255.
- Shortcuts that only start a launcher add the launcher's .exe, which never matches. The page says so and offers the open apps.

## Updates (23 Dec 2026)

- `Updater.cs` is the only code that goes online. It asks only `api.github.com`, without signing in, since the repository is public from 1.2.0.
- Windows allows renaming files that are in use, so old files become `.old`, new ones take their place, and the next start removes the `.old` files.
- GitHub gives a SHA-256 for each release file. A download that doesn't match is refused. This catches damage, not someone with access to the GitHub account.
- `release.ps1` keeps the release as a draft until its file is uploaded.
- The repository address is in `Directory.Build.props`. If it moves, existing copies need one update from the old address first.
- Tested for real: a throwaway copy built as 1.0.9 found 1.1.0 on GitHub in 2.7 s, then downloaded, swapped and restarted in about 1 s. Its paused Recorder stayed paused. `WorkLapse.ViewerShots ... real-update` does this; run it on another desktop.
- `WorkLapse.Tests` now always uses its own temporary folder. Run from `release.ps1`, it had written test values into the real `settings.json`; that file was restored from a backup.

## Installer (23 Dec 2026)

- `installer.iss` makes `WorkLapse-Setup.exe` (47 MB) with Inno Setup 6. It installs for one person into `%LOCALAPPDATA%\Programs\WorkLapse`, or over an older copy in `%USERPROFILE%\WorkLapse\App`.
- The Viewer brings its own .NET 10: 140 MB installed instead of 5 MB. Opening takes 0.7 s and 148 MB with sample days, on this PC.
- `WorkLapse.exe --quit <folder>` closes only the copy in that folder. The installer and uninstaller use it.
- Windows 10 can't hide the capture border, so WorkLapse uses the GDI method there. **Not tested on Windows 10**, or on any PC but this one.
- The installer isn't signed, so SmartScreen warns. A signing certificate costs money every year.
- The window tests used to open one normal, visible window by accident. They now stop if any test window is on the screen.

## FFmpeg button and licence (23 Dec 2026)

- `FfmpegCard.cs` installs one exact build (gyan.dev 9.1 essentials, 114 MB) after checking its SHA-256. FFmpeg is GPL; it is downloaded from its own publisher and run as a separate program, not shipped with WorkLapse.
- If that file ever disappears from GitHub, the card says so and points to ffmpeg.org. Change `Url`, `Sha256` and `Size` to move to a newer build.
- WorkLapse is under Apache 2.0. Its `NOTICE` must stay with shared copies, which is how forks give credit.
