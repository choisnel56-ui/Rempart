using System.Windows;

namespace Rempart;

// Import des onglets ouverts dans Chrome et Firefox : depuis le menu, ou proposé à l'ouverture de Rempart.
public partial class MainWindow
{
    bool _importDialogOpen;

    void ImportTabs_Click(object sender, RoutedEventArgs e) => _ = ImportTabsAsync(fromStartup: false);

    /// <summary>À l'ouverture : propose les onglets de Chrome/Firefox s'il y en a de nouveaux depuis la dernière proposition.</summary>
    async Task OfferTabImportAtStartupAsync()
    {
        if (!_settings.OfferTabImportAtStartup) return;
        await ImportTabsAsync(fromStartup: true);
    }

    async Task ImportTabsAsync(bool fromStartup)
    {
        if (_importDialogOpen || _env is null) return;
        List<TabSource> sources;
        try { sources = await Task.Run(TabImport.FindAll); }
        catch { sources = new(); }

        // À l'ouverture, on ne redemande que si de nouveaux sites sont ouverts depuis la dernière proposition.
        var keys = TabImport.SiteKeys(sources);
        var seen = _settings.TabImportSeenSites;
        if (fromStartup && (sources.Count == 0 || keys.All(seen.Contains))) return;
        if (sources.Count > 0)
        {
            seen.AddRange(keys.Where(k => !seen.Contains(k)));
            if (seen.Count > 1000) seen.RemoveRange(0, seen.Count - 1000);
            _settings.Save();
        }
        if (!fromStartup && sources.Count == 0)
        {
            MessageBox.Show(this,
                "Aucun onglet trouvé dans Google Chrome ni dans Mozilla Firefox.\n\n" +
                "Rempart lit les onglets que ces navigateurs enregistrent sur ce PC (ceux ouverts en ce moment, " +
                "ou à leur dernière fermeture).",
                "Rempart — Importer des onglets", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // Onglets déjà ouverts (y compris les pages de démarrage encore en chargement) : proposés décochés.
        var alreadyOpen = _tabs.Where(t => !t.IsPrivate).Select(t => t.Core?.Source).OfType<string>()
            .Concat(fromStartup ? _settings.StartupPages : Enumerable.Empty<string>());
        var dialog = new ImportTabsWindow(sources, fromStartup, _settings.OfferTabImportAtStartup, alreadyOpen) { Owner = this };
        bool ok;
        _importDialogOpen = true;
        try { ok = dialog.ShowDialog() == true; }
        finally { _importDialogOpen = false; }

        if (dialog.AskAtStartup is { } ask && ask != _settings.OfferTabImportAtStartup)
        {
            _settings.OfferTabImportAtStartup = ask;
            _settings.Save();
        }
        if (ok) await OpenImportedTabsAsync(dialog.Selected);
    }

    async Task OpenImportedTabsAsync(IReadOnlyList<ImportedTab> tabs)
    {
        if (tabs.Count == 0) return;
        // Un nouvel onglet vide laissé seul est remplacé par les onglets importés.
        var blank = _tabs.Count == 1 && _tabs[0].Core?.Source is { } src
                    && src.StartsWith(NewTabUrl, StringComparison.OrdinalIgnoreCase) ? _tabs[0] : null;
        int first = _tabs.Count;
        foreach (var tab in tabs)
            await OpenTabAsync(tab.Url, isPrivate: false);
        if (first < _tabs.Count) SelectTab(_tabs[first]);
        if (blank is not null && _tabs.Count > 1) CloseTab(blank);
    }
}
