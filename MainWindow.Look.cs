using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Rempart;

// Apparence (thème, barre d'outils), zoom et historique.
public partial class MainWindow
{
    static readonly int[] ZoomSteps = { 25, 33, 50, 67, 75, 80, 90, 100, 110, 125, 150, 175, 200, 250, 300, 400, 500 };

    readonly UserData _userData = UserData.Load();
    History _history = new();
    bool _applyingZoom;

    void InitLook()
    {
        Theme.Apply(_settings);
        SourceInitialized += (_, _) => Theme.ApplyTitleBar(this);
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
        _history = History.Load(fromDisk: _settings.KeepHistory && !_settings.ClearDataOnExit);
        ApplyToolbarSettings();
        RefreshBookmarks();
    }

    void OnSystemPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (_settings.Theme == "system" && Theme.ResolveDark("system") != Theme.IsDark)
            Dispatcher.BeginInvoke(ApplyTheme);
    }

    // ───────────────────────── Thème ─────────────────────────

    void ApplyTheme()
    {
        Theme.Apply(_settings);
        Theme.ApplyTitleBar(this);
        foreach (var t in _tabs)
        {
            t.SetActive(t.IsActive);
            t.ApplyTheme();
            if (t.Core is not null) ApplyColorScheme(t.Core);
        }
        UpdateAddressBar();
        RefreshUpdateButton();
        RefreshBookmarks();
        UpdateStar();
        RefreshInternalPages();
    }

    /// <summary>Les sites qui proposent un mode sombre ou clair suivent le thème de Rempart.</summary>
    void ApplyColorScheme(CoreWebView2 core)
    {
        try
        {
            core.Profile.PreferredColorScheme = _settings.Theme switch
            {
                "light" => CoreWebView2PreferredColorScheme.Light,
                "system" => CoreWebView2PreferredColorScheme.Auto,
                _ => CoreWebView2PreferredColorScheme.Dark,
            };
        }
        catch { }
    }

    void ApplyToolbarSettings()
    {
        HomeButton.Visibility = _settings.ShowHomeButton ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.Visibility = _settings.ShowSaveButton ? Visibility.Visible : Visibility.Collapsed;
        BookmarksBar.Visibility = _settings.ShowBookmarksBar && !_fullScreen ? Visibility.Visible : Visibility.Collapsed;
    }

    // ───────────────────────── Zoom ─────────────────────────

    void InitZoom(BrowserTab tab)
    {
        tab.View.ZoomFactorChanged += (_, _) =>
        {
            if (!_applyingZoom) RememberZoom(tab);
            if (tab == _active) UpdateZoomIndicator();
        };
    }

    /// <summary>Zoom à utiliser pour un site : celui retenu pour ce site, sinon le zoom par défaut.</summary>
    int ZoomFor(string host) =>
        host.Length > 0 && _settings.SiteZoom.TryGetValue(host.ToLowerInvariant(), out var z) ? z : _settings.DefaultZoom;

    /// <summary>Appelé quand la page change : applique le zoom du nouveau site.</summary>
    void ApplySiteZoom(BrowserTab tab, bool force = false)
    {
        var src = tab.Core?.Source ?? "";
        var host = src.StartsWith(InternalOrigin, StringComparison.OrdinalIgnoreCase) ? "" : HostOf(src);
        if (!force && host == tab.ZoomHost) return;
        tab.ZoomHost = host;
        SetZoom(tab, src.StartsWith(InternalOrigin, StringComparison.OrdinalIgnoreCase) ? 100 : ZoomFor(host));
    }

    void ApplyZoomToAll()
    {
        foreach (var t in _tabs) ApplySiteZoom(t, force: true);
        UpdateZoomIndicator();
    }

    void SetZoom(BrowserTab tab, int percent)
    {
        _applyingZoom = true;
        try { tab.View.ZoomFactor = percent / 100.0; }
        finally { _applyingZoom = false; }
        if (tab == _active) UpdateZoomIndicator();
    }

    void RememberZoom(BrowserTab tab)
    {
        if (tab.IsPrivate || string.IsNullOrEmpty(tab.ZoomHost)) return;
        int percent = (int)Math.Round(tab.View.ZoomFactor * 100);
        var host = tab.ZoomHost.ToLowerInvariant();
        if (percent == _settings.DefaultZoom) _settings.SiteZoom.Remove(host);
        else _settings.SiteZoom[host] = percent;
        _settings.Save();
        // Les autres onglets ouverts sur le même site suivent.
        foreach (var t in _tabs)
            if (t != tab && string.Equals(t.ZoomHost, tab.ZoomHost, StringComparison.OrdinalIgnoreCase)) SetZoom(t, percent);
    }

    void StepZoom(int direction)
    {
        if (_active is null) return;
        int current = (int)Math.Round(_active.View.ZoomFactor * 100);
        int next = direction > 0
            ? ZoomSteps.FirstOrDefault(s => s > current, ZoomSteps[^1])
            : ZoomSteps.LastOrDefault(s => s < current, ZoomSteps[0]);
        ChangeZoom(next);
    }

    void ResetZoom() => ChangeZoom(_settings.DefaultZoom);

    /// <summary>Zoom choisi par l'utilisateur pour l'onglet actif : appliqué, puis retenu pour le site.</summary>
    void ChangeZoom(int percent)
    {
        if (_active is null) return;
        SetZoom(_active, percent);
        RememberZoom(_active);
        UpdateZoomIndicator();
    }

    void UpdateZoomIndicator()
    {
        int percent = _active is null ? 100 : (int)Math.Round(_active.View.ZoomFactor * 100);
        ZoomText.Text = $"{percent} %";
        ZoomButton.Visibility = percent == 100 ? Visibility.Collapsed : Visibility.Visible;
        ZoomMenu.Header = $"Zoom ({percent} %)";
    }

    void ZoomIn_Click(object sender, RoutedEventArgs e) => StepZoom(+1);
    void ZoomOut_Click(object sender, RoutedEventArgs e) => StepZoom(-1);
    void ZoomReset_Click(object sender, RoutedEventArgs e) => ResetZoom();
    void FullScreen_Click(object sender, RoutedEventArgs e) => SetFullScreen(!_fullScreen);

    // ───────────────────────── Historique ─────────────────────────

    void RecordHistory(BrowserTab tab)
    {
        if (tab.IsPrivate || !_settings.KeepHistory) return;
        var url = tab.Core?.Source;
        if (!IsSavableUrl(url)) return;
        _history.Add(url!, tab.Core!.DocumentTitle ?? "");
    }

    /// <summary>Sur le disque seulement si l'historique est gardé et que les données ne sont pas effacées à la fermeture.</summary>
    void SaveHistory() => _history.Save(toDisk: _settings.KeepHistory && !_settings.ClearDataOnExit);

    void History_Click(object sender, RoutedEventArgs e) => OpenOrSelectInternal(HistoryUrl);
    void Settings_Click(object sender, RoutedEventArgs e) => OpenOrSelectInternal(SettingsUrl);
}
