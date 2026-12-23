<div align="center">

<img src="docs/images/logo.png" width="96" alt="WorkLapse logo">

# WorkLapse

**Automatic timelapses of your creative work, on Windows.**

WorkLapse quietly takes a snapshot every few seconds while you work in Blender, Photoshop, Houdini and other creative apps. Scrub back through your day, then export a timelapse in a few clicks.

[![Latest release](https://img.shields.io/github/v/release/itmesato/WorkLapse?label=release&color=ff7a45)](https://github.com/itmesato/WorkLapse/releases/latest)
[![Build](https://github.com/itmesato/WorkLapse/actions/workflows/build.yml/badge.svg)](https://github.com/itmesato/WorkLapse/actions/workflows/build.yml)
[![Licence](https://img.shields.io/github/license/itmesato/WorkLapse?color=6f8faf)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%2011-6f8faf)

[![Download for Windows](https://img.shields.io/badge/Download_for_Windows-ff7a45?style=for-the-badge&logoColor=white)](https://github.com/itmesato/WorkLapse/releases/latest/download/WorkLapse-Setup.exe)

[Features](#features) · [Screenshots](#screenshots) · [Install](#install) · [How to use it](#how-to-use-it) · [Privacy](#privacy) · [FAQ](#faq) · [Contributing](CONTRIBUTING.md)

<img src="docs/images/tour.gif" width="900" alt="Scrubbing through a day of work in WorkLapse and opening the export window">

</div>

## Why WorkLapse

Recording your screen all day makes huge files and can slow down heavy projects. Remembering to press record is worse. WorkLapse starts by itself when you open a creative app, stops when you stop, and keeps only what a timelapse needs.

<div align="center">
<img src="docs/images/timelapse.gif" width="640" alt="A timelapse of a low-poly island being modelled, from a flat grid to a finished sunset scene">
<br><sub>Hours of modelling in a few seconds. All pictures on this page use sample artwork.</sub>
</div>

## Features

- **Records by itself.** Snapshots are taken only while a creative app is in front and you're active. Browsers, chats and games are ignored.
- **Light.** The part that runs all day is a tiny tray program using under 3 MB of memory. The main window closes completely when you close it.
- **Follows you across monitors.** It records the screen you're working on, not the one with your music on it.
- **One timeline for everything.** See your work by app, day or week, with breaks removed, and scrub through it instantly.
- **Quick exports.** Choose a length, a shape (original, 1080p or vertical) and one video, one per app or one per session.
- **Full quality.** Snapshots are saved at your monitor's own resolution, or smaller to save space.
- **Private.** No account, no tracking and no cloud. Everything stays on your PC.
- **Free and open source,** with updates built in.

## Screenshots

<table>
  <tr>
    <td width="50%" valign="top"><img src="docs/images/day.png" alt="Day view with a preview and a timeline of four apps"><br><b>Your day.</b> One row for each app, one block for each session.</td>
    <td width="50%" valign="top"><img src="docs/images/week.png" alt="Week view showing three days of work"><br><b>Your week.</b> The same timeline across several days.</td>
  </tr>
  <tr>
    <td valign="top"><img src="docs/images/export.png" alt="Export window with length, shape and number of videos"><br><b>Export.</b> Three choices and one button.</td>
    <td valign="top"><img src="docs/images/settings.png" alt="Settings page with apps and snapshot options"><br><b>Settings.</b> Choose the apps, how often, the image size and the screen.</td>
  </tr>
  <tr>
    <td colspan="2"><img src="docs/images/apps.png" alt="Apps view with a card for each app"><br><b>Your apps.</b> Open one to see everything you've ever recorded in it.</td>
  </tr>
</table>

## Install

1. Download **[WorkLapse-Setup.exe](https://github.com/itmesato/WorkLapse/releases/latest/download/WorkLapse-Setup.exe)** and open it. It doesn't need administrator rights.
2. Check the list of apps and press **Start**. Nothing is recorded before that.

> [!NOTE]
> **Windows may show "Windows protected your PC".** This appears because the installer isn't signed with a paid certificate. If you downloaded it from this page, choose **More info**, then **Run anyway**.

**Requirements:** 64-bit Windows 11. Windows 10 (version 2004 or later) should work but hasn't been tested yet. [Reports are welcome](https://github.com/itmesato/WorkLapse/issues/new/choose).

**Updating:** when a new version is out, an **Update** button appears at the top of the window.

**Removing:** use **Settings > Apps** in Windows. Your snapshots, videos and settings stay until you delete them.

## How to use it

WorkLapse lives beside the clock. Click its icon to open your day, or right-click it to pause or quit.

| Icon | Meaning |
|:---:|---|
| <img src="docs/images/tray-idle.png" width="24" alt="Grey ring"> | Waiting for a creative app, or paused |
| <img src="docs/images/tray-recording.png" width="24" alt="Ring with an orange dot"> | Recording |
| <img src="docs/images/tray-snapshot.png" width="24" alt="Camera"> | Taking a snapshot |
| <img src="docs/images/tray-error.png" width="24" alt="Warning triangle"> | Needs attention, such as low disk space |

### Controls

| Action | Result |
|---|---|
| Drag across the rows, or <kbd>←</kbd> <kbd>→</kbd> | Scrub |
| <kbd>Space</kbd> | Play or pause |
| <kbd>F</kbd> | Full screen |
| Click a block | Select that session |
| Click an app name beside the timeline | Select all of that app |
| Drag along the times, or <kbd>Shift</kbd> and drag | Select any range |
| <kbd>Esc</kbd> | Clear the selection or go back |
| <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>P</kbd> | Pause or resume recording, from any app |

**Export** uses whatever is selected, or everything on screen if nothing is.

### Supported apps

| Type | Apps |
|---|---|
| **3D** | Blender, Houdini, ZBrush, Maya, Cinema 4D, 3ds Max |
| **Texturing** | Substance Painter, Substance Designer |
| **Video and VFX** | After Effects, DaVinci Resolve, Premiere Pro, Nuke |
| **2D** | Photoshop, Illustrator, Krita, Clip Studio Paint, Figma |
| **Game engines** | Unreal, Unity, Godot |

**Using something else?** Go to **Settings > Add an app or shortcut** and choose its shortcut or .exe file.

### Exporting needs FFmpeg

[FFmpeg](https://ffmpeg.org) is the free tool that makes the videos. If it isn't on your PC, WorkLapse shows an **Install FFmpeg** button that downloads it (114 MB), checks the file and sets it up for you. Recording and scrubbing work without it.

## Privacy

- Snapshots are saved in `Pictures\Worklapse` and never leave your PC.
- WorkLapse goes online only to check GitHub for updates, which you can turn off, and to install FFmpeg if you ask it to.
- Each snapshot shows the **whole monitor**, including notifications and other visible windows. Look through a timelapse before you share it.

## How it works

```mermaid
flowchart LR
    A[Creative app in front] --> B[Recorder<br>tray icon, always on]
    B -->|only while you work| C[Capture helper]
    C -->|JPG every 10 s| D[(Pictures\Worklapse)]
    D --> E[Viewer<br>opens when you need it]
    E -->|FFmpeg| F[Timelapse video]
```

WorkLapse is two small programs. The **Recorder** is native code with no UI framework, so it can run all day unnoticed. The **Viewer** has the timeline, export and settings, and uses memory only while its window is open. Snapshots are ordinary JPG files in dated folders, so your work is never locked inside WorkLapse.

| Measured on one PC | Result |
|---|---|
| Tray program, waiting | 1 to 2.5 MB of memory |
| Recording a 1080p screen | 20 MB of memory |
| Opening the window | 0.7 seconds |
| Jumping to another moment | about 15 milliseconds |

<sub>Windows 11, Core Ultra 7 265K, RTX 5070 Ti. Details are in the [notes](docs/NOTES.md).</sub>

## FAQ

<details>
<summary><b>Will it slow down my work?</b></summary>
<br>

Avoiding that is the project's first rule. Snapshots are taken one at a time, saved at low priority, and skipped if the last one isn't finished. If you do notice a stutter, please [report it](https://github.com/itmesato/WorkLapse/issues/new/choose) with your app and graphics card.
</details>

<details>
<summary><b>How much disk space does it use?</b></summary>
<br>

It depends on your screen. One 1440p snapshot measured about 460 KB, so eight hours at one every 10 seconds is about 1.3 GB. Snapshots where nothing changed are skipped. You can choose a smaller image size or fewer snapshots in Settings. WorkLapse never deletes your snapshots by itself, and stops recording when less than 10 GB is free.
</details>

<details>
<summary><b>Does it record games or my browser?</b></summary>
<br>

No. It records only while an app on your list is in front. It also sleeps while a game is full screen or the PC is locked. Other windows can still be visible beside your creative app, because the whole monitor is saved.
</details>

<details>
<summary><b>I added a shortcut, but the app isn't recorded.</b></summary>
<br>

Some shortcuts only start a launcher. Open the app itself, then use **Settings > Add an open app**.
</details>

<details>
<summary><b>Where are my files?</b></summary>
<br>

| Files | Folder |
|---|---|
| Snapshots | `Pictures\Worklapse` (you can change this) |
| Videos | `%USERPROFILE%\WorkLapse\Exports` |
| Settings | `%USERPROFILE%\WorkLapse\settings.json` |
</details>

<details>
<summary><b>Is there a Mac or Linux version?</b></summary>
<br>

No. WorkLapse uses Windows' own screen capture and image tools throughout.
</details>

## Build from source

You need Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Visual Studio's **Desktop development with C++** tools.

```powershell
git clone https://github.com/itmesato/WorkLapse.git
cd WorkLapse
dotnet run --project tests\WorkLapse.Tests    # run the tests
.\build.ps1 -Output .\app                     # build into the app folder
.\app\WorkLapse.exe
```

The project layout, tests and release steps are in [CONTRIBUTING.md](CONTRIBUTING.md).

## Contributing

Bug reports, ideas and pull requests are welcome. Start with [CONTRIBUTING.md](CONTRIBUTING.md), or [open an issue](https://github.com/itmesato/WorkLapse/issues/new/choose). Changes in each version are in the [changelog](CHANGELOG.md).

## Licence and credit

WorkLapse is made by [itmesato](https://github.com/itmesato) and released under the [Apache License 2.0](LICENSE). You're free to use it, change it and share your own version.

If you share your version, keep the [LICENSE](LICENSE) and [NOTICE](NOTICE) files, say what you changed, and please credit the original:

> A fork of [WorkLapse](https://github.com/itmesato/WorkLapse) by itmesato.

Built with [.NET](https://dotnet.microsoft.com), [FFmpeg](https://ffmpeg.org) and [Inno Setup](https://jrsoftware.org/isinfo.php). App names belong to their owners, who aren't connected with this project.
