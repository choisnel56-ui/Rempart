using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Rempart;

// Onglets : menu contextuel, réorganisation par glisser-déposer, réouverture d'un onglet fermé.
public partial class MainWindow
{
    /// <summary>Onglets fermés récemment (jamais les onglets privés), le plus récent à la fin. Gardés en mémoire seulement.</summary>
    readonly List<(string Url, int Index)> _closedTabs = new();

    BrowserTab? _dragTab;
    Point _dragStart;
    bool _dragging;

    void WireTabHeader(BrowserTab tab)
    {
        tab.Header.ContextMenu = BuildTabMenu(tab);
        tab.Header.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _dragTab = tab;
            _dragStart = e.GetPosition(TabStrip);
            _dragging = false;
        };
        tab.Header.MouseMove += (_, e) => OnTabDragMove(tab, e);
        tab.Header.PreviewMouseLeftButtonUp += (_, _) => EndTabDrag();
        tab.Header.LostMouseCapture += (_, _) => EndTabDrag();
    }

    void OnTabDragMove(BrowserTab tab, MouseEventArgs e)
    {
        if (_dragTab != tab || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(TabStrip);
        if (!_dragging)
        {
            if (Math.Abs(pos.X - _dragStart.X) < 8) return;
            _dragging = true;
            tab.Header.CaptureMouse();
            tab.Header.Opacity = 0.85;
        }

        // Nouvelle place : avant le premier onglet dont le milieu est à droite de la souris.
        int target = 0;
        foreach (var other in _tabs)
        {
            if (other == tab) continue;
            var left = other.Header.TranslatePoint(new Point(0, 0), TabStrip).X;
            if (pos.X > left + other.Header.ActualWidth / 2) target++;
        }
        int current = _tabs.IndexOf(tab);
        if (target == current) return;
        _tabs.RemoveAt(current);
        _tabs.Insert(target, tab);
        TabStrip.Children.Remove(tab.Header);
        TabStrip.Children.Insert(target, tab.Header);
        tab.Header.CaptureMouse(); // la capture est perdue quand l'élément quitte l'arbre visuel
    }

    void EndTabDrag()
    {
        if (_dragTab is { } t) t.Header.Opacity = 1;
        if (_dragging && _dragTab is not null && _dragTab.Header.IsMouseCaptured) _dragTab.Header.ReleaseMouseCapture();
        _dragTab = null;
        _dragging = false;
    }

    ContextMenu BuildTabMenu(BrowserTab tab)
    {
        var menu = new ContextMenu();
        MenuItem Item(string text, string gesture, Action action)
        {
            var mi = MenuText(text);
            mi.InputGestureText = gesture;
            mi.Click += (_, _) => action();
            return mi;
        }

        var reopen = Item("Rouvrir l'onglet fermé", "Ctrl+Maj+T", ReopenClosedTab);
        var others = Item("Fermer les autres onglets", "", () => { foreach (var t in _tabs.Where(t => t != tab).ToList()) CloseTab(t); });
        var right = Item("Fermer les onglets à droite", "", () => { foreach (var t in _tabs.Skip(_tabs.IndexOf(tab) + 1).ToList()) CloseTab(t); });

        menu.Items.Add(Item("Nouvel onglet", "Ctrl+T", () => _ = OpenTabAsync(NewTabUrl, false)));
        menu.Items.Add(Item("Actualiser", "F5", () => tab.Core?.Reload()));
        menu.Items.Add(Item("Dupliquer", "", () =>
        {
            if (tab.Core?.Source is { } src) _ = OpenTabAsync(src, tab.IsPrivate);
        }));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Fermer l'onglet", "Ctrl+W", () => CloseTab(tab)));
        menu.Items.Add(others);
        menu.Items.Add(right);
        menu.Items.Add(new Separator());
        menu.Items.Add(reopen);

        menu.Opened += (_, _) =>
        {
            reopen.IsEnabled = _closedTabs.Count > 0;
            others.IsEnabled = _tabs.Count > 1;
            right.IsEnabled = _tabs.IndexOf(tab) < _tabs.Count - 1;
        };
        return menu;
    }

    void RememberClosedTab(BrowserTab tab, int index)
    {
        if (tab.IsPrivate || tab.Core?.Source is not { } src) return;
        if (!IsSavableUrl(src) && !src.StartsWith(InternalOrigin, StringComparison.OrdinalIgnoreCase)) return;
        if (src.StartsWith(NewTabUrl, StringComparison.OrdinalIgnoreCase)) return;
        _closedTabs.Add((src, index));
        if (_closedTabs.Count > 25) _closedTabs.RemoveAt(0);
    }

    void ReopenClosedTab()
    {
        if (_closedTabs.Count == 0) return;
        var (url, index) = _closedTabs[^1];
        _closedTabs.RemoveAt(_closedTabs.Count - 1);
        _ = OpenTabAsync(url, isPrivate: false, index);
    }

    void ReopenTab_Click(object sender, RoutedEventArgs e) => ReopenClosedTab();

    void MainMenu_Opened(object sender, RoutedEventArgs e)
    {
        ReopenTabItem.IsEnabled = _closedTabs.Count > 0;
        AddShortcutItem.IsEnabled = IsSavableUrl(_active?.Core?.Source);
        UpdateZoomIndicator();
    }
}
