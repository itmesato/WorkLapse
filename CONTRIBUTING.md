# Contributing to WorkLapse

Thank you for helping. Bug reports, ideas, documentation and code are all welcome.

## Reporting a problem

[Open an issue](https://github.com/itmesato/WorkLapse/issues/new/choose) and fill in the form. **Check screenshots before you attach them:** WorkLapse saves the whole monitor, so they can show private windows.

For security problems, follow [SECURITY.md](SECURITY.md) instead.

## Suggesting a change

For anything larger than a small fix, open an issue first so we can agree on the idea before you spend time on it. When goals conflict, this is the order:

1. No stutter in the creative app
2. Low memory use
3. Never losing snapshots
4. Simplicity
5. Features

## Setting up

You need Windows 11, the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Visual Studio's **Desktop development with C++** tools. [Inno Setup 6](https://jrsoftware.org/isinfo.php) is needed only to make the installer.

```powershell
dotnet run --project tests\WorkLapse.Tests    # run the tests
.\build.ps1 -Output .\app                     # build into the app folder
```

Set the `WORKLAPSE_DATA` environment variable to an empty folder to try your build without touching your own settings and snapshots:

```powershell
$env:WORKLAPSE_DATA = "$env:TEMP\worklapse-test"
.\app\WorkLapse.exe
```

## Where things are

| Folder | What it holds |
|---|---|
| `src/WorkLapse.Recorder` | Tray icon, app detection and snapshots. Native AOT, no UI framework |
| `src/WorkLapse.Viewer` | Timeline, export, settings and updates. WPF |
| `src/WorkLapse.Core` | Shared logic: sessions, file names, settings and presets |
| `src/WorkLapse.CaptureTest` | A console program that measures capture methods |
| `tests/WorkLapse.Tests` | Automatic tests of the logic |
| `tests/WorkLapse.ViewerShots` | Tests and photographs the real window, off screen |
| `docs` | The [plan](docs/PLAN.md), the [measurements and decisions](docs/NOTES.md), and the [README pictures](docs/images/README.md) |

## Pull requests

- Keep each pull request to one change, and explain why it's needed.
- Run the tests. Add one if you change logic in `WorkLapse.Core`.
- `WorkLapse.Core` must stay compatible with Native AOT, so avoid reflection.
- If you change capturing, say which apps and monitors you tried and whether you saw any stutter.

By contributing, you agree that your work is released under the [Apache License 2.0](LICENSE).

## Making your own version

Change `RepositoryUrl` in `Directory.Build.props` to your repository. Otherwise your version will update itself back to this one. Keep the [LICENSE](LICENSE) and [NOTICE](NOTICE) files.

## Publishing a release

For maintainers. This builds, tests, makes the installer, uploads the code and publishes the release:

```powershell
.\release.ps1 1.4.0 "What changed"
```

It uploads everything in the folder except what `.gitignore` lists. Update [CHANGELOG.md](CHANGELOG.md) first.
