using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using WorkLapse.Core;

namespace WorkLapse.Viewer;

public partial class App : Application
{
    EventWaitHandle? show;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool updated = e.Args is ["--after-update", _];
        if (updated && int.TryParse(e.Args[1], out int old))
            try { using Process p = Process.GetProcessById(old); p.WaitForExit(10000); } catch (ArgumentException) { } // already gone
        show = new EventWaitHandle(false, EventResetMode.AutoReset, AppPaths.InstanceName("WorkLapse.Viewer.Show"), out bool first);
        if (!first)
        {
            RecorderClient.AllowOthersToFront();
            show.Set();
            Shutdown();
            return;
        }
        DispatcherUnhandledException += OnProblem;
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        Updater.CleanUp();
        if (updated) Updater.TellWindows();
        if (updated) window.ShowCard(new QuestionCard("WorkLapse is up to date", $"This is version {Updater.Current}.", "OK", () => { window.CloseCard(); return Task.CompletedTask; }, cancel: false));
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Dispatcher.BeginInvoke(window.BringToFront), null, Timeout.Infinite, false);
    }

    int problems;

    /// <summary>One broken page shouldn't close the window. Repeated errors still do, so it can't get stuck.</summary>
    void OnProblem(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        string log = Path.Combine(AppPaths.Data, "error.log");
        try { File.AppendAllText(log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {e.Exception}\n\n"); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        if (++problems > 3 || MainWindow is not MainWindow { IsLoaded: true } window) return;
        e.Handled = true;
        Dispatcher.BeginInvoke(() =>
        {
            window.ShowPage(null);
            window.ShowCard(new QuestionCard("Something went wrong", $"Your captures are safe and recording isn't affected. Details are in {log}", "OK", () => { window.CloseCard(); return Task.CompletedTask; }, cancel: false));
        });
    }
}
