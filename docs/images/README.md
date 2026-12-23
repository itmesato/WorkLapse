# Pictures

These show the real WorkLapse window with made-up work in it, drawn by `tests/WorkLapse.ViewerShots/SampleArt.cs`. Nobody's real screen appears here.

To make them again after a change to the design, run:

```powershell
dotnet run --project tests\WorkLapse.ViewerShots -c Release -- "$env:TEMP\wl\data" - "$env:TEMP\wl\out" showcase
```

The still pictures are then in `out`. FFmpeg makes the two animations:

```powershell
cd "$env:TEMP\wl"
ffmpeg -framerate 12 -i out\tour\%03d.png -vf "split[a][b];[a]palettegen=max_colors=160[p];[b][p]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle" out\tour.gif
ffmpeg -framerate 24 -i data\Art\Blender\%03d.jpg -vf "select='not(mod(n,2))',setpts=N/12/TB,scale=640:-1:flags=lanczos,tpad=stop_mode=clone:stop_duration=1.5,split[a][b];[a]palettegen=max_colors=200[p];[b][p]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle" -r 12 out\timelapse.gif
```

`social-preview.png` is for the repository's **Settings > General > Social preview** on GitHub.
