using System.IO;
using System.Text.Json;

namespace Rempart;

/// <summary>Un lien enregistré : favori ou raccourci de la page Nouvel onglet.</summary>
public sealed class LinkItem
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    /// <summary>Icône du site, en PNG encodé en base64 (vide si inconnue).</summary>
    public string Icon { get; set; } = "";
}

/// <summary>Favoris et raccourcis, dans %LOCALAPPDATA%\Rempart\favoris.json.
/// Ils ne sont jamais effacés avec les données de navigation : c'est l'utilisateur qui les a choisis.</summary>
public sealed class UserData
{
    public List<LinkItem> Bookmarks { get; set; } = new();
    public List<LinkItem> Shortcuts { get; set; } = new();

    public static UserData Load()
    {
        try
        {
            if (File.Exists(Paths.UserDataFile))
                return JsonSerializer.Deserialize<UserData>(File.ReadAllText(Paths.UserDataFile)) ?? new UserData();
        }
        catch { }
        return new UserData();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Paths.AppData);
            File.WriteAllText(Paths.UserDataFile, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public LinkItem? FindBookmark(string? url) =>
        url is null ? null : Bookmarks.FirstOrDefault(b => SameUrl(b.Url, url));

    public static bool SameUrl(string a, string b) =>
        string.Equals(a.TrimEnd('/'), b.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Donne l'icône d'un site aux favoris et raccourcis de ce site qui n'en ont pas encore.</summary>
    public bool FillMissingIcons(string pageUrl, string iconBase64)
    {
        if (iconBase64.Length == 0 || !Uri.TryCreate(pageUrl, UriKind.Absolute, out var page)) return false;
        bool changed = false;
        foreach (var item in Bookmarks.Concat(Shortcuts))
        {
            if (item.Icon.Length > 0 || !Uri.TryCreate(item.Url, UriKind.Absolute, out var u)) continue;
            if (!string.Equals(u.Host, page.Host, StringComparison.OrdinalIgnoreCase)) continue;
            item.Icon = iconBase64;
            changed = true;
        }
        return changed;
    }
}

public sealed class HistoryEntry
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTime Time { get; set; }
}

/// <summary>Historique des pages visitées (jamais les onglets privés).
/// Il n'est écrit sur le disque que si les données ne sont pas effacées à la fermeture.</summary>
public sealed class History
{
    const int MaxEntries = 5000;
    public List<HistoryEntry> Entries { get; private set; } = new();

    public static History Load(bool fromDisk)
    {
        var h = new History();
        if (!fromDisk) return h;
        try
        {
            if (File.Exists(Paths.HistoryFile))
                h.Entries = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(Paths.HistoryFile)) ?? new();
        }
        catch { }
        return h;
    }

    public void Add(string url, string title)
    {
        // Une même page rechargée ou revisitée juste après ne crée pas une nouvelle ligne.
        if (Entries.Count > 0 && UserData.SameUrl(Entries[^1].Url, url) && DateTime.Now - Entries[^1].Time < TimeSpan.FromMinutes(30))
        {
            Entries[^1].Time = DateTime.Now;
            if (title.Length > 0) Entries[^1].Title = title;
            return;
        }
        Entries.Add(new HistoryEntry { Url = url, Title = title, Time = DateTime.Now });
        if (Entries.Count > MaxEntries) Entries.RemoveRange(0, Entries.Count - MaxEntries);
    }

    public void UpdateTitle(string url, string title)
    {
        if (title.Length == 0) return;
        for (int i = Entries.Count - 1; i >= Math.Max(0, Entries.Count - 20); i--)
            if (UserData.SameUrl(Entries[i].Url, url)) { Entries[i].Title = title; return; }
    }

    public void Clear() => Entries.Clear();

    public void Save(bool toDisk)
    {
        try
        {
            if (!toDisk)
            {
                if (File.Exists(Paths.HistoryFile)) File.Delete(Paths.HistoryFile);
                return;
            }
            Directory.CreateDirectory(Paths.AppData);
            File.WriteAllText(Paths.HistoryFile, JsonSerializer.Serialize(Entries));
        }
        catch { }
    }
}
