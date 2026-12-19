using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Rempart;

/// <summary>
/// Pont entre les pages internes (Nouvel onglet, Paramètres, Historique) et l'application.
/// Les pages appellent https://rempart.internal/api/... avec fetch() ; la requête est interceptée ici et
/// n'aboutit que si la page affichée dans l'onglet est elle-même une page interne. Aucun objet n'est
/// exposé aux sites web (window.chrome.webview reste désactivé), qui ne peuvent donc ni l'appeler ni le détecter.
/// </summary>
public partial class MainWindow
{
    const string ApiPrefix = InternalOrigin + "api/";
    const string SettingsUrl = InternalOrigin + "settings.html";
    const string HistoryUrl = InternalOrigin + "history.html";

    static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static readonly (string Name, string Url)[] SearchEngines =
    {
        ("DuckDuckGo", "https://duckduckgo.com/?q="),
        ("Qwant", "https://www.qwant.com/?q="),
        ("Startpage", "https://www.startpage.com/do/search?query="),
        ("Brave Search", "https://search.brave.com/search?q="),
        ("Ecosia", "https://www.ecosia.org/search?q="),
        ("Mojeek", "https://www.mojeek.com/search?q="),
        ("Google", "https://www.google.com/search?q="),
        ("Bing", "https://www.bing.com/search?q="),
    };

    string SearchEngineName =>
        SearchEngines.FirstOrDefault(e => e.Url == _settings.SearchUrl).Name
        ?? (Uri.TryCreate(_settings.SearchUrl.Replace("%s", ""), UriKind.Absolute, out var u) ? u.Host : "le moteur choisi");

    /// <summary>Vrai si la requête est un appel au pont ; la réponse est alors déjà fournie.</summary>
    bool TryHandleApi(BrowserTab tab, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var uri = e.Request.Uri;
        if (!uri.StartsWith(ApiPrefix, StringComparison.OrdinalIgnoreCase) || _env is null) return false;

        // Seule une page interne affichée en haut de l'onglet peut parler à l'application.
        var top = tab.Core?.Source ?? "";
        if (!top.StartsWith(InternalOrigin, StringComparison.OrdinalIgnoreCase) || top.StartsWith(ApiPrefix, StringComparison.OrdinalIgnoreCase))
        {
            e.Response = _env.CreateWebResourceResponse(null, 403, "Forbidden", "");
            return true;
        }

        string body, type = "application/json; charset=utf-8";
        try
        {
            var path = new Uri(uri).AbsolutePath["/api/".Length..];
            switch (path)
            {
                case "theme.css":
                    body = Theme.Css();
                    type = "text/css; charset=utf-8";
                    break;
                case "state":
                    body = JsonSerializer.Serialize(BuildState(tab), ApiJson);
                    break;
                case "history":
                    body = JsonSerializer.Serialize(BuildHistory(GetQueryParam(uri, "q")), ApiJson);
                    break;
                case "do":
                    var result = RunCommand(tab, uri);
                    body = JsonSerializer.Serialize(new { ok = result is null, error = result }, ApiJson);
                    break;
                default:
                    e.Response = _env.CreateWebResourceResponse(null, 404, "Not Found", "");
                    return true;
            }
        }
        catch (Exception ex)
        {
            body = JsonSerializer.Serialize(new { ok = false, error = ex.Message }, ApiJson);
        }

        e.Response = _env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(body)), 200, "OK",
            $"Content-Type: {type}\r\nCache-Control: no-store");
        return true;
    }

    static readonly string PagesDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Pages")) + Path.DirectorySeparatorChar;

    /// <summary>Sert un fichier du dossier Pages (jamais en dehors de ce dossier).</summary>
    void ServeInternalFile(CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (_env is null) return;
        try
        {
            var path = Uri.UnescapeDataString(new Uri(e.Request.Uri).AbsolutePath).TrimStart('/');
            var full = Path.GetFullPath(Path.Combine(PagesDir, path));
            if (full.StartsWith(PagesDir, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
            {
                var type = Path.GetExtension(full).ToLowerInvariant() switch
                {
                    ".html" => "text/html; charset=utf-8",
                    ".css" => "text/css; charset=utf-8",
                    ".js" => "text/javascript; charset=utf-8",
                    ".png" => "image/png",
                    ".svg" => "image/svg+xml",
                    _ => "application/octet-stream",
                };
                e.Response = _env.CreateWebResourceResponse(new MemoryStream(File.ReadAllBytes(full)), 200, "OK",
                    $"Content-Type: {type}\r\nCache-Control: no-cache\r\nX-Content-Type-Options: nosniff");
                return;
            }
        }
        catch { }
        e.Response = _env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes("Page introuvable")), 404, "Not Found",
            "Content-Type: text/plain; charset=utf-8");
    }

    object BuildState(BrowserTab tab) => new
    {
        settings = new
        {
            _settings.Theme, _settings.Accent, _settings.DefaultZoom,
            _settings.ShowHomeButton, _settings.ShowSaveButton, _settings.ShowBookmarksBar, _settings.ShowShortcuts,
            _settings.SearchUrl,
            _settings.HttpsOnly, _settings.BlockTrackers, _settings.BlockYouTubeAds, _settings.SendGpc, _settings.SecureDns,
            _settings.ClearDataOnExit, _settings.KeepHistory, _settings.RememberPasswords,
            _settings.OfferTranslation, _settings.CheckUpdates, _settings.OfferTabImportEveryStartup,
            _settings.StartupPages, _settings.BlockingExceptions, _settings.HttpExceptions,
            PinnedCertificates = _settings.PinnedCertificates.Keys.ToList(),
            SiteZoom = _settings.SiteZoom.Select(kv => new { host = kv.Key, zoom = kv.Value }).ToList(),
        },
        searchEngineName = SearchEngineName,
        searchEngines = SearchEngines.Select(s => new { name = s.Name, url = s.Url }),
        accents = Theme.Accents.Select(a => new { name = a.Name, hex = a.Hex }),
        bookmarks = _userData.Bookmarks,
        shortcuts = _userData.Shortcuts,
        isPrivate = tab.IsPrivate,
        info = new
        {
            version = Updater.CurrentVersion.ToString(),
            engine = _env?.BrowserVersionString ?? "",
            blocklist = Blocklist.Count,
            dnsActive = _dnsProxy is not null,
            dnsProvider = DohResolver.ProviderName,
            historyCount = _history.Entries.Count,
        },
    };

    object BuildHistory(string? query)
    {
        IEnumerable<HistoryEntry> list = _history.Entries;
        if (!string.IsNullOrWhiteSpace(query))
            list = list.Where(h => h.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                                || h.Url.Contains(query, StringComparison.OrdinalIgnoreCase));
        return list.Reverse().Take(1500).Select(h => new { h.Title, h.Url, time = h.Time.ToString("o") });
    }

    /// <summary>Exécute une commande d'une page interne ; rend null si tout va bien, sinon un message d'erreur.</summary>
    string? RunCommand(BrowserTab tab, string uri)
    {
        string P(string name) => GetQueryParam(uri, name) ?? "";
        int I(string name) => int.TryParse(P(name), out var n) ? n : -1;

        switch (P("cmd"))
        {
            case "set":
                return SetSetting(P("key"), P("value"));

            case "go": // recherche ou adresse saisie dans la page Nouvel onglet
                var target = ToUrl(P("q"));
                if (target is null) return "Rien à chercher";
                Dispatcher.BeginInvoke(() => { tab.Core?.Navigate(target); tab.View.Focus(); });
                return null;

            case "addShortcut":
            {
                var url = ToUrl(P("url"));
                if (url is null || !IsSavableUrl(url)) return "Adresse invalide";
                var title = P("title").Trim();
                if (title.Length == 0) title = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : url;
                _userData.Shortcuts.Add(new LinkItem { Title = title, Url = url });
                _userData.Save();
                return null;
            }
            case "editShortcut":
            {
                int i = I("index");
                if (i < 0 || i >= _userData.Shortcuts.Count) return "Raccourci introuvable";
                var url = ToUrl(P("url"));
                if (url is null || !IsSavableUrl(url)) return "Adresse invalide";
                var s = _userData.Shortcuts[i];
                if (!UserData.SameUrl(s.Url, url)) s.Icon = "";
                s.Url = url;
                if (P("title").Trim().Length > 0) s.Title = P("title").Trim();
                _userData.Save();
                return null;
            }
            case "removeShortcut":
                return RemoveAt(_userData.Shortcuts, I("index"));
            case "moveShortcut":
                return Move(_userData.Shortcuts, I("from"), I("to"));

            case "renameBookmark":
            {
                int i = I("index");
                if (i < 0 || i >= _userData.Bookmarks.Count || P("title").Trim().Length == 0) return "Favori introuvable";
                _userData.Bookmarks[i].Title = P("title").Trim();
                _userData.Save();
                RefreshBookmarks();
                return null;
            }
            case "removeBookmark":
            {
                var err = RemoveAt(_userData.Bookmarks, I("index"));
                RefreshBookmarks();
                return err;
            }
            case "moveBookmark":
            {
                var err = Move(_userData.Bookmarks, I("from"), I("to"));
                RefreshBookmarks();
                return err;
            }

            case "removeException":
            {
                var list = P("kind") == "http" ? _settings.HttpExceptions : _settings.BlockingExceptions;
                list.RemoveAll(h => string.Equals(h, P("host"), StringComparison.OrdinalIgnoreCase));
                if (P("kind") == "http") _httpAllowedHosts.Remove(P("host"));
                _settings.Save();
                UpdateShield();
                return null;
            }
            case "removeSiteZoom":
                _settings.SiteZoom.Remove(P("host"));
                _settings.Save();
                ApplyZoomToAll();
                return null;
            case "unpinCertificate":
                _settings.PinnedCertificates.Remove(P("host"));
                _settings.Save();
                return null;

            case "removeStartup":
                _settings.StartupPages.Remove(P("url"));
                _settings.Save();
                return null;
            case "clearStartup":
                _settings.StartupPages.Clear();
                _settings.Save();
                return null;
            case "useOpenTabs":
                Dispatcher.BeginInvoke(SaveOpenTabsAsStartup);
                return null;
            case "importTabs":
                Dispatcher.BeginInvoke(() => _ = ImportTabsAsync(fromStartup: false));
                return null;

            case "removeHistory":
                _history.Entries.RemoveAll(h => h.Url == P("url") && h.Time.ToString("o") == P("time"));
                SaveHistory();
                return null;
            case "clearHistory":
                _history.Clear();
                SaveHistory();
                return null;

            case "clearData":
                Dispatcher.BeginInvoke(() => ClearNow_Click(this, new RoutedEventArgs()));
                return null;
            case "updateBlocklist":
                Dispatcher.BeginInvoke(() => UpdateBlocklist_Click(this, new RoutedEventArgs()));
                return null;
            case "checkUpdates":
                Dispatcher.BeginInvoke(() => Update_Click(this, new RoutedEventArgs()));
                return null;
            case "openSettings":
                Dispatcher.BeginInvoke(() => OpenOrSelectInternal(SettingsUrl + (P("section").Length > 0 ? "#" + P("section") : "")));
                return null;
        }
        return "Commande inconnue";
    }

    static string? RemoveAt(List<LinkItem> list, int i)
    {
        if (i < 0 || i >= list.Count) return "Élément introuvable";
        list.RemoveAt(i);
        return null;
    }

    string? Move(List<LinkItem> list, int from, int to)
    {
        if (from < 0 || from >= list.Count || to < 0 || to >= list.Count) return "Position invalide";
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
        _userData.Save();
        return null;
    }

    /// <summary>Modifie un réglage depuis la page Paramètres (liste fermée de réglages autorisés).</summary>
    string? SetSetting(string key, string value)
    {
        bool on = value == "true";
        switch (key)
        {
            case "theme":
                if (value is not ("dark" or "light" or "system")) return "Thème inconnu";
                _settings.Theme = value;
                ApplyTheme();
                break;
            case "accent":
                if (Theme.NormalizeHex(value) is not { } hex) return "Couleur invalide";
                _settings.Accent = hex;
                ApplyTheme();
                break;
            case "defaultZoom":
                if (!int.TryParse(value, out var z) || z < 25 || z > 500) return "Zoom invalide";
                _settings.DefaultZoom = z;
                ApplyZoomToAll();
                break;
            case "searchUrl":
                var s = value.Trim();
                if (!s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    || !Uri.TryCreate(s.Replace("%s", "x"), UriKind.Absolute, out _))
                    return "L'adresse du moteur doit commencer par https://";
                _settings.SearchUrl = s;
                break;
            case "showHomeButton": _settings.ShowHomeButton = on; ApplyToolbarSettings(); break;
            case "showSaveButton": _settings.ShowSaveButton = on; ApplyToolbarSettings(); break;
            case "showBookmarksBar": _settings.ShowBookmarksBar = on; ApplyToolbarSettings(); break;
            case "showShortcuts": _settings.ShowShortcuts = on; break;
            case "httpsOnly": _settings.HttpsOnly = on; UpdateShield(); break;
            case "blockTrackers": _settings.BlockTrackers = on; UpdateShield(); break;
            case "blockYouTubeAds": _settings.BlockYouTubeAds = on; break;
            case "sendGpc": _settings.SendGpc = on; break;
            case "checkUpdates": _settings.CheckUpdates = on; break;
            case "offerTabImportEveryStartup": _settings.OfferTabImportEveryStartup = on; break;
            case "keepHistory":
                _settings.KeepHistory = on;
                if (!on) { _history.Clear(); SaveHistory(); }
                break;
            case "clearDataOnExit":
                _settings.ClearDataOnExit = on;
                SaveHistory();
                break;
            case "offerTranslation":
                _settings.OfferTranslation = on;
                if (!on) foreach (var t in _tabs) t.IsEnglish = false;
                UpdateTranslateButton();
                break;
            case "rememberPasswords":
                _settings.RememberPasswords = on;
                foreach (var t in _tabs) if (t.Core is not null) ApplyPasswordSettings(t);
                break;
            case "secureDns":
                _settings.SecureDns = on;
                break;
            default:
                return "Réglage inconnu";
        }
        _settings.Save();
        return null;
    }

    /// <summary>Ouvre une page interne, ou bascule sur l'onglet qui l'affiche déjà.</summary>
    void OpenOrSelectInternal(string url)
    {
        var page = url.Split('#', '?')[0];
        var existing = _tabs.FirstOrDefault(t => (t.Core?.Source ?? "").StartsWith(page, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            SelectTab(existing);
            if (url.Contains('#')) existing.Core?.Navigate(url);
            return;
        }
        if (_active?.Core?.Source is { } src && src.StartsWith(NewTabUrl, StringComparison.OrdinalIgnoreCase))
            _active.Core.Navigate(url);
        else
            _ = OpenTabAsync(url, isPrivate: false);
    }

    /// <summary>Demande aux pages internes ouvertes de relire l'état (après un changement fait ailleurs).</summary>
    void RefreshInternalPages()
    {
        foreach (var t in _tabs)
        {
            if (t.Core?.Source is not { } src || !src.StartsWith(InternalOrigin, StringComparison.OrdinalIgnoreCase)) continue;
            try { _ = t.Core.ExecuteScriptAsync("window.rempartRefresh && window.rempartRefresh()"); } catch { }
        }
    }
}
