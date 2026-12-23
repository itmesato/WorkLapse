using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace WorkLapse.Viewer;

/// <summary>What's new, then download and restart.</summary>
sealed class UpdateCard : UserControl
{
    readonly MainWindow window;
    readonly StackPanel body = new();
    CancellationTokenSource? cancel;

    public bool IsBusy => cancel is not null;

    public UpdateCard(MainWindow window, Update update)
    {
        this.window = window;
        Content = body;
        body.Children.Add(Ui.Text($"Update to {update.Version}", "Title"));
        body.Children.Add(Ui.Text($"You have {Updater.Current}. WorkLapse restarts by itself, and your captures and settings stay as they are.", "Note", new Thickness(0, 10, 0, 0)));
        if (update.Notes.Length > 0)
            body.Children.Add(new ScrollViewer { MaxHeight = 220, Margin = new Thickness(0, 16, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new TextBlock { Text = update.Notes, TextWrapping = TextWrapping.Wrap } });
        Button no = Ui.Button("Later", window.CloseCard, "Plain");
        no.Margin = new Thickness(0, 0, 8, 0);
        body.Children.Add(Ui.Buttons(no, Ui.Button("Update now", () => _ = Run(update), "Main")));
    }

    async Task Run(Update update)
    {
        body.Children.Clear();
        var bar = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 16, 0, 0) };
        cancel = new CancellationTokenSource();
        CancellationToken token = cancel.Token;
        StackPanel buttons = Ui.Buttons(Ui.Button("Cancel", cancel.Cancel));
        body.Children.Add(Ui.Text("Updating", "Title"));
        body.Children.Add(bar);
        body.Children.Add(buttons);
        try
        {
            string folder = await Updater.Download(update, new Progress<double>(p => bar.Value = p), token);
            token.ThrowIfCancellationRequested();
            buttons.Visibility = Visibility.Hidden; // past this point it finishes or undoes itself
            await Task.Run(() => Updater.Install(folder));
            cancel = null;
            window.Close();
        }
        catch (OperationCanceledException) { cancel = null; window.CloseCard(); }
        catch (Exception e) when (e is UpdateException or IOException or UnauthorizedAccessException or InvalidDataException or System.Net.Http.HttpRequestException or System.ComponentModel.Win32Exception)
        {
            cancel = null;
            body.Children.Clear();
            body.Children.Add(Ui.Text("The update didn't work", "Title"));
            body.Children.Add(Ui.Text(e.Message, "Note", new Thickness(0, 10, 0, 0)));
            body.Children.Add(Ui.Buttons(Ui.Button("Close", window.CloseCard)));
        }
    }
}
