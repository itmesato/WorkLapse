using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WorkLapse.Viewer;

/// <summary>Short helpers for the pages and cards, which are built in code.</summary>
static class Ui
{
    public static Style Style(string key) => (Style)Application.Current.FindResource(key);
    public static TextBlock Text(string text, string? style = null, Thickness margin = default)
    {
        var t = new TextBlock { Text = text, Margin = margin };
        if (style is not null) { t.Style = Style(style); if (style == "Heading") t.Margin = new Thickness(0, 28, 0, 8); }
        return t;
    }

    public static Button Button(string text, Action click, string? style = null)
    {
        var b = new Button { Content = text };
        if (style is not null) b.Style = Style(style);
        b.Click += (_, _) => click();
        return b;
    }

    public static CheckBox Switch(string text, bool on, Action<bool> changed)
    {
        var c = new CheckBox { Content = text, IsChecked = on };
        c.Click += (_, _) => changed(c.IsChecked == true);
        return c;
    }

    /// <summary>A row of choices where one is picked. Chosen may match none.</summary>
    public static Border Choices<T>(IEnumerable<(string Text, T Value)> options, T? chosen, Action<T> changed)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        string group = Guid.NewGuid().ToString();
        foreach (var (text, value) in options)
        {
            var b = new RadioButton { Content = text, Style = Style("Choice"), GroupName = group, Tag = value, IsChecked = EqualityComparer<T>.Default.Equals(value, chosen) };
            b.Click += (_, _) => changed(value);
            row.Children.Add(b);
        }
        return new Border { Style = Style("ChoiceBox"), Child = row };
    }

    /// <summary>Marks the choice with this value, or none of them.</summary>
    public static void Mark<T>(Border choices, T value)
    {
        foreach (RadioButton b in ((StackPanel)choices.Child).Children) b.IsChecked = Equals(b.Tag, value);
    }

    /// <summary>Text on the left, a control on the right.</summary>
    public static DockPanel Row(string text, FrameworkElement right, string? note = null) => Row(Text(text), right, note);

    public static DockPanel Row(TextBlock label, FrameworkElement right, string? note = null)
    {
        var d = new DockPanel { Margin = new Thickness(0, 5, 0, 5), LastChildFill = true };
        DockPanel.SetDock(right, Dock.Right);
        right.VerticalAlignment = VerticalAlignment.Center;
        d.Children.Add(right);
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        left.Children.Add(label);
        if (note is not null) left.Children.Add(Text(note, "Note"));
        d.Children.Add(left);
        return d;
    }

    /// <summary>A box that calls back on Enter or when left. Return the text to show, so bad input snaps back.</summary>
    public static TextBox Input(string value, double width, Func<string, string> commit)
    {
        var t = new TextBox { Text = value, Width = width, HorizontalAlignment = HorizontalAlignment.Right };
        t.LostKeyboardFocus += (_, _) => { if (t.Text != value) t.Text = value = commit(t.Text); };
        t.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) t.Text = value = commit(t.Text); };
        return t;
    }

    public static StackPanel Stack(params UIElement[] children) => Fill(new StackPanel(), children);
    public static StackPanel Buttons(params UIElement[] children) =>
        Fill(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) }, children);

    static StackPanel Fill(StackPanel p, UIElement[] children) { foreach (UIElement c in children) p.Children.Add(c); return p; }

    /// <summary>A scrolling page with a readable width.</summary>
    public static ScrollViewer Page(StackPanel content)
    {
        content.MaxWidth = 620;
        content.Margin = new Thickness(24, 20, 24, 40);
        return new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.Transparent };
    }

    public static string? PickFolder(string current)
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = "Captures folder", InitialDirectory = System.IO.Directory.Exists(current) ? current : "" };
        return d.ShowDialog() == true ? d.FolderName : null;
    }
}

sealed class QuestionCard : UserControl
{
    public QuestionCard(string title, string text, string yes, Func<Task> action, bool cancel = true)
    {
        Button? go = null;
        go = Ui.Button(yes, async () => { go!.IsEnabled = false; await action(); }, "Main");
        Button no = Ui.Button("Cancel", () => ((MainWindow)Window.GetWindow(this)).CloseCard(), "Plain");
        no.Visibility = cancel ? Visibility.Visible : Visibility.Collapsed;
        no.Margin = new Thickness(0, 0, 8, 0);
        Content = Ui.Stack(Ui.Text(title, "Title"), Ui.Text(text, "Note", new Thickness(0, 10, 0, 0)), Ui.Buttons(no, go));
    }
}
