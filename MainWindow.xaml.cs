using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Rempart;

public partial class MainWindow : Window
{
    const string InternalHost = "rempart.internal";
    const string InternalOrigin = "https://rempart.internal/";
    const string NewTabUrl = InternalOrigin + "newtab.html";
    const string HttpsErrorUrl = InternalOrigin + "https-error.html";
    const string CertErrorUrl = InternalOrigin + "cert-error.html";
    const string AllowHttpUrl = InternalOrigin + "allow-http";

    // Options passées au moteur Chromium.
    static readonly string[] BrowserArgs =
    {
        "--no-pings",                                              // pas de « ping » de suivi sur les liens
        "--disable-sync",
        "--disable-domain-reliability",                            // pas de rapports envoyés à Google
        "--force-webrtc-ip-handling-policy=disable_non_proxied_udp", // WebRTC ne révèle pas l'IP locale
        "--disable-features=AutofillServerCommunication",
    };

    // Fait croire aux scripts que GPC est actif (navigator.globalPrivacyControl === true).
    const string GpcScript =
        "try{Object.defineProperty(Navigator.prototype,'globalPrivacyControl',{get:()=>true,configurable:true});}catch(e){}";

    static readonly Lazy<string?> YouTubeAdScript = new(() =>
    {
        try { return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Scripts", "youtube-adblock.js")); }
        catch { return null; }
    });

    // Adresses servant uniquement aux publicités et à leur mesure sur YouTube.
    static readonly string[] YouTubeAdPaths =
    {
        "/pagead/", "/api/stats/ads", "/ptracking", "/get_midroll_info", "/pcs/activeview",
        "/youtubei/v1/player/ad_break", "/api/stats/atr", "/generate_204?ad",
    };

    readonly Settings _settings = Settings.Load();
    readonly List<BrowserTab> _tabs = new();
    readonly HashSet<string> _httpAllowedHosts = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, CoreWebView2PermissionState> _permissionDecisions = new();
    CoreWebView2Environment? _env;
    SecureDnsProxy? _dnsProxy;
    BrowserTab? _active;
    bool _exitCleanupDone;
    bool _pendingStartupClear;
    bool _addressEdited; // l'utilisateur est en train de taper une adresse
    WindowState _stateBeforeFullScreen;
    bool _fullScreen;

    public MainWindow()
    {
        InitializeComponent();
        InitLook();
        TabRow.SizeChanged += (_, _) => LayoutTabs();
        TabBar.ScrollChanged += (_, _) => UpdateTabArrows();
        TabBar.PreviewMouseWheel += (_, e) =>
        {
            if (TabBar.ScrollableWidth <= 0) return;
            ScrollTabs(e.Delta > 0 ? -2 : 2);
            e.Handled = true;
        };
        Loaded += async (_, _) => await InitAsync();
        Closing += OnClosing;
    }

    // ───────────────────────── Démarrage ─────────────────────────

    async Task InitAsync()
    {
        try
        {
            Directory.CreateDirectory(Paths.AppData);
            // Si l'effacement à la fermeture est actif, on repart d'un profil vierge (filet de sécurité
            // au cas où la fermeture précédente n'a pas pu tout effacer).
            // Avec « Retenir les mots de passe », on ne supprime pas le dossier : un effacement sélectif
            // (tout sauf les mots de passe) est fait à l'ouverture du premier onglet.
            _pendingStartupClear = _settings.ClearDataOnExit && _settings.RememberPasswords;
            if (_settings.ClearDataOnExit && !_settings.RememberPasswords && Directory.Exists(Paths.WebData))
            {
                try { Directory.Delete(Paths.WebData, recursive: true); } catch { }
            }
            Blocklist.Load();

            var args = new List<string>(BrowserArgs);
            if (_settings.SecureDns)
            {
                // Tout le trafic du moteur passe par le relais local, qui résout les noms via AdGuard DNS (DoH).
                _dnsProxy = new SecureDnsProxy();
                _dnsProxy.Start();
                args.Add($"--proxy-server=http://127.0.0.1:{_dnsProxy.Port}");
            }

            var options = new CoreWebView2EnvironmentOptions(string.Join(' ', args))
            {
                AllowSingleSignOnUsingOSPrimaryAccount = false,
                EnableTrackingPrevention = true,
                AreBrowserExtensionsEnabled = false,
            };
            GoogleTranslator.Init(_dnsProxy?.Port);
            _env = await CoreWebView2Environment.CreateAsync(null, Paths.WebData, options);

            InitUpdates();
            var startupPages = _settings.StartupPages.Where(IsSavableUrl).Distinct().ToList();
            if (startupPages.Count == 0)
            {
                await OpenTabAsync(NewTabUrl, isPrivate: false);
            }
            else
            {
                foreach (var page in startupPages)
                    await OpenTabAsync(page, isPrivate: false);
                if (_tabs.Count > 0) SelectTab(_tabs[0]);
            }
            _ = RunStartupQuestionsAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "Impossible de démarrer le moteur web (WebView2).\n\n" + ex.Message,
                "Rempart", MessageBoxButton.OK, MessageBoxImage.Error);
            Close();
        }
    }

    // ───────────────────────── Onglets ─────────────────────────

    async Task OpenTabAsync(string url, bool isPrivate, int? index = null)
    {
        if (_env is null) return;
        var tab = new BrowserTab(isPrivate, (Style)FindResource("IconButton"));
        tab.Header.MouseLeftButtonDown += (_, _) => SelectTab(tab);
        tab.Header.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) CloseTab(tab); };
        tab.CloseButton.Click += (_, _) => CloseTab(tab);
        WireTabHeader(tab);
        InitZoom(tab);

        int at = Math.Clamp(index ?? _tabs.Count, 0, _tabs.Count);
        TabStrip.Children.Insert(at, tab.Header);
        WebHost.Children.Add(tab.View);
        _tabs.Insert(at, tab);
        LayoutTabs();
        SelectTab(tab);
        if (at == _tabs.Count - 1) TabBar.ScrollToRightEnd();

        var controllerOptions = _env.CreateCoreWebView2ControllerOptions();
        controllerOptions.ProfileName = isPrivate ? "Prive" : "Defaut";
        controllerOptions.IsInPrivateModeEnabled = isPrivate; // tout reste en mémoire, rien sur le disque

        try
        {
            await tab.View.EnsureCoreWebView2Async(_env, controllerOptions);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Échec de création de l'onglet : " + ex.Message, "Rempart");
            CloseTab(tab);
            return;
        }
        if (!_tabs.Contains(tab)) return; // fermé pendant l'initialisation

        await ConfigureSecurityAsync(tab);
        ApplyColorScheme(tab.Core!);
        if (_pendingStartupClear && !isPrivate)
        {
            _pendingStartupClear = false;
            try { await tab.Core!.Profile.ClearBrowsingDataAsync(KindsToClear()); } catch { }
        }
        tab.Core!.Navigate(url);
        if (url == NewTabUrl && tab == _active)
        {
            AddressBar.Focus();
        }
    }

    void SelectTab(BrowserTab tab)
    {
        _active = tab;
        _addressEdited = false;
        foreach (var t in _tabs) t.SetActive(t == tab);
        tab.Header.BringIntoView();
        UpdateChrome();
    }

    void CloseTab(BrowserTab tab)
    {
        if (_tabs.Count == 1 && _tabs[0] == tab)
        {
            Close();
            return;
        }
        int index = _tabs.IndexOf(tab);
        if (index < 0) return;
        RememberClosedTab(tab, index);
        _tabs.RemoveAt(index);
        TabStrip.Children.Remove(tab.Header);
        WebHost.Children.Remove(tab.View);
        tab.View.Dispose();
        LayoutTabs();
        if (tab == _active) SelectTab(_tabs[Math.Min(index, _tabs.Count - 1)]);
    }

    /// <summary>
    /// Partage la largeur de la barre entre les onglets, pour qu'ils soient tous visibles
    /// quelle que soit la taille de la fenêtre (220 pixels chacun au plus, l'icône seule au moins).
    /// </summary>
    void LayoutTabs()
    {
        if (_tabs.Count == 0 || TabRow.ActualWidth <= 0) return;
        static double Outer(FrameworkElement b) => b.Width + b.Margin.Left + b.Margin.Right;
        double room = TabRow.ActualWidth - Outer(NewTabButton) - 2;
        double each = Math.Floor(room / _tabs.Count) - 2; // 2 = écart entre deux onglets
        bool overflow = each < BrowserTab.MinHeaderWidth;
        if (overflow) room -= Outer(TabsLeftButton) + Outer(TabsRightButton);
        double width = Math.Clamp(each, BrowserTab.MinHeaderWidth, BrowserTab.MaxHeaderWidth);
        foreach (var t in _tabs) t.SetWidth(width);
        TabBar.MaxWidth = Math.Max(0, room);
        var arrows = overflow ? Visibility.Visible : Visibility.Collapsed;
        TabsLeftButton.Visibility = arrows;
        TabsRightButton.Visibility = arrows;
        _active?.Header.BringIntoView();
        UpdateTabArrows();
    }

    /// <summary>Flèches grisées quand on est déjà au bout de la barre.</summary>
    void UpdateTabArrows()
    {
        TabsLeftButton.IsEnabled = TabBar.HorizontalOffset > 0.5;
        TabsRightButton.IsEnabled = TabBar.HorizontalOffset < TabBar.ScrollableWidth - 0.5;
        TabsLeftButton.Opacity = TabsLeftButton.IsEnabled ? 1 : 0.35;
        TabsRightButton.Opacity = TabsRightButton.IsEnabled ? 1 : 0.35;
    }

    /// <summary>Fait défiler la barre d'onglets d'un nombre d'onglets (négatif : vers la gauche).</summary>
    void ScrollTabs(int count)
    {
        double step = (_tabs.Count > 0 ? _tabs[0].Header.ActualWidth : BrowserTab.MinHeaderWidth) + 2;
        TabBar.ScrollToHorizontalOffset(Math.Clamp(TabBar.HorizontalOffset + count * step, 0, TabBar.ScrollableWidth));
    }

    void TabsLeft_Click(object sender, RoutedEventArgs e) => ScrollTabs(-4);
    void TabsRight_Click(object sender, RoutedEventArgs e) => ScrollTabs(4);

    void CycleTab(int delta)
    {
        if (_active is null || _tabs.Count < 2) return;
        int i = (_tabs.IndexOf(_active) + delta + _tabs.Count) % _tabs.Count;
        SelectTab(_tabs[i]);
    }

    // ───────────────────────── Sécurité ─────────────────────────

    async Task ConfigureSecurityAsync(BrowserTab tab)
    {
        var core = tab.Core!;
        var s = core.Settings;
        s.IsGeneralAutofillEnabled = false;    // aucune donnée de formulaire enregistrée
        ApplyPasswordSettings(tab);            // mots de passe : selon l'option (jamais en privé)
        s.AreHostObjectsAllowed = false;       // aucun pont entre les pages et l'application
        s.IsWebMessageEnabled = false;
        s.IsReputationCheckingRequired = true; // SmartScreen : sites et téléchargements malveillants
        s.IsStatusBarEnabled = true;
        s.AreDevToolsEnabled = true;

        core.Profile.PreferredTrackingPreventionLevel = CoreWebView2TrackingPreventionLevel.Strict;
        core.Profile.IsGeneralAutofillEnabled = false;

        // Pages internes (nouvel onglet, paramètres…) : servies par OnWebResourceRequested depuis le dossier Pages.
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
            CoreWebView2WebResourceRequestSourceKinds.All);

        if (_settings.SendGpc)
            await core.AddScriptToExecuteOnDocumentCreatedAsync(GpcScript);

        if (_settings.BlockYouTubeAds && YouTubeAdScript.Value is { } ytScript)
            await core.AddScriptToExecuteOnDocumentCreatedAsync(ytScript);

        core.NavigationStarting += (_, e) => OnNavigationStarting(tab, e);
        core.FrameNavigationStarting += (_, e) =>
        {
            // Les cadres (iframes) en HTTP non chiffré sont bloqués en mode HTTPS uniquement.
            if (_settings.HttpsOnly && IsInsecureHttp(e.Uri) && !IsHttpAllowed(HostOf(e.Uri)))
                e.Cancel = true;
        };
        core.NavigationCompleted += (_, e) => OnNavigationCompleted(tab, e);
        core.SourceChanged += (_, _) =>
        {
            ApplySiteZoom(tab);
            if (tab == _active) UpdateChrome();
        };
        core.HistoryChanged += (_, _) => { if (tab == _active) UpdateNavButtons(); };
        core.DocumentTitleChanged += (_, _) =>
        {
            tab.SetTitle(core.DocumentTitle);
            if (tab == _active) UpdateWindowTitle();
            if (!tab.IsPrivate && IsSavableUrl(core.Source)) _history.UpdateTitle(core.Source, core.DocumentTitle ?? "");
        };
        core.FaviconChanged += async (_, _) => await LoadFaviconAsync(tab);
        core.WebResourceRequested += (_, e) => OnWebResourceRequested(tab, e);
        core.NewWindowRequested += (_, e) => OnNewWindowRequested(tab, e);
        core.PermissionRequested += (_, e) => OnPermissionRequested(e);
        core.DownloadStarting += (_, e) => OnDownloadStarting(e);
        core.LaunchingExternalUriScheme += (_, e) => OnLaunchingExternalUriScheme(e);
        core.ServerCertificateErrorDetected += (_, e) =>
        {
            // Certificat invalide : refusé, sauf s'il correspond exactement à une empreinte épinglée pour ce serveur.
            if (IsPinnedCertificate(e)) { e.Action = CoreWebView2ServerCertificateErrorAction.AlwaysAllow; return; }
            e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
            // Page principale concernée : on explique le blocage au lieu de rester silencieux.
            var url = e.RequestUri;
            if (tab.CurrentNavUri is { } nav && string.Equals(HostOf(nav), HostOf(url), StringComparison.OrdinalIgnoreCase))
            {
                var why = e.ErrorStatus switch
                {
                    CoreWebView2WebErrorStatus.CertificateExpired => "expired",
                    CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect => "name",
                    CoreWebView2WebErrorStatus.CertificateRevoked => "revoked",
                    CoreWebView2WebErrorStatus.CertificateIsInvalid => "untrusted",
                    _ => "other",
                };
                Dispatcher.BeginInvoke(() => tab.Core?.Navigate($"{CertErrorUrl}?why={why}&url={Uri.EscapeDataString(url)}"));
            }
        };
        core.ContainsFullScreenElementChanged += (_, _) => SetFullScreen(core.ContainsFullScreenElement);
    }

    void ApplyPasswordSettings(BrowserTab tab)
    {
        bool on = _settings.RememberPasswords && !tab.IsPrivate;
        tab.Core!.Settings.IsPasswordAutosaveEnabled = on;
        tab.Core.Profile.IsPasswordAutosaveEnabled = on;
    }

    /// <summary>
    /// Ce qu'il faut effacer : tout, ou tout sauf les mots de passe si on les retient.
    /// Attention : dans WebView2, AllProfile est un indicateur à part entière (et non la somme des autres) :
    /// « AllProfile sans PasswordAutosave » effacerait quand même les mots de passe. On énumère donc chaque type.
    /// </summary>
    CoreWebView2BrowsingDataKinds KindsToClear() => _settings.RememberPasswords
        ? CoreWebView2BrowsingDataKinds.AllSite            // cookies, stockage local, IndexedDB, cache des sites…
          | CoreWebView2BrowsingDataKinds.ServiceWorkers
          | CoreWebView2BrowsingDataKinds.DiskCache
          | CoreWebView2BrowsingDataKinds.DownloadHistory
          | CoreWebView2BrowsingDataKinds.GeneralAutofill
          | CoreWebView2BrowsingDataKinds.BrowsingHistory
          | CoreWebView2BrowsingDataKinds.Settings
        : CoreWebView2BrowsingDataKinds.AllProfile;

    /// <summary>Vrai seulement si le certificat présenté est exactement celui épinglé pour cet hôte:port.</summary>
    bool IsPinnedCertificate(CoreWebView2ServerCertificateErrorDetectedEventArgs e)
    {
        try
        {
            if (e.ErrorStatus is CoreWebView2WebErrorStatus.CertificateRevoked or CoreWebView2WebErrorStatus.CertificateExpired)
                return false;
            var uri = new Uri(e.RequestUri);
            if (uri.Scheme != Uri.UriSchemeHttps) return false;
            if (!_settings.PinnedCertificates.TryGetValue($"{uri.Host}:{uri.Port}", out var pinned)) return false;
            using var cert = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(e.ServerCertificate.ToPemEncoding());
            var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(cert.RawData));
            return string.Equals(actual, pinned.Replace(":", "").Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    void OnNavigationStarting(BrowserTab tab, CoreWebView2NavigationStartingEventArgs e)
    {
        var uri = e.Uri;

        // Bouton « Continuer en HTTP » de la page d'erreur : accepté seulement depuis cette page.
        if (uri.StartsWith(AllowHttpUrl, StringComparison.OrdinalIgnoreCase))
        {
            e.Cancel = true;
            var from = tab.Core?.Source ?? "";
            var target = GetQueryParam(uri, "url");
            if (from.StartsWith(HttpsErrorUrl, StringComparison.OrdinalIgnoreCase)
                && target is not null && target.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                _httpAllowedHosts.Add(HostOf(target));
                // Case « Toujours autoriser ce site » : l'exception est retenue (modifiable dans les paramètres).
                if (GetQueryParam(uri, "always") == "1" && !tab.IsPrivate
                    && !MatchesException(_settings.HttpExceptions, HostOf(target)))
                {
                    _settings.HttpExceptions.Add(HostOf(target).ToLowerInvariant());
                    _settings.Save();
                }
                Dispatcher.BeginInvoke(() => tab.Core?.Navigate(target));
            }
            return;
        }

        // Mode HTTPS uniquement : on remplace http:// par https://.
        if (_settings.HttpsOnly && IsInsecureHttp(uri) && !IsHttpAllowed(HostOf(uri)))
        {
            e.Cancel = true;
            var https = "https://" + uri["http://".Length..];
            tab.OriginalHttpUrl = uri;
            tab.PendingUpgradeUrl = https;
            Dispatcher.BeginInvoke(() => tab.Core?.Navigate(https));
            return;
        }

        if (tab.PendingUpgradeUrl is not null && string.Equals(uri, tab.PendingUpgradeUrl, StringComparison.OrdinalIgnoreCase))
            tab.PendingUpgradeNavId = e.NavigationId;

        tab.CurrentNavUri = uri;
        if (!e.IsRedirected)
        {
            tab.BlockedCount = 0;
            tab.BlockedHosts.Clear();
            if (tab == _active) UpdateShield();
        }
    }

    void OnNavigationCompleted(BrowserTab tab, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (tab.PendingUpgradeNavId == e.NavigationId)
        {
            var original = tab.OriginalHttpUrl;
            tab.PendingUpgradeNavId = null;
            tab.PendingUpgradeUrl = null;
            tab.OriginalHttpUrl = null;

            // Le site ne répond pas en HTTPS : on prévient au lieu de basculer en clair.
            if (!e.IsSuccess && original is not null
                && e.WebErrorStatus is not (CoreWebView2WebErrorStatus.OperationCanceled
                    or CoreWebView2WebErrorStatus.HostNameNotResolved
                    or CoreWebView2WebErrorStatus.Disconnected))
            {
                tab.Core?.Navigate(HttpsErrorUrl + "?url=" + Uri.EscapeDataString(original));
            }
        }
        tab.CurrentNavUri = null;
        if (e.IsSuccess) RecordHistory(tab);
        if (tab == _active) UpdateChrome();
        _ = OnPageLoadedForTranslationAsync(tab, e.IsSuccess);
    }

    void OnWebResourceRequested(BrowserTab tab, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var requestUri = e.Request.Uri;
        if (requestUri.StartsWith(InternalOrigin, StringComparison.OrdinalIgnoreCase))
        {
            if (!TryHandleApi(tab, e)) ServeInternalFile(e);
            return;
        }

        if (_settings.SendGpc)
            e.Request.Headers.SetHeader("Sec-GPC", "1");

        if (_env is null) return;
        if (!Uri.TryCreate(requestUri, UriKind.Absolute, out var u) || string.IsNullOrEmpty(u.Host)) return;

        // Site mis en exception par l'utilisateur : ni traqueurs ni publicités bloqués sur ses pages.
        if (IsBlockingExempt(tab)) return;

        if (_settings.BlockYouTubeAds && IsYouTubeAdRequest(u))
        {
            e.Response = _env.CreateWebResourceResponse(null, 403, "Blocked by Rempart", "");
            CountBlocked(tab, "Publicités YouTube");
            return;
        }

        if (!_settings.BlockTrackers) return;
        if (!Blocklist.IsBlocked(u.Host)) return;

        // On ne bloque jamais le site que l'on visite lui-même (ni ses sous-domaines).
        var pageHost = HostOf(tab.CurrentNavUri ?? tab.Core?.Source ?? "");
        if (SameSiteFamily(u.Host, pageHost)) return;

        e.Response = _env.CreateWebResourceResponse(null, 403, "Blocked by Rempart", "");
        CountBlocked(tab, u.Host);
    }

    void OnNewWindowRequested(BrowserTab tab, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (!e.IsUserInitiated)
        {
            // Fenêtre surgissante ouverte sans clic de l'utilisateur : bloquée.
            CountBlocked(tab, PopupLabel);
            return;
        }
        // Ouverture dans un nouvel onglet, sans lien « opener » avec la page d'origine.
        _ = OpenTabAsync(e.Uri, tab.IsPrivate);
    }

    void OnPermissionRequested(CoreWebView2PermissionRequestedEventArgs e)
    {
        e.SavesInProfile = false;
        switch (e.PermissionKind)
        {
            // Rarement utiles, souvent exploités pour l'empreinte numérique : toujours refusés.
            case CoreWebView2PermissionKind.OtherSensors:
            case CoreWebView2PermissionKind.LocalFonts:
            case CoreWebView2PermissionKind.MidiSystemExclusiveMessages:
            case CoreWebView2PermissionKind.WindowManagement:
                e.State = CoreWebView2PermissionState.Deny;
                return;
            case CoreWebView2PermissionKind.Autoplay:
                e.State = CoreWebView2PermissionState.Allow;
                return;
        }

        var origin = OriginOf(e.Uri);
        var key = origin + "|" + e.PermissionKind;
        if (_permissionDecisions.TryGetValue(key, out var known))
        {
            e.State = known;
            return;
        }

        var deferral = e.GetDeferral();
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                var answer = MessageBox.Show(this,
                    $"Le site {origin} demande l'accès à : {DescribePermission(e.PermissionKind)}.\n\n" +
                    "Autoriser jusqu'à la fermeture de Rempart ?",
                    "Rempart — Autorisation", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                var state = answer == MessageBoxResult.Yes ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
                _permissionDecisions[key] = state;
                e.State = state;
            }
            finally { deferral.Complete(); }
        });
    }

    void OnDownloadStarting(CoreWebView2DownloadStartingEventArgs e)
    {
        var deferral = e.GetDeferral();
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                var name = Path.GetFileName(e.ResultFilePath);
                var source = Shorten(e.DownloadOperation.Uri, 100);
                var size = e.DownloadOperation.TotalBytesToReceive is ulong b && b > 0 ? $"\nTaille : {FormatBytes(b)}" : "";
                var answer = MessageBox.Show(this,
                    $"Télécharger ce fichier ?\n\nNom : {name}\nSource : {source}{size}\n\n" +
                    "N'ouvrez que les fichiers provenant de sites de confiance.",
                    "Rempart — Téléchargement", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                if (answer != MessageBoxResult.Yes) e.Cancel = true;
            }
            finally { deferral.Complete(); }
        });
    }

    void OnLaunchingExternalUriScheme(CoreWebView2LaunchingExternalUriSchemeEventArgs e)
    {
        var deferral = e.GetDeferral();
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                var answer = MessageBox.Show(this,
                    $"Une page veut ouvrir une application externe :\n\n{Shorten(e.Uri, 150)}\n\nDepuis : {e.InitiatingOrigin}\n\nAutoriser ?",
                    "Rempart — Application externe", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                e.Cancel = answer != MessageBoxResult.Yes;
            }
            finally { deferral.Complete(); }
        });
    }

    // ───────────────────────── Interface ─────────────────────────

    void UpdateChrome()
    {
        UpdateAddressBar();
        UpdateNavButtons();
        UpdateShield();
        UpdateWindowTitle();
        UpdateTranslateButton();
        UpdateStar();
        UpdateZoomIndicator();
    }

    void UpdateAddressBar()
    {
        if (_active?.Core is not { } core)
        {
            SetSecurityIcon("", "FgDim", "");
            return;
        }
        var src = core.Source ?? "";
        if (!_addressEdited)
            AddressBar.Text = src.StartsWith(NewTabUrl, StringComparison.OrdinalIgnoreCase) || src == "about:blank" ? "" : src;

        if (src.StartsWith(InternalOrigin, StringComparison.OrdinalIgnoreCase) || src == "about:blank")
            SetSecurityIcon("", "Accent", _active.IsPrivate ? "Onglet privé — rien n'est conservé" : "Page interne de Rempart");
        else if (src.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            SetSecurityIcon("", "Accent", "Connexion chiffrée (HTTPS)");
        else if (src.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            SetSecurityIcon("", "Danger", "Connexion NON sécurisée (HTTP) — n'entrez aucune donnée personnelle");
        else
            SetSecurityIcon("", "FgDim", "");
    }

    void SetSecurityIcon(string glyph, string brushKey, string tooltip)
    {
        SecurityIcon.Text = glyph;
        SecurityIcon.Foreground = (Brush)FindResource(brushKey);
        SecurityIcon.ToolTip = string.IsNullOrEmpty(tooltip) ? null : tooltip;
    }

    void UpdateNavButtons()
    {
        BackButton.IsEnabled = _active?.Core?.CanGoBack == true;
        ForwardButton.IsEnabled = _active?.Core?.CanGoForward == true;
    }

    void UpdateWindowTitle() =>
        Title = _active is null ? "Rempart" : $"{_active.Title} — Rempart{(_active.IsPrivate ? " (privé)" : "")}";

    async Task LoadFaviconAsync(BrowserTab tab)
    {
        try
        {
            if (tab.Core is null || string.IsNullOrEmpty(tab.Core.FaviconUri)) { tab.FaviconPng = null; tab.SetFavicon(null); return; }
            using var stream = await tab.Core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            tab.FaviconPng = ms.ToArray();
            tab.SetFavicon(BrowserTab.DecodePng(tab.FaviconPng));
            ShareFavicon(tab);
        }
        catch { tab.FaviconPng = null; tab.SetFavicon(null); }
    }

    void SetFullScreen(bool on)
    {
        if (on == _fullScreen) return;
        _fullScreen = on;
        ApplyToolbarSettings();
        if (on)
        {
            _stateBeforeFullScreen = WindowState;
            TabRow.Visibility = Visibility.Collapsed;
            ToolBar.Visibility = Visibility.Collapsed;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Normal; // nécessaire pour recouvrir la barre des tâches
            WindowState = WindowState.Maximized;
        }
        else
        {
            TabRow.Visibility = Visibility.Visible;
            ToolBar.Visibility = Visibility.Visible;
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = _stateBeforeFullScreen;
        }
    }

    void NavigateFromInput(string text)
    {
        var url = ToUrl(text);
        if (url is null || _active?.Core is null) return;
        _addressEdited = false;
        _active.Core.Navigate(url);
        _active.View.Focus();
    }

    string? ToUrl(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return null;

        if (Uri.TryCreate(text, UriKind.Absolute, out var abs) && (abs.Scheme == "https" || abs.Scheme == "http"))
            return abs.AbsoluteUri;

        bool looksLikeHost = !text.Contains(' ') &&
            (text.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) || text.Contains('.')) &&
            Uri.TryCreate("https://" + text, UriKind.Absolute, out var guess) && guess.Host.Length > 0;
        if (looksLikeHost)
        {
            return text.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) || text.StartsWith("127.0.0.1")
                ? "http://" + text
                : "https://" + text;
        }
        // Tout le reste (y compris javascript:, file:, etc.) devient une recherche.
        var q = Uri.EscapeDataString(text);
        return _settings.SearchUrl.Contains("%s") ? _settings.SearchUrl.Replace("%s", q) : _settings.SearchUrl + q;
    }

    // ───────────────────────── Événements de l'interface ─────────────────────────

    void NewTab_Click(object sender, RoutedEventArgs e) => _ = OpenTabAsync(NewTabUrl, false);
    void NewPrivateTab_Click(object sender, RoutedEventArgs e) => _ = OpenTabAsync(NewTabUrl, true);
    void Back_Click(object sender, RoutedEventArgs e) { if (_active?.Core?.CanGoBack == true) _active.Core.GoBack(); }
    void Forward_Click(object sender, RoutedEventArgs e) { if (_active?.Core?.CanGoForward == true) _active.Core.GoForward(); }
    void Reload_Click(object sender, RoutedEventArgs e) => _active?.Core?.Reload();
    void Home_Click(object sender, RoutedEventArgs e) => _active?.Core?.Navigate(NewTabUrl);
    void DevTools_Click(object sender, RoutedEventArgs e) => _active?.Core?.OpenDevToolsWindow();

    // ───────────────────────── Pages de démarrage ─────────────────────────

    void StartupMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, StartupMenu)) return;
        var items = StartupMenu.Items;
        items.Clear();

        var useOpenTabs = MenuText("Utiliser les onglets ouverts");
        useOpenTabs.ToolTip = "Remplace la liste par les onglets ouverts maintenant (hors onglets privés)";
        useOpenTabs.Click += (_, _) => SaveOpenTabsAsStartup();
        items.Add(useOpenTabs);

        var current = _active?.Core?.Source;
        var addCurrent = MenuText("Ajouter la page actuelle");
        addCurrent.IsEnabled = _active is { IsPrivate: false } && IsSavableUrl(current)
            && !_settings.StartupPages.Contains(current!);
        addCurrent.Click += (_, _) =>
        {
            _settings.StartupPages.Add(current!);
            _settings.Save();
        };
        items.Add(addCurrent);
        items.Add(new Separator());

        if (_settings.StartupPages.Count == 0)
        {
            items.Add(new MenuItem { Header = MenuLabel("Aucune page : un nouvel onglet s’ouvre au démarrage"), IsEnabled = false });
            return;
        }

        foreach (var url in _settings.StartupPages.ToList())
        {
            var item = MenuText(Shorten(url, 70));
            item.InputGestureText = "Retirer ✕";
            item.ToolTip = url + "\nCliquer pour retirer cette page de la liste";
            item.Click += (_, _) =>
            {
                _settings.StartupPages.Remove(url);
                _settings.Save();
            };
            items.Add(item);
        }
        items.Add(new Separator());
        var clear = MenuText("Tout retirer");
        clear.Click += (_, _) =>
        {
            _settings.StartupPages.Clear();
            _settings.Save();
        };
        items.Add(clear);
    }

    void SaveOpenTabsAsStartup()
    {
        var urls = _tabs.Where(t => !t.IsPrivate)
            .Select(t => t.Core?.Source)
            .Where(IsSavableUrl)
            .Select(u => u!)
            .Distinct()
            .ToList();
        if (urls.Count == 0)
        {
            MessageBox.Show(this, "Aucun onglet à enregistrer : ouvrez d’abord des sites (les onglets privés et les pages vides sont ignorés).",
                "Rempart", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _settings.StartupPages = urls;
        _settings.Save();
        RefreshInternalPages();
        MessageBox.Show(this,
            $"{urls.Count} page(s) s’ouvriront au prochain démarrage :\n\n" + string.Join("\n", urls.Select(u => "• " + Shorten(u, 80))),
            "Rempart — Pages de démarrage", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    static bool IsSavableUrl(string? url) =>
        url is not null
        && (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        && !url.StartsWith(InternalOrigin, StringComparison.OrdinalIgnoreCase);

    // Un TextBlock comme en-tête évite que WPF transforme les « _ » des adresses en raccourcis clavier.
    static TextBlock MenuLabel(string text) => new() { Text = text };
    static MenuItem MenuText(string text) => new() { Header = MenuLabel(text) };

    void Menu_Click(object sender, RoutedEventArgs e)
    {
        MainMenu.PlacementTarget = MenuButton;
        MainMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        MainMenu.IsOpen = true;
    }

    async void UpdateBlocklist_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Cursor = Cursors.Wait;
            int n = await Blocklist.DownloadAsync();
            RefreshInternalPages();
            MessageBox.Show(this, $"Liste de blocage mise à jour : {n:N0} domaines.", "Rempart",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "La mise à jour a échoué : " + ex.Message, "Rempart",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { Cursor = null; }
    }

    async void ClearNow_Click(object sender, RoutedEventArgs e)
    {
        var normal = _tabs.FirstOrDefault(t => !t.IsPrivate && t.Core is not null);
        if (normal is null) return;
        if (MessageBox.Show(this, "Effacer l'historique, les cookies, le cache, le zoom retenu pour chaque site et les données des sites ?\n\n" +
                "Vos favoris, vos raccourcis et vos paramètres sont conservés.",
                "Rempart", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        await normal.Core!.Profile.ClearBrowsingDataAsync(KindsToClear());
        _permissionDecisions.Clear();
        _httpAllowedHosts.Clear();
        _closedTabs.Clear();
        _history.Clear();
        SaveHistory();
        _settings.SiteZoom.Clear();
        _settings.Save();
        ApplyZoomToAll();
        RefreshInternalPages();
        MessageBox.Show(this, _settings.RememberPasswords
            ? "Données de navigation effacées (mots de passe conservés)."
            : "Données de navigation effacées.", "Rempart");
    }

    void AddressBar_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Back or Key.Delete) _addressEdited = true;
        if (e.Key == Key.Enter)
        {
            NavigateFromInput(AddressBar.Text);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _addressEdited = false;
            Keyboard.ClearFocus();
            _active?.View.Focus();
            UpdateAddressBar();
            e.Handled = true;
        }
    }

    void AddressBar_TextInput(object sender, TextCompositionEventArgs e) => _addressEdited = true;

    void AddressBar_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => AddressBar.SelectAll();

    void AddressBar_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!AddressBar.IsKeyboardFocusWithin)
        {
            AddressBar.Focus();
            e.Handled = true;
        }
    }

    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool ctrl = mods.HasFlag(ModifierKeys.Control), shift = mods.HasFlag(ModifierKeys.Shift), alt = mods.HasFlag(ModifierKeys.Alt);

        bool handled = true;
        if (ctrl && shift && key == Key.N) _ = OpenTabAsync(NewTabUrl, true);
        else if (ctrl && shift && key == Key.T) ReopenClosedTab();
        else if (ctrl && shift && key == Key.B) ToggleBookmarksBar();
        else if (ctrl && key == Key.T) _ = OpenTabAsync(NewTabUrl, false);
        else if (ctrl && key == Key.D) ToggleBookmark();
        else if (ctrl && key == Key.H) OpenOrSelectInternal(HistoryUrl);
        else if (ctrl && key == Key.OemComma) OpenOrSelectInternal(SettingsUrl);
        else if (ctrl && key is Key.OemPlus or Key.Add) StepZoom(+1);
        else if (ctrl && key is Key.OemMinus or Key.Subtract or Key.D6) StepZoom(-1); // D6 : touche « - » du clavier AZERTY
        else if (ctrl && key is Key.D0 or Key.NumPad0) ResetZoom();
        else if (alt && key == Key.Home) Home_Click(this, e);
        else if (ctrl && key == Key.W) { if (_active is not null) CloseTab(_active); }
        else if ((ctrl && key == Key.L) || key == Key.F6) AddressBar.Focus();
        else if (key == Key.F5 || (ctrl && key == Key.R)) _active?.Core?.Reload();
        else if (ctrl && key == Key.Tab) CycleTab(shift ? -1 : 1);
        else if (alt && key == Key.Left) Back_Click(this, e);
        else if (alt && key == Key.Right) Forward_Click(this, e);
        else if (ctrl && key == Key.S) _ = SavePageAsync("mhtml");
        else if (key == Key.F12) _active?.Core?.OpenDevToolsWindow();
        else if (key == Key.F11) SetFullScreen(!_fullScreen);
        else handled = false;
        e.Handled = handled;
    }

    // ───────────────────────── Fermeture ─────────────────────────

    async void OnClosing(object? sender, CancelEventArgs e)
    {
        _settings.Save();
        SaveHistory();
        if (_exitCleanupDone || !_settings.ClearDataOnExit) return;
        var normal = _tabs.FirstOrDefault(t => !t.IsPrivate && t.Core is not null);
        if (normal is null) return;

        e.Cancel = true;
        _exitCleanupDone = true;
        try { await normal.Core!.Profile.ClearBrowsingDataAsync(KindsToClear()); } catch { }
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
        _dnsProxy?.Dispose();
        if (_relaunchAfterExit) Updater.RelaunchAfterExit();
        base.OnClosed(e);
    }

    // ───────────────────────── Utilitaires ─────────────────────────

    static bool IsYouTubeAdRequest(Uri u)
    {
        var host = u.Host;
        bool youtube = host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".youtube-nocookie.com", StringComparison.OrdinalIgnoreCase);
        if (!youtube) return false;
        var pathAndQuery = u.PathAndQuery;
        foreach (var p in YouTubeAdPaths)
            if (pathAndQuery.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static bool IsInsecureHttp(string uri)
    {
        if (!uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return false;
        var host = HostOf(uri);
        return !(host is "localhost" or "127.0.0.1" or "[::1]" || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase));
    }

    static string HostOf(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) ? u.Host : "";

    static string OriginOf(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority) : uri;

    static bool SameSiteFamily(string a, string b) =>
        b.Length > 0 && (a.Equals(b, StringComparison.OrdinalIgnoreCase)
            || a.EndsWith("." + b, StringComparison.OrdinalIgnoreCase)
            || b.EndsWith("." + a, StringComparison.OrdinalIgnoreCase));

    static string? GetQueryParam(string uri, string name)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) return null;
        foreach (var part in u.Query.TrimStart('?').Split('&'))
        {
            int eq = part.IndexOf('=');
            if (eq > 0 && part[..eq] == name) return Uri.UnescapeDataString(part[(eq + 1)..]);
        }
        return null;
    }

    static string DescribePermission(CoreWebView2PermissionKind kind) => kind switch
    {
        CoreWebView2PermissionKind.Microphone => "votre microphone",
        CoreWebView2PermissionKind.Camera => "votre caméra",
        CoreWebView2PermissionKind.Geolocation => "votre position",
        CoreWebView2PermissionKind.Notifications => "l'envoi de notifications",
        CoreWebView2PermissionKind.ClipboardRead => "la lecture de votre presse-papiers",
        CoreWebView2PermissionKind.MultipleAutomaticDownloads => "plusieurs téléchargements automatiques",
        CoreWebView2PermissionKind.FileReadWrite => "la lecture et l'écriture de fichiers",
        _ => kind.ToString(),
    };

    static string Shorten(string s, int max) => s.Length <= max ? s : s[..max] + "…";

    static string FormatBytes(ulong b) =>
        b >= 1UL << 30 ? $"{b / (double)(1UL << 30):0.0} Go" :
        b >= 1UL << 20 ? $"{b / (double)(1UL << 20):0.0} Mo" :
        $"{b / 1024.0:0} Ko";
}
