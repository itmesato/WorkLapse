using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using WorkLapse.Core;

namespace WorkLapse.Viewer;

/// <summary>Installs FFmpeg for WorkLapse only. Nothing is downloaded until the person asks for it.</summary>
static class FfmpegInstaller
{
    // One exact build, so a file that was changed later is refused. gyan.dev is one of the Windows builds ffmpeg.org links to.
    // To move to a newer one, change all three; GitHub shows the SHA-256 beside the file.
    internal static string Url = "https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip";
    internal static string Sha256 = "b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd";
    public const string Size = "114 MB";

    public static async Task Install(IProgress<double> progress, CancellationToken cancel)
    {
        // The update folder is emptied when WorkLapse opens, so an interrupted download never stays behind.
        Directory.CreateDirectory(Updater.WorkFolder);
        string zip = Path.Combine(Updater.WorkFolder, "ffmpeg.zip"), exe = Path.Combine(Updater.WorkFolder, "ffmpeg.exe");
        try
        {
            await Updater.Fetch(Url, zip, Sha256, progress, cancel);
            await Task.Run(() =>
            {
                using ZipArchive files = ZipFile.OpenRead(zip);
                ZipArchiveEntry Entry(string end) => files.Entries.FirstOrDefault(e => e.FullName.EndsWith(end, StringComparison.OrdinalIgnoreCase)) ?? throw new UpdateException("The download doesn't contain FFmpeg.");
                ZipArchiveEntry program = Entry("/bin/ffmpeg.exe"), licence = Entry("/LICENSE");
                program.ExtractToFile(exe, true);
                cancel.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Exporter.OwnFfmpeg);
                licence.ExtractToFile(Path.Combine(Exporter.OwnFfmpeg, "LICENSE.txt"), true);
                File.Move(exe, Path.Combine(Exporter.OwnFfmpeg, "ffmpeg.exe"), true); // last, so a half-installed copy is never found
            }, cancel);
        }
        finally
        {
            try { File.Delete(zip); File.Delete(exe); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}

/// <summary>Shown when exporting isn't possible yet: explains FFmpeg and installs it.</summary>
sealed class FfmpegCard : UserControl
{
    readonly MainWindow window;
    readonly Action done;
    readonly StackPanel body = new();
    CancellationTokenSource? cancel;

    public bool IsBusy => cancel is not null;

    /// <param name="done">What to show once FFmpeg is installed.</param>
    public FfmpegCard(MainWindow window, Action done)
    {
        (this.window, this.done) = (window, done);
        Content = body;
        Ask();
    }

    void Ask() => Show("Export needs FFmpeg", $"FFmpeg is the free tool that makes the videos, and it isn't on this PC yet. WorkLapse can install it for you. It's a {FfmpegInstaller.Size} download from GitHub, and only WorkLapse uses it.", "Install FFmpeg");

    void Show(string title, string text, string button)
    {
        body.Children.Clear();
        body.Children.Add(Ui.Text(title, "Title"));
        body.Children.Add(Ui.Text(text, "Note", new Thickness(0, 10, 0, 0)));
        Button no = Ui.Button("Not now", window.CloseCard, "Plain");
        no.Margin = new Thickness(0, 0, 8, 0);
        body.Children.Add(Ui.Buttons(no, Ui.Button(button, () => _ = Run(), "Main")));
    }

    async Task Run()
    {
        body.Children.Clear();
        TextBlock text = Ui.Text("Downloading...", "Quiet", new Thickness(0, 10, 0, 14));
        var bar = new ProgressBar { Maximum = 1 };
        cancel = new CancellationTokenSource();
        CancellationToken token = cancel.Token;
        body.Children.Add(Ui.Text("Installing FFmpeg", "Title"));
        body.Children.Add(text);
        body.Children.Add(bar);
        body.Children.Add(Ui.Buttons(Ui.Button("Cancel", cancel.Cancel)));
        var progress = new Progress<double>(p => { bar.Value = p; text.Text = p < 1 ? $"Downloading... {p:P0}" : "Checking and unpacking..."; });
        void OnClosed(object? s, EventArgs e) => cancel?.Cancel();
        window.Closed += OnClosed;
        try
        {
            await FfmpegInstaller.Install(progress, token);
            cancel = null;
            done();
        }
        catch (OperationCanceledException) { cancel = null; Ask(); }
        catch (Exception e) when (e is UpdateException or IOException or UnauthorizedAccessException or InvalidDataException or System.Net.Http.HttpRequestException)
        {
            cancel = null;
            Show("FFmpeg wasn't installed", e.Message + " You can also install it yourself from ffmpeg.org.", "Try again");
        }
        finally { window.Closed -= OnClosed; }
    }
}
