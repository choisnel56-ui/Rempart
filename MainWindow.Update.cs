using System.Windows;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace Rempart;

/// <summary>Bouton « Mise à jour » : gris quand tout est à jour, orange quand il y a quelque chose à installer.</summary>
public partial class MainWindow
{
    static readonly Brush UpdateOrange = new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23));
    static readonly Brush UpdateOnOrange = new SolidColorBrush(Color.FromRgb(0x2A, 0x1A, 0x00));

    AppRelease? _appRelease;          // nouvelle version de Rempart publiée sur GitHub
    bool _engineUpdateReady;          // Windows a installé un nouveau moteur WebView2 : redémarrer suffit
    bool _blocklistStale;             // liste de blocage absente ou vieille de plus d'une semaine
    bool _updating;
    bool _relaunchAfterExit;

    bool UpdatePending => _appRelease is not null || _engineUpdateReady || _blocklistStale;

    void InitUpdates()
    {
        Updater.Init(_dnsProxy?.Port);
        _env!.NewBrowserVersionAvailable += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            _engineUpdateReady = true;
            RefreshUpdateButton();
        });
        _blocklistStale = Updater.BlocklistStale();
        RefreshUpdateButton();

        if (_settings.CheckUpdates && DateTime.UtcNow - _settings.LastUpdateCheck > Updater.CheckInterval)
        {
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            timer.Tick += async (_, _) => { timer.Stop(); await CheckUpdatesAsync(manual: false); };
            timer.Start();
        }
    }

    void RefreshUpdateButton()
    {
        if (_updating)
        {
            UpdatePill.Background = Brushes.Transparent;
            UpdateIcon.Foreground = UpdateText.Foreground = UpdateOrange;
            UpdateText.Text = "Mise à jour…";
            UpdateText.Visibility = Visibility.Visible;
            UpdateButton.ToolTip = "Installation des mises à jour en cours…";
        }
        else if (UpdatePending)
        {
            UpdatePill.Background = UpdateOrange;
            UpdateIcon.Foreground = UpdateText.Foreground = UpdateOnOrange;
            UpdateText.Text = "Mise à jour";
            UpdateText.Visibility = Visibility.Visible;
            UpdateButton.ToolTip = "Mises à jour disponibles — cliquez pour les installer :\n" + DescribeUpdates();
        }
        else
        {
            UpdatePill.Background = Brushes.Transparent;
            UpdateIcon.Foreground = (Brush)FindResource("FgDim");
            UpdateText.Visibility = Visibility.Collapsed;
            UpdateButton.ToolTip = "Rempart est à jour"
                + (_settings.LastUpdateCheck > DateTime.MinValue
                    ? $" (vérifié le {_settings.LastUpdateCheck.ToLocalTime():dd/MM à HH:mm})" : "")
                + " — cliquez pour vérifier maintenant";
        }
    }

    string DescribeUpdates()
    {
        var lines = new List<string>();
        if (_appRelease is not null)
            lines.Add($"• Rempart : {Updater.CurrentVersion} → {_appRelease.Version}");
        if (_engineUpdateReady)
            lines.Add("• Moteur web (Microsoft Edge WebView2) : nouvelle version déjà installée par Windows, " +
                      "un redémarrage de Rempart suffit");
        if (_blocklistStale)
            lines.Add("• Liste de blocage des traqueurs : à rafraîchir");
        return string.Join("\n", lines);
    }

    async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        if (UpdatePending) await InstallUpdatesAsync();
        else await CheckUpdatesAsync(manual: true);
    }

    async Task CheckUpdatesAsync(bool manual)
    {
        if (_updating) return;
        if (manual) ShowStatus("Recherche des mises à jour…", sticky: true);
        _blocklistStale = Updater.BlocklistStale();
        var (state, release) = await Updater.CheckAppAsync();
        if (state != ReleaseCheck.Unavailable) _appRelease = release;
        _settings.LastUpdateCheck = DateTime.UtcNow;
        _settings.Save();
        RefreshUpdateButton();
        if (!manual) return;

        SaveStatusText.Visibility = Visibility.Collapsed;
        if (UpdatePending)
        {
            await InstallUpdatesAsync();
            return;
        }
        var engine = _env?.BrowserVersionString ?? "?";
        MessageBox.Show(this, state == ReleaseCheck.Unavailable
                ? $"Le moteur web (version {engine}) et la liste de blocage sont à jour.\n\n" +
                  "Les nouvelles versions de Rempart n'ont pas pu être vérifiées " +
                  "(pas de connexion, ou dépôt GitHub de Rempart non public)."
                : $"Rempart {Updater.CurrentVersion} est à jour (moteur web {engine}).",
            "Rempart", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    async Task InstallUpdatesAsync()
    {
        if (MessageBox.Show(this, "Mises à jour disponibles :\n\n" + DescribeUpdates() + "\n\nLes installer maintenant ?",
                "Rempart — Mise à jour", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _updating = true;
        RefreshUpdateButton();
        var report = new List<string>();
        try
        {
            if (_blocklistStale)
            {
                try
                {
                    int n = await Blocklist.DownloadAsync();
                    _blocklistStale = false;
                    report.Add($"liste de blocage : {n:N0} domaines");
                }
                catch (Exception ex) { report.Add("liste de blocage non téléchargée (" + ex.Message + ")"); }
            }

            if (_appRelease is not null)
            {
                var progress = new Progress<int>(p => ShowStatus($"Téléchargement de Rempart {_appRelease.Version} : {p} %", sticky: true));
                var installer = await Updater.DownloadAsync(_appRelease, progress);
                SaveStatusText.Visibility = Visibility.Collapsed;
                MessageBox.Show(this,
                    $"Rempart {_appRelease.Version} est téléchargé et vérifié.\n\n" +
                    "Rempart va se fermer, s'installer, puis se rouvrir tout seul.",
                    "Rempart — Mise à jour", MessageBoxButton.OK, MessageBoxImage.Information);
                Updater.RunInstaller(installer);
                Close();
                return;
            }

            if (_engineUpdateReady)
            {
                var done = report.Count > 0 ? "Mise à jour terminée : " + string.Join(" ; ", report) + ".\n\n" : "";
                if (MessageBox.Show(this, done + "Redémarrer Rempart maintenant pour utiliser le nouveau moteur web ?",
                        "Rempart — Mise à jour", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    _relaunchAfterExit = true;
                    Close();
                }
                return;
            }

            MessageBox.Show(this, "Mise à jour terminée : " + string.Join(" ; ", report) + ".",
                "Rempart", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            SaveStatusText.Visibility = Visibility.Collapsed;
            MessageBox.Show(this, "La mise à jour a échoué :\n" + ex.Message, "Rempart",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _updating = false;
            RefreshUpdateButton();
        }
    }
}
