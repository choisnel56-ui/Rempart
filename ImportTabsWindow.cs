using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Rempart;

/// <summary>Fenêtre qui liste les onglets trouvés dans Chrome et Firefox et laisse choisir ceux à ouvrir dans Rempart.</summary>
public sealed class ImportTabsWindow : Window
{
    readonly List<(CheckBox Box, ImportedTab Tab)> _items = new();
    readonly Button _openButton;
    readonly CheckBox? _askAtStartup;

    /// <summary>Onglets cochés, dans l'ordre, quand la fenêtre est validée.</summary>
    public List<ImportedTab> Selected { get; private set; } = new();

    /// <summary>État de la case « Me le proposer à chaque ouverture » (null si elle n'est pas affichée).</summary>
    public bool? AskAtStartup => _askAtStartup?.IsChecked;

    /// <param name="alreadyOpen">Adresses déjà ouvertes dans Rempart : ces onglets sont proposés décochés.</param>
    public ImportTabsWindow(IReadOnlyList<TabSource> sources, bool fromStartup, bool firstRun, bool askAtStartup, IEnumerable<string> alreadyOpen)
    {
        Title = "Rempart — Importer des onglets";
        Width = 620;
        Height = 560;
        MinWidth = 420;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        SetResourceReference(BackgroundProperty, "BgDark");
        FontFamily = new FontFamily("Segoe UI");
        SourceInitialized += (_, _) => Theme.ApplyTitleBar(this);

        var root = new DockPanel { Margin = new Thickness(20, 16, 20, 16) };

        // ── En-tête ──
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        header.Children.Add(Text(fromStartup ? "Reprendre vos onglets dans Rempart ?" : "Importer des onglets", 17, bold: true));
        header.Children.Add(Dim(
            "Onglets ouverts dans vos autres navigateurs (ou ouverts à leur dernière fermeture). " +
            "Seules les adresses sont reprises : vous devrez peut-être vous reconnecter aux sites. Rien n'est envoyé sur Internet.",
            12.5, new Thickness(0, 4, 0, 0)));
        if (firstRun)
            header.Children.Add(Dim("Cette question n'est posée qu'une fois. Vous pourrez importer vos onglets plus tard " +
                "depuis le menu « … » ou dans Paramètres → Démarrage.", 12.5, new Thickness(0, 6, 0, 0)));
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        // ── Boutons ──
        var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
        DockPanel.SetDock(bottom, Dock.Bottom);
        if (fromStartup)
        {
            _askAtStartup = new CheckBox
            {
                Content = "Me le reproposer à chaque ouverture",
                IsChecked = askAtStartup,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12.5,
                ToolTip = "Quand de nouveaux sites sont ouverts dans Chrome ou Firefox. Réglable aussi dans Paramètres → Démarrage.",
            };
            _askAtStartup.SetResourceReference(ForegroundProperty, "FgDim");
            bottom.Children.Add(_askAtStartup);
        }
        var cancel = DialogButton(fromStartup ? "Pas maintenant" : "Annuler", accent: false);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => { DialogResult = false; };
        _openButton = DialogButton("Ouvrir", accent: true);
        _openButton.IsDefault = true;
        _openButton.Click += (_, _) =>
        {
            Selected = _items.Where(i => i.Box.IsChecked == true).Select(i => i.Tab).ToList();
            DialogResult = Selected.Count > 0;
        };
        DockPanel.SetDock(_openButton, Dock.Right);
        DockPanel.SetDock(cancel, Dock.Right);
        bottom.Children.Add(_openButton);
        bottom.Children.Add(cancel);
        root.Children.Add(bottom);

        // ── Liste des onglets, par navigateur ──
        var list = new StackPanel();
        var open = alreadyOpen.Select(TabImport.SameTabKey).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            var group = new CheckBox { IsChecked = true, Margin = new Thickness(0, list.Children.Count == 0 ? 0 : 14, 0, 4), IsThreeState = false };
            group.Content = Text($"{source.Name} — {source.Tabs.Count} onglet{(source.Tabs.Count > 1 ? "s" : "")}", 13.5, bold: true);
            list.Children.Add(group);

            var boxes = new List<CheckBox>();
            foreach (var tab in source.Tabs)
            {
                // Déjà ouvert dans Rempart, ou déjà dans la liste (ouvert dans les deux navigateurs) : décoché d'office.
                var key = TabImport.SameTabKey(tab.Url);
                string? note = key is null ? null
                    : open.Contains(key) ? "déjà ouvert dans Rempart"
                    : !listed.Add(key) ? "en double dans la liste" : null;

                var title = new DockPanel();
                if (note is not null)
                {
                    var badge = Dim(note, 11, new Thickness(8, 0, 0, 0));
                    badge.TextWrapping = TextWrapping.NoWrap;
                    badge.FontStyle = FontStyles.Italic;
                    DockPanel.SetDock(badge, Dock.Right);
                    title.Children.Add(badge);
                }
                title.Children.Add(new TextBlock { Text = tab.Title, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
                var address = Dim(tab.Url, 11, new Thickness(0));
                address.TextWrapping = TextWrapping.NoWrap;
                address.TextTrimming = TextTrimming.CharacterEllipsis;
                var label = new StackPanel();
                label.Children.Add(title);
                label.Children.Add(address);
                var box = new CheckBox { Content = label, IsChecked = note is null, Margin = new Thickness(22, 3, 0, 3), ToolTip = tab.Url };
                if (note is not null) label.Opacity = 0.7;
                box.SetResourceReference(ForegroundProperty, "Fg");
                box.Checked += (_, _) => Refresh(group, boxes);
                box.Unchecked += (_, _) => Refresh(group, boxes);
                boxes.Add(box);
                _items.Add((box, tab));
                list.Children.Add(box);
            }
            group.SetResourceReference(ForegroundProperty, "Fg");
            Refresh(group, boxes);
            group.Click += (_, _) =>
            {
                bool on = group.IsChecked == true;
                foreach (var b in boxes) b.IsChecked = on;
            };
        }
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8, 6, 8, 6) };
        var frame = new Border { Child = scroll, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BackgroundProperty, "BgBar");
        frame.SetResourceReference(Border.BorderBrushProperty, "MenuBorder");
        root.Children.Add(frame);

        Content = root;
        UpdateOpenButton();
    }

    void Refresh(CheckBox group, List<CheckBox> boxes)
    {
        int on = boxes.Count(b => b.IsChecked == true);
        group.IsChecked = on == boxes.Count ? true : on == 0 ? false : null;
        UpdateOpenButton();
    }

    void UpdateOpenButton()
    {
        int n = _items.Count(i => i.Box.IsChecked == true);
        _openButton.Content = n == 0 ? "Ouvrir" : $"Ouvrir {n} onglet{(n > 1 ? "s" : "")}";
        _openButton.IsEnabled = n > 0;
    }

    static TextBlock Text(string text, double size, bool bold = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        if (bold) t.FontWeight = FontWeights.SemiBold;
        t.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        return t;
    }

    static TextBlock Dim(string text, double size, Thickness margin)
    {
        var t = new TextBlock { Text = text, FontSize = size, Margin = margin, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
        return t;
    }

    Button DialogButton(string text, bool accent)
    {
        return new Button
        {
            Style = (Style)Application.Current.FindResource(accent ? "AccentButton" : "TextButton"),
            Content = text,
            Padding = new Thickness(16, 7, 16, 7),
            Margin = new Thickness(8, 0, 0, 0),
            FontSize = 13,
        };
    }
}
