# WorkLapse: build plan (version 2)

(Working title. Rename freely.)

A free, personal Windows app that quietly takes full-resolution snapshots while I work in creative apps, lets me scrub through my progress on a timeline, and exports timelapses per app, per day or per session.

**In one line: invisible while I work, beautiful when I open it.**

## Instructions for Claude Code

- Read this whole file before writing code. If code from version 1 of this plan exists, compare it with this file and tell me what to keep before changing anything.
- Build one milestone at a time. After each, run its checks, tell me what to test by hand, and wait for my OK.
- When things conflict: **no stutter in the creative app > low memory > never losing captures > simplicity > features**.
- Don't add anything listed under "Out of scope".
- **Status, 23 Dec 2026:** Milestones 1 to 5 are built. What is still untested is listed at the end of `NOTES.md`. Milestone 6 has not started.
- Items marked **VERIFY** are assumptions. Test them on this PC before relying on them.
- Memory and speed numbers here are targets, not measurements. Record real ones in `NOTES.md`. If a target can't be met, show me the numbers instead of hiding it.

## Target machine

- Windows PC, Intel Core Ultra 7 265K, RTX 5070 Ti, 32 GB RAM, main monitor plus a tablet monitor
- Build and test on this PC, not a Mac.
- First step: record the Windows version and each monitor's resolution, scaling and HDR state in `NOTES.md`.

## The key decision: two small programs

| | **Recorder** | **Viewer** |
|---|---|---|
| Job | Tray icon, app detection, snapshots | Timeline, export, settings |
| Runs | All the time | Only while its window is open |
| Built with | C# / .NET 10, Native AOT, direct Win32 calls, **no UI framework** | C# / .NET 10, WPF with a custom dark theme |
| Memory when not in use | Tiny | Zero; closing the window ends the process |

A good-looking UI needs a UI framework, and that costs memory. Splitting the app means that cost exists only while I'm looking at the window.

- They share the captures folder and one settings file. The Viewer tells the Recorder when settings change, using a simple Windows message.
- The Recorder never loads thumbnails, video code or the UI framework.
- Either one can crash or close without affecting the other.

## Recorder

### States

| State | When | What it does |
|---|---|---|
| **Recording** | A followed app is in front and I'm active | One snapshot per interval |
| **Idle** | Followed app in front, no input for 2 minutes | Nothing until I return |
| **Waiting** | Some other app is in front | Nothing. No timers |
| **Asleep** | A game or other non-followed app is full screen, or the PC is locked | Nothing. All buffers freed, unused memory handed back to Windows |
| **Paused** | I paused it | Nothing until I resume |
| **Error** | Low disk space, missing folder, repeated failures | Stops and shows a warning icon |

- Windows tells the Recorder when the front app changes (`SetWinEventHook`, out-of-context, so nothing is injected into other programs). It does not keep checking.
- **Asleep can't mean literally zero memory:** a tiny process has to remain to notice the game closing. The target is under 15 MB, about 0% CPU and zero GPU.
- **A followed app going full screen must keep recording.** Blender or Resolve in full screen is work, not a game. Only non-followed apps trigger Asleep.
- Wait 1 second after a followed app comes to the front before the first snapshot, so quick Alt+Tabs aren't recorded.
- Just before saving, confirm a followed app is still in front. If not, discard the frame.
- Never build a backlog. If a snapshot is still being saved when the next is due, skip the next one.

### Which screen it records

One setting, three choices:

| Choice | Behaviour |
|---|---|
| **Follow me** (default) | Records the monitor where I'm working in the app |
| **Main window only** | Always records the monitor holding the app's main window |
| **Every window separately** | One track for each monitor that has a window of that app |

**Follow me** rules, checked only when a snapshot is due:

1. Find the monitor under the cursor.
2. Switch to it only if the window under the cursor belongs to the followed app. Moving to the tablet to sculpt switches; glancing at a browser or PureRef on another monitor does not.
3. Ignore the app's small pop-ups (preferences, file dialogs, render windows covering under 25% of a monitor).
4. If unsure, stay on the last monitor used. If there isn't one, use the monitor with the app's active window.
5. **VERIFY** that the pen moves the cursor position Windows reports. If not, use the app's active window.

**Main window** means the app's largest normal window when the session starts. Keep it until it closes.

**Every window separately** takes the monitors one after another using the same buffer, so memory stays flat.

It always records the whole monitor, so frames don't jump in size when a window is resized. Notifications and other visible windows can therefore appear; say so in Settings.

### Image quality

- **Native monitor resolution by default.** Settings can limit it to 1440p, 1080p or 720p to save space. The Recorder must be per-monitor DPI aware (v2), or scaled monitors will be captured at the wrong size.
- JPEG quality 92 with full colour detail (4:4:4), using the encoder built into Windows (WIC). No extra image library.
- **VERIFY** 4:4:4 works through WIC and compare file size with 4:2:0. If the difference isn't visible in viewport lines and text, use the smaller.
- Skip a frame if nothing changed. Compare a small greyscale copy (about 160x90) and look at the most-changed block, not the average, so small sculpt strokes still count.

### Capture method

1. Start with GDI `BitBlt` from the desktop. It needs no graphics device, so it is the lowest-memory option.
2. **VERIFY** that Blender, Houdini, After Effects and Resolve viewports aren't black, colours are right on an HDR monitor, and there is no hitch at full resolution.
3. If it fails, use `Windows.Graphics.Capture` in a small helper process that exists only while Recording. The graphics driver's memory then never sits in the always-on Recorder.

### Keeping it light

- One worker thread does everything after capture: compare, encode, write. Below-normal priority with EcoQoS so Windows favours efficiency cores.
- A raw 4K frame is about 33 MB, and there's no avoiding it for the moment of the snapshot. Allocate **one** buffer and release it after each snapshot. If that causes hitches, keep it only while Recording.
- Write to a temporary file, then rename, so a crash can't leave a broken image.
- No database, no logging by default, no network code. (The Viewer's update check is the one exception in the app.)

## Files

The default folder is `Pictures\Worklapse`.

```
Worklapse\
  2026-12-23\
    Blender\
      20261223_143005_123_A.jpg      A = monitor
      20261223_143015_118_B.jpg
    Houdini\
```

- Filenames use 24-hour time so they sort correctly. **Everything on screen uses 12-hour time (2:30 pm).**
- Monitor letters are tied to the physical monitor and saved in settings, so they survive unplugging.
- **A work day ends at 4:00 am**, so a late night stays in one day. Adjustable.
- **Never delete captures automatically.** Stop with a warning below 10 GB free.

### Sessions

A session is one app's work without a break longer than 15 minutes (adjustable). A quick trip to After Effects doesn't split a Blender session.

The Viewer works sessions out from file times. Nothing extra is saved, and changing the break length regroups everything instantly.

### Disk space

Full resolution uses real space. Rough guess for an 8-hour day at 10 seconds (about 2,900 frames): **3 to 5 GB at 1440p, 6 to 10 GB at 4K**. Skipped frames reduce this. Measure and correct these numbers. The Viewer always shows space used.

## Viewer

### Main window

```
+----------------------------------------------------------------+
|  WorkLapse      <  Wed 23 Dec  >    Day  Week  All       ⚙     |
|                                                                |
|  +----------------------------------------------------------+  |
|  |                                                          |  |
|  |                     large preview                        |  |
|  |                                                          |  |
|  +----------------------------------------------------------+  |
|   Blender · 2:30 pm · Session 2                    ▶  1x  ⛶   |
|                                                                |
|   Blender   ▓▓▓▓▓▓▓▓▓      ▓▓▓▓▓▓▓▓▓▓▓▓          3h 40m        |
|   Houdini             ▓▓▓▓                       1h 05m        |
|   AE                                    ▓▓▓▓▓    1h 20m        |
|             10 am     12 pm     2 pm     4 pm                  |
|                          ▲                                     |
|                                              [ Export ]        |
+----------------------------------------------------------------+
```

### Apps

- **Apps** shows one card per app: latest picture, hours, frames, days and last use.
- Opening a card shows everything recorded in that app. Day and Week then stay inside it.
- **All apps** or Esc goes back.

### Timeline

- **Scrub:** drag anywhere to see my progress. Arrow keys step one frame; Space plays.
- **Day, Week, All:** All runs from my first capture to now.
- One row per app, one block per session. Click a block to select that session, click an app name to select its whole day, drag to select any range.
- Toggle **Skip gaps** (on by default) to remove breaks so scrubbing is continuous.
- If two monitors were recorded, "Follow me" plays as one timeline. Separate tracks get a small monitor switch above the preview.
- Playback comes straight from the images, so **every session, app and day is already a timelapse without rendering anything**.
- Hours per app come from frame times. A gap counts as work only if it is shorter than the idle limit. Label them as estimates.
- Delete a selected range by sending it to the Recycle Bin, after confirming. For private things captured by accident.

Smooth scrubbing: decode at preview size while dragging, load full resolution when I stop. Read ahead a few frames, cap the image cache at 100 MB, and read file lists in the background so the window opens immediately.

### Export

Export uses whatever is selected. Three choices, one button:

- **Length:** natural, 15 s, 30 s, 60 s, or custom
- **Shape:** original, 1080p, 1080x1920 vertical
- **Make:** one video, one per app, or one per session

Details:
- Uses FFmpeg as a separate low-priority process. If missing, offer a button that installs it for WorkLapse only; never download it silently.
- "Original" uses the largest monitor size in the selection. Fit and pad other frames; never stretch.
- H.264, `yuv420p`, even dimensions. Try `h264_nvenc` and fall back to a CPU encoder.
- Above 4096 pixels wide, use HEVC or offer to scale to 4K. **VERIFY** the encoder limit.
- Warn if a followed app is open, since exporting may slow it down.
- Cancel leaves no partial file. Exporting never changes the captures.

### Settings (one short page)

- **Apps:** switches, plus adding an app from an .exe, a shortcut or the apps that are open. Added apps can be removed
- **Detail:** Light (30 s), **Normal (10 s)**, Detailed (5 s), or custom
- **Image size:** Full, 1440p, 1080p, 720p
- **Screen:** Follow me, Main window only, Every window separately
- **Captures folder** and space used
- **Start with Windows**
- **Updates:** version, "Check for updates", and a switch for checking when the window opens
- **Advanced** (collapsed): idle limit, session break, day end time, JPEG quality, skip unchanged frames, and per-app "keep recording while idle" for renders and sims

### Updates

- New versions come from this project's public GitHub releases. The Viewer checks when it opens and offers an update; nothing installs without a click.
- No sign-in is needed.
- The download is checked before use. If replacing files fails, the old version is put back.
- A paused Recorder stays paused after an update.

### Look and feel

- Dark and quiet. My captures supply the colour; the interface stays out of the way.
- Near-black neutral background (#111214), slightly lighter panels (#1A1B1E), soft white text (#E8E8EA), muted grey for secondary text (#9A9BA1), one warm accent (#FF7A45) for the playhead and main button only.
- Each app's timeline blocks get their own muted colour.
- Segoe UI Variable, two sizes and two weights at most.
- Separate areas with space, not boxes and lines. No gradients, glow or decorative icons.
- Animations under 150 ms, and none if Windows animations are turned off.
- Friendly empty state: "Nothing recorded yet. Open Blender and start working."
- Must be readable at 100% and 150% scaling, and usable at 1100x700.

### Tray

- Left click opens the Viewer.
- Right click: status ("Recording Blender, 412 frames today"), Pause / Resume, Pause for 1 hour, Open, Quit.
- Icon:
  - **Idle look:** grey, whenever it isn't recording (Waiting, Idle, Asleep, Paused).
  - **Recording look:** accent dot.
  - **Snapshot look:** a small camera with a flash for about 250 ms after a snapshot is saved, then back to Recording. Subtle, one swap each way, never a loop. Skipped snapshots don't flash.
  - **Error look:** warning mark.
- Icons are loaded once and swapped. Windows 11 may hide the icon behind the ^ arrow, so first run explains how to keep it visible.
- Ctrl+Alt+P pauses and resumes. Changeable, in case it clashes with another app.

### Sounds

- One soft rising sound when a timelapse starts, one falling sound when it ends. **Never a sound for a snapshot.**
- **Start** plays with the first snapshot of a new session, and on Resume.
- **End** plays on Pause or Quit, or when the session's app closes. If I simply stop working, the session ends silently, since a sound 15 minutes later would be confusing.
- Alt+Tab, short breaks and switching between followed apps make no sound.
- On by default, with one switch in Settings.

### First run

One screen: "We found these apps", with switches already on, a captures folder, and **Start**. Nothing else.

## App presets

Show installed apps first with their switches on. Put the rest under "Show all". Match .exe names ignoring case. **VERIFY** names against what is installed; allow patterns, since some include version numbers.

| Group | Apps and likely .exe names |
|---|---|
| 3D | Blender `blender.exe`; Houdini `houdini.exe`, `houdinifx.exe`, `houdinicore.exe`, `hindie.exe`, `happrentice.exe`; ZBrush `ZBrush.exe`; Maya `maya.exe`; Cinema 4D `Cinema 4D.exe`; 3ds Max `3dsmax.exe` |
| Texturing | Substance 3D Painter `Adobe Substance 3D Painter.exe`; Substance 3D Designer `Adobe Substance 3D Designer.exe` |
| Video and VFX | After Effects `AfterFX.exe`; DaVinci Resolve `Resolve.exe`; Premiere Pro `Adobe Premiere Pro.exe`; Nuke `Nuke*.exe` |
| 2D | Photoshop `Photoshop.exe`; Illustrator `Illustrator.exe`; Krita `krita.exe`; Clip Studio Paint `CLIPStudioPaint.exe`; Figma `Figma.exe` |
| Game engines | Unreal `UnrealEditor.exe`; Godot `Godot*.exe`; Unity `Unity.exe` |

Several .exe names for one app share one switch and one folder.

## Performance targets

Memory is "Memory (active private working set)" in Task Manager's Details tab.

| Measure | Target |
|---|---|
| Recorder, Waiting or Asleep | Under 15 MB, about 0% CPU, zero GPU |
| Recorder, Recording, between snapshots | Under 25 MB |
| Recorder, brief peak during a 4K snapshot | Under 80 MB |
| Average CPU while Recording at 10 s | Under 1% |
| Viewport frame time at a snapshot | No repeatable spike above normal variation |
| Viewer closed | No process |
| Viewer open | Under 300 MB, opens in under 1.5 s |

- Compare a heavy Blender or Houdini scene with the Recorder off and on, for 5 minutes each.
- Use PresentMon to line up viewport frame times with snapshot times. **VERIFY** it can track each app; otherwise judge by eye while orbiting.
- Stress test at a 2-second interval so hitches are easier to spot.

## Milestones

### 1. Capture test
A console program that captures the monitor under the cursor at full resolution every 2 seconds and logs timing and memory.
- [ ] Blender, Houdini, After Effects and Resolve appear correctly, not black
- [ ] Image size matches the true resolution on both the main and tablet monitors
- [ ] No visible hitch while orbiting a heavy viewport, sculpting, or playing a timeline
- [ ] Memory falls back after each snapshot
- [ ] Capture method chosen, numbers in `NOTES.md`

**Stop here and review with me. If this isn't smooth, nothing else matters.**

### 2. Recorder
- [ ] Records only while a followed app is in front; no browser frames after Alt+Tab
- [ ] Sculpting on the tablet monitor switches recording to it
- [ ] Moving the cursor to a browser on another monitor does not switch
- [ ] All three screen modes work with two Blender windows on two monitors
- [ ] A full-screen game puts it to sleep; closing the game wakes it
- [ ] Full-screen Blender keeps recording
- [ ] Idle, lock, sleep and unplugging a monitor all recover
- [ ] Pen input counts as activity
- [ ] Start and end sounds play once per timelapse; none for snapshots or Alt+Tab
- [ ] Tray icon shows idle, recording and the brief snapshot camera
- [ ] Memory targets met

Until Settings exists, edit the settings file by hand.

### 3. Viewer and timeline
- [ ] Scrubbing a full day feels smooth, with no blank frames
- [ ] Day, Week and All work, with sessions grouped correctly
- [ ] A session crossing midnight stays together
- [ ] Opens quickly with 50,000 captures (generate test files)
- [ ] Closing it leaves no process
- [ ] Take screenshots at 100% and 150% scaling and review the look with me

### 4. Settings and first run
- [ ] Finds installed creative apps
- [ ] Changes apply without a restart
- [ ] A damaged settings file falls back to defaults
- [ ] Starts with Windows after a real reboot, with no admin rights

### 5. Export
- [ ] One video, one per app, and one per session all work
- [ ] Two monitor sizes in one video export without stretching
- [ ] Vertical 30-second export plays on a phone
- [ ] Cancel leaves no partial file

### 6. Full-day test and packaging
- [ ] A full workday with no crash, missed sessions or memory growth
- [ ] Low disk space and a missing folder are handled clearly
- [ ] One folder with both programs and a short README
- [x] An installer that needs no administrator rights and no separate .NET, with a clean uninstall that keeps captures and settings

Windows SmartScreen may warn because the app isn't signed. That is expected for a personal app.

## Automated tests

Keep Windows calls behind interfaces so this logic can be tested without a desktop:
- State changes, including full-screen games and full-screen followed apps
- Monitor choice for all three screen modes
- App matching, including patterns and grouped names
- Filenames, the 4:00 am day end, and session grouping
- Unchanged-frame check
- Even frame selection for a fixed length
- Settings recovery

## Suggested structure

```
WorkLapse/
  docs/PLAN.md
  docs/NOTES.md                 measurements and decisions
  src/WorkLapse.Core/         shared logic: states, naming, sessions, settings
  src/WorkLapse.Recorder/     tray and capture (Native AOT)
  src/WorkLapse.Viewer/       timeline, export, settings (WPF)
  src/WorkLapse.CaptureTest/  milestone 1
  tests/WorkLapse.Tests/
```

Core must stay compatible with Native AOT: no reflection-based JSON; use source generation.

## Privacy

- Captures and settings stay on this PC. The only network requests are update checks and downloads from GitHub.
- The tray icon always shows when it is recording.
- Check captures before sharing: client work under NDA may be visible.

## Out of scope

Audio recording, webcam, cloud, accounts, telemetry, continuous video recording, video editing, plugins for creative apps, Mac support, updates that install without asking.

## Ideas for later

- Pack old days into high-quality video to save space, deleting images only after checking the result
- Group by project, using the file name in the window title
- Before / after image from the first and last frame of a session
