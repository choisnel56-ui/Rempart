using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Rempart;

/// <summary>Petite question Oui/Non aux couleurs de Rempart (thème et couleur d'accent).</summary>
public sealed class QuestionWindow : Window
{
    public QuestionWindow(string title, string question, IEnumerable<string> details, string footnote, string yes, string no)
    {
        Title = "Rempart — " + title;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        SetResourceReference(BackgroundProperty, "BgDark");
        FontFamily = new FontFamily("Segoe UI");
        SourceInitialized += (_, _) => Theme.ApplyTitleBar(this);

        var root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        root.Children.Add(Text(question, 16.5, "Fg", bold: true));

        var list = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var line in details)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var check = Text("✓", 13, "Accent");
            check.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(check, Dock.Left);
            row.Children.Add(check);
            row.Children.Add(Text(line, 13, "Fg"));
            list.Children.Add(row);
        }
        root.Children.Add(list);

        var foot = Text(footnote, 12, "FgDim");
        foot.Margin = new Thickness(0, 12, 0, 0);
        root.Children.Add(foot);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var noButton = new Button
        {
            Style = (Style)Application.Current.FindResource("TextButton"),
            Content = no, Padding = new Thickness(16, 7, 16, 7), FontSize = 13, IsCancel = true,
        };
        noButton.Click += (_, _) => DialogResult = false;
        var yesButton = new Button
        {
            Style = (Style)Application.Current.FindResource("AccentButton"),
            Content = yes, Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
        };
        yesButton.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(noButton);
        buttons.Children.Add(yesButton);
        root.Children.Add(buttons);

        Content = root;
    }

    static TextBlock Text(string text, double size, string brush, bool bold = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        if (bold) t.FontWeight = FontWeights.SemiBold;
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }
}
