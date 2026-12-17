using System.Windows;

namespace Rempart;

// Panneau du bouclier : ce qui a été bloqué sur la page, et les exceptions pour ce site.
public partial class MainWindow
{
    const string PopupLabel = "Fenêtres surgissantes";

    /// <summary>Hôte de référence d'un site pour les exceptions (sans « www. »).</summary>
    static string SiteKey(string host) =>
        host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..].ToLowerInvariant() : host.ToLowerInvariant();

    /// <summary>Vrai si l'hôte est concerné par une exception de la liste (le site lui-même ou un de ses sous-domaines).</summary>
    static bool MatchesException(List<string> list, string host)
    {
        if (host.Length == 0) return false;
        foreach (var e in list)
            if (host.Equals(e, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + e, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    bool IsBlockingExempt(BrowserTab tab) =>
        MatchesException(_settings.BlockingExceptions, HostOf(tab.CurrentNavUri ?? tab.Core?.Source ?? ""));

    bool IsHttpAllowed(string host) =>
        _httpAllowedHosts.Contains(host) || MatchesException(_settings.HttpExceptions, host);

    void CountBlocked(BrowserTab tab, string label)
    {
        tab.BlockedCount++;
        tab.BlockedHosts[label] = tab.BlockedHosts.TryGetValue(label, out var n) ? n + 1 : 1;
        if (tab == _active) UpdateShield();
    }

    void UpdateShield()
    {
        BlockedCountText.Text = (_active?.BlockedCount ?? 0).ToString();
        bool exempt = _active is not null && IsBlockingExempt(_active);
        bool off = !_settings.BlockTrackers || exempt;
        ShieldIcon.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, off ? "FgDim" : "Accent");
        ShieldButton.ToolTip = off
            ? "Blocage des traqueurs désactivé" + (exempt ? " sur ce site" : "")
            : "Protection de cette page";
        if (ShieldPopup.IsOpen) FillShieldPanel();
    }

    void Shield_Click(object sender, RoutedEventArgs e)
    {
        FillShieldPanel();
        ShieldPopup.IsOpen = true;
    }

    void FillShieldPanel()
    {
        var tab = _active;
        var src = tab?.Core?.Source ?? "";
        var host = HostOf(src);
        bool internalPage = src.StartsWith(InternalOrigin, StringComparison.OrdinalIgnoreCase) || host.Length == 0;
        bool exempt = tab is not null && IsBlockingExempt(tab);

        ShieldSiteText.Text = internalPage ? "Page de Rempart" : SiteKey(host);
        ShieldStateText.Text =
            internalPage ? (tab?.IsPrivate == true ? "Onglet privé : rien n'est conservé" : "Rien à bloquer ici")
            : !_settings.BlockTrackers ? "Blocage désactivé dans les paramètres"
            : exempt ? "Blocage désactivé sur ce site"
            : src.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "Protégé, mais connexion non chiffrée"
            : "Protection active";
        ShieldPanelIcon.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty,
            !internalPage && (exempt || !_settings.BlockTrackers) ? "FgDim" : "Accent");

        int count = tab?.BlockedCount ?? 0;
        ShieldCountText.Text = count switch
        {
            0 => "Aucun traqueur ni publicité bloqué sur cette page.",
            1 => "1 élément bloqué sur cette page :",
            _ => $"{count} éléments bloqués sur cette page :",
        };
        BlockedList.ItemsSource = tab?.BlockedHosts.OrderByDescending(kv => kv.Value).ToList();

        SiteBlockingButton.Visibility = internalPage ? Visibility.Collapsed : Visibility.Visible;
        SiteBlockingButton.IsEnabled = _settings.BlockTrackers;
        SiteBlockingIcon.Text = exempt ? "" : "";
        SiteBlockingIcon.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, exempt ? "Accent" : "FgDim");
        SiteBlockingText.Text = !_settings.BlockTrackers ? "Le blocage est désactivé pour tous les sites"
            : exempt ? "Réactiver le blocage sur ce site"
            : "Désactiver le blocage sur ce site (si la page s'affiche mal)";

        SiteHttpButton.Visibility = !internalPage && IsHttpAllowed(host) ? Visibility.Visible : Visibility.Collapsed;

        var parts = new List<string>();
        if (_settings.HttpsOnly) parts.Add("HTTPS uniquement");
        if (_dnsProxy is not null) parts.Add($"DNS chiffré {DohResolver.ProviderName}");
        if (_settings.SendGpc) parts.Add("signal GPC");
        parts.Add("pistage strict");
        parts.Add("SmartScreen");
        ShieldSummaryText.Text = "Actif partout : " + string.Join(" · ", parts) + ".";
    }

    void SiteBlocking_Click(object sender, RoutedEventArgs e)
    {
        if (_active?.Core is not { } core) return;
        var key = SiteKey(HostOf(core.Source));
        if (key.Length == 0) return;
        if (IsBlockingExempt(_active))
            _settings.BlockingExceptions.RemoveAll(h => key.Equals(h, StringComparison.OrdinalIgnoreCase)
                || key.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
        else
            _settings.BlockingExceptions.Add(key);
        _settings.Save();
        ShieldPopup.IsOpen = false;
        core.Reload();
        UpdateShield();
        RefreshInternalPages();
    }

    void SiteHttp_Click(object sender, RoutedEventArgs e)
    {
        if (_active?.Core is not { } core) return;
        var host = HostOf(core.Source);
        _httpAllowedHosts.Remove(host);
        _settings.HttpExceptions.RemoveAll(h => host.Equals(h, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
        _settings.Save();
        ShieldPopup.IsOpen = false;
        if (core.Source.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) core.Navigate(core.Source);
        RefreshInternalPages();
    }

    void ShieldSettings_Click(object sender, RoutedEventArgs e)
    {
        ShieldPopup.IsOpen = false;
        OpenOrSelectInternal(SettingsUrl + "#protection");
    }
}
