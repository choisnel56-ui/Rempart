using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Rempart;

// Favoris : étoile de la barre d'adresse, barre de favoris, menu Favoris, raccourcis de la page d'accueil.
public partial class MainWindow
{
    const string StarEmpty = "";
    const string StarFull = "";

    // ───────────────────────── Étoile ─────────────────────────

    void UpdateStar()
    {
        var src = _active?.Core?.Source;
        bool savable = IsSavableUrl(src);
        StarButton.IsEnabled = savable;
        StarButton.Visibility = savable ? Visibility.Visible : Visibility.Collapsed;
        bool marked = savable && _userData.FindBookmark(src) is not null;
        StarButton.Content = marked ? StarFull : StarEmpty;
        StarButton.SetResourceReference(ForegroundProperty, marked ? "Accent" : "FgDim");
        StarButton.ToolTip = marked ? "Retirer des favoris (Ctrl+D)" : "Ajouter aux favoris (Ctrl+D)";
    }

    void Star_Click(object sender, RoutedEventArgs e) => ToggleBookmark();

    void ToggleBookmark()
    {
        if (_active?.Core is not { } core || !IsSavableUrl(core.Source)) return;
        if (_userData.FindBookmark(core.Source) is { } existing)
        {
            _userData.Bookmarks.Remove(existing);
            ShowStatus("Retiré des favoris");
        }
        else
        {
            _userData.Bookmarks.Add(new LinkItem
            {
                Title = string.IsNullOrWhiteSpace(core.DocumentTitle) ? HostOf(core.Source) : core.DocumentTitle.Trim(),
                Url = core.Source,
                Icon = _active.FaviconPng is { Length: > 0 } png ? Convert.ToBase64String(png) : "",
            });
            ShowStatus("★ Ajouté aux favoris");
        }
        _userData.Save();
        RefreshBookmarks();
        UpdateStar();
        RefreshInternalPages();
    }

    // ───────────────────────── Barre de favoris ─────────────────────────

    void RefreshBookmarks()
    {
        BookmarksPanel.Children.Clear();
        foreach (var item in _userData.Bookmarks)
            BookmarksPanel.Children.Add(MakeBookmarkButton(item));
        BookmarksEmptyText.Visibility = _userData.Bookmarks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    Button MakeBookmarkButton(LinkItem item)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(MakeLinkIcon(item));
        content.Children.Add(new TextBlock
        {
            Text = item.Title,
            MaxWidth = 170,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var button = new Button
        {
            Style = (Style)FindResource("TextButton"),
            Content = content,
            Padding = new Thickness(7, 3, 9, 3),
            Margin = new Thickness(0, 0, 2, 0),
            ToolTip = item.Title + "\n" + item.Url,
        };
        button.Click += (_, _) => OpenLink(item.Url, newTab: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        button.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle) { OpenLink(item.Url, newTab: true); e.Handled = true; }
        };

        var menu = new ContextMenu();
        var open = MenuText("Ouvrir dans un nouvel onglet");
        open.Click += (_, _) => OpenLink(item.Url, newTab: true);
        var openPrivate = MenuText("Ouvrir dans un onglet privé");
        openPrivate.Click += (_, _) => _ = OpenTabAsync(item.Url, isPrivate: true);
        var manage = MenuText("Renommer ou ranger…");
        manage.Click += (_, _) => OpenOrSelectInternal(SettingsUrl + "#favoris");
        var remove = MenuText("Retirer des favoris");
        remove.Click += (_, _) =>
        {
            _userData.Bookmarks.Remove(item);
            _userData.Save();
            RefreshBookmarks();
            UpdateStar();
            RefreshInternalPages();
        };
        menu.Items.Add(open);
        menu.Items.Add(openPrivate);
        menu.Items.Add(new Separator());
        menu.Items.Add(manage);
        menu.Items.Add(remove);
        button.ContextMenu = menu;
        return button;
    }

    /// <summary>Icône d'un favori : celle du site si on la connaît, sinon un globe.</summary>
    FrameworkElement MakeLinkIcon(LinkItem item)
    {
        if (item.Icon.Length > 0)
        {
            try
            {
                if (BrowserTab.DecodePng(Convert.FromBase64String(item.Icon)) is { } img)
                    return new Image { Source = img, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            }
            catch { }
        }
        var glyph = new TextBlock
        {
            Text = "",
            FontFamily = (FontFamily)FindResource("Icons"),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
        };
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
        return glyph;
    }

    void OpenLink(string url, bool newTab)
    {
        if (newTab || _active?.Core is null) _ = OpenTabAsync(url, _active?.IsPrivate == true);
        else { _active.Core.Navigate(url); _active.View.Focus(); }
    }

    // ───────────────────────── Menu Favoris ─────────────────────────

    void BookmarksMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, BookmarksMenu)) return;
        var items = BookmarksMenu.Items;
        items.Clear();

        var src = _active?.Core?.Source;
        bool marked = _userData.FindBookmark(src) is not null;
        var toggle = MenuText(marked ? "Retirer cette page des favoris" : "Ajouter cette page aux favoris");
        toggle.InputGestureText = "Ctrl+D";
        toggle.IsEnabled = IsSavableUrl(src);
        toggle.Click += (_, _) => ToggleBookmark();
        items.Add(toggle);

        var bar = MenuText("Afficher la barre de favoris");
        bar.IsCheckable = true;
        bar.IsChecked = _settings.ShowBookmarksBar;
        bar.InputGestureText = "Ctrl+Maj+B";
        bar.Click += (_, _) => ToggleBookmarksBar();
        items.Add(bar);

        var manage = MenuText("Gérer les favoris…");
        manage.Click += (_, _) => OpenOrSelectInternal(SettingsUrl + "#favoris");
        items.Add(manage);

        if (_userData.Bookmarks.Count == 0) return;
        items.Add(new Separator());
        foreach (var item in _userData.Bookmarks)
        {
            var mi = MenuText(Shorten(item.Title, 60));
            mi.Icon = MakeLinkIcon(item);
            mi.ToolTip = item.Url;
            mi.Click += (_, _) => OpenLink(item.Url, newTab: false);
            items.Add(mi);
        }
    }

    void ToggleBookmarksBar()
    {
        _settings.ShowBookmarksBar = !_settings.ShowBookmarksBar;
        _settings.Save();
        ApplyToolbarSettings();
        RefreshInternalPages();
    }

    // ───────────────────────── Raccourcis d'accueil ─────────────────────────

    void AddShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (_active?.Core is not { } core || !IsSavableUrl(core.Source)) return;
        if (_userData.Shortcuts.Any(s => UserData.SameUrl(s.Url, core.Source)))
        {
            ShowStatus("Déjà dans les raccourcis");
            return;
        }
        var title = string.IsNullOrWhiteSpace(core.DocumentTitle) ? HostOf(core.Source) : core.DocumentTitle.Trim();
        _userData.Shortcuts.Add(new LinkItem
        {
            Title = Shorten(title, 40),
            Url = core.Source,
            Icon = _active.FaviconPng is { Length: > 0 } png ? Convert.ToBase64String(png) : "",
        });
        _userData.Save();
        ShowStatus("✓ Ajouté aux raccourcis d'accueil");
        RefreshInternalPages();
    }

    /// <summary>Quand une page affiche son icône, on la donne aux favoris et raccourcis de ce site qui n'en ont pas.</summary>
    void ShareFavicon(BrowserTab tab)
    {
        if (tab.IsPrivate || tab.FaviconPng is not { Length: > 0 } png || !IsSavableUrl(tab.Core?.Source)) return;
        if (!_userData.FillMissingIcons(tab.Core!.Source, Convert.ToBase64String(png))) return;
        _userData.Save();
        RefreshBookmarks();
    }
}
