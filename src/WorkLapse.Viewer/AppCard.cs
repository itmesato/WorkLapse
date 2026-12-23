using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WorkLapse.Core;

namespace WorkLapse.Viewer;

/// <summary>One app in the Apps view: its latest picture, hours and last use.</summary>
sealed class AppCard : Button
{
    readonly Border picture = new() { Height = 151, CornerRadius = new CornerRadius(5), Background = (Brush)Application.Current.FindResource("Raised") };
    readonly TextBlock totals = Ui.Text("", "Quiet", new Thickness(4, 4, 4, 0)), last = Ui.Text("", "Quiet", new Thickness(4, 2, 4, 0));
    string? shown;
    DateTime shownTime;

    public AppCard(string app, Action open)
    {
        Style = Ui.Style("Card");
        TextBlock name = Ui.Text(app, margin: new Thickness(4, 10, 4, 0));
        name.FontWeight = FontWeights.SemiBold;
        Content = Ui.Stack(picture, name, totals, last);
        AutomationProperties.SetName(this, app);
        Click += (_, _) => open();
    }

    public async void Update(string totalsText, string lastText, Capture latest, string root)
    {
        (totals.Text, last.Text) = (totalsText, lastText);
        string path = latest.PathIn(root);
        // While recording, a new picture once a minute is plenty.
        if (path == shown || shown is not null && File.Exists(shown) && (latest.Time - shownTime).Duration() < TimeSpan.FromMinutes(1)) return;
        (shown, shownTime) = (path, latest.Time);
        if (await Task.Run(() => FrameLoader.Decode(path, 540)) is { } image && shown == path)
            picture.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
    }
}
