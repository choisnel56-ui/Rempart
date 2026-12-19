using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Rempart;

/// <summary>Un onglet trouvé dans la session d'un autre navigateur.</summary>
public sealed record ImportedTab(string Url, string Title);

/// <summary>Les onglets ouverts dans un navigateur (un profil).</summary>
public sealed record TabSource(string Name, IReadOnlyList<ImportedTab> Tabs);

/// <summary>
/// Lit, en lecture seule et sans rien envoyer sur Internet, les onglets ouverts (ou ouverts à la dernière fermeture)
/// dans Google Chrome et Mozilla Firefox, à partir des fichiers de session qu'ils tiennent à jour sur le disque.
/// </summary>
public static class TabImport
{
    /// <summary>Toutes les sources trouvées sur ce PC qui contiennent au moins un onglet web.</summary>
    public static List<TabSource> FindAll()
    {
        var sources = new List<TabSource>();
        try { sources.AddRange(Chrome.Find()); } catch { }
        try { sources.AddRange(Firefox.Find()); } catch { }
        return sources.Where(s => s.Tabs.Count > 0).ToList();
    }

    /// <summary>
    /// Empreintes (hachées : les adresses ne sont pas conservées) des sites ouverts, par navigateur.
    /// Elles servent à ne reproposer l'import à l'ouverture que si de nouveaux sites sont apparus.
    /// </summary>
    public static HashSet<string> SiteKeys(IEnumerable<TabSource> sources)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in sources)
            foreach (var t in s.Tabs)
                if (Uri.TryCreate(t.Url, UriKind.Absolute, out var u))
                    keys.Add(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s.Name + "|" + u.Host.ToLowerInvariant())))[..12]);
        return keys;
    }

    /// <summary>
    /// Clé de comparaison d'une adresse, pour reconnaître un onglet déjà ouvert dans Rempart :
    /// sans le fragment (#…), sans « / » final, hôte en minuscules et sans « www. ».
    /// Les paramètres de langue et de suivi (hl, utm_…, fbclid…) sont ignorés, les autres gardés et triés
    /// (youtube.com/watch?v=… reste distinct d'une vidéo à l'autre). La page d'accueil d'un site (chemin « / »)
    /// est comparée sans aucun paramètre : facebook.com/?x=1 = facebook.com.
    /// </summary>
    public static string? SameTabKey(string? url)
    {
        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http")) return null;
        var host = u.Host.ToLowerInvariant();
        if (host.StartsWith("www.")) host = host[4..];
        var path = u.AbsolutePath.TrimEnd('/');
        var query = "";
        if (path.Length > 0 && u.Query.Length > 1)
        {
            var kept = u.Query[1..].Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Where(p => !IsNoiseParameter(p.Split('=')[0]))
                .Order(StringComparer.Ordinal).ToList();
            if (kept.Count > 0) query = "?" + string.Join("&", kept);
        }
        return host + (u.IsDefaultPort ? "" : ":" + u.Port) + path + query;
    }

    static readonly HashSet<string> NoiseParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "hl", "lang", "locale", "ref", "ref_src", "source", "feature", "si", "fbclid", "gclid", "dclid", "msclkid",
        "igshid", "mc_cid", "mc_eid", "_ga", "checkpoint_src", "should_open_composer", "wp_discovery_redirect",
    };

    static bool IsNoiseParameter(string name) =>
        NoiseParameters.Contains(name) || name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase);

    static bool IsWebUrl(string url) =>
        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    static List<ImportedTab> Clean(IEnumerable<ImportedTab> tabs)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return tabs.Where(t => IsWebUrl(t.Url) && seen.Add(t.Url))
                   .Select(t => t with { Title = string.IsNullOrWhiteSpace(t.Title) ? t.Url : t.Title.Trim() })
                   .ToList();
    }

    /// <summary>Lit un fichier même s'il est ouvert en écriture par son navigateur.</summary>
    static byte[] ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return ms.ToArray();
    }

    // ───────────────────────── Chrome ─────────────────────────

    public static class Chrome
    {
        static string UserData => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "User Data");

        public static IEnumerable<TabSource> Find()
        {
            if (!Directory.Exists(UserData)) yield break;
            var names = ProfileNames();
            var profiles = Directory.GetDirectories(UserData)
                .Where(d => Directory.Exists(Path.Combine(d, "Sessions")))
                .OrderBy(d => Path.GetFileName(d) == "Default" ? "" : Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
                .ToList();
            foreach (var dir in profiles)
            {
                var file = new DirectoryInfo(Path.Combine(dir, "Sessions")).GetFiles("Session_*")
                    .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (file is null) continue;
                List<ImportedTab> tabs;
                try { tabs = Clean(ReadSession(ReadShared(file.FullName))); } catch { continue; }
                var id = Path.GetFileName(dir);
                var name = profiles.Count > 1 && names.TryGetValue(id, out var n) ? $"Chrome ({n})" : "Chrome";
                yield return new TabSource(name, tabs);
            }
        }

        /// <summary>Noms des profils affichés par Chrome, lus dans « Local State ».</summary>
        static Dictionary<string, string> ProfileNames()
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var doc = JsonDocument.Parse(ReadShared(Path.Combine(UserData, "Local State")));
                foreach (var p in doc.RootElement.GetProperty("profile").GetProperty("info_cache").EnumerateObject())
                    if (p.Value.TryGetProperty("name", out var n) && n.GetString() is { Length: > 0 } s) names[p.Name] = s;
            }
            catch { }
            return names;
        }

        // Format « SNSS » : en-tête "SNSS" + version (int32), puis une suite de commandes
        // [taille uint16][identifiant uint8][données (taille − 1 octets)].
        const byte SetTabWindow = 0, SetTabIndexInWindow = 2, UpdateTabNavigation = 6,
                   SetSelectedNavigationIndex = 7, TabClosed = 16, WindowClosed = 17;

        public static List<ImportedTab> ReadSession(byte[] data)
        {
            if (data.Length < 8 || Encoding.ASCII.GetString(data, 0, 4) != "SNSS") return new();

            var navs = new Dictionary<int, SortedDictionary<int, ImportedTab>>();
            var selected = new Dictionary<int, int>();
            var window = new Dictionary<int, int>();
            var order = new Dictionary<int, int>();
            var closedTabs = new HashSet<int>();
            var closedWindows = new HashSet<int>();

            int pos = 8;
            while (pos + 2 <= data.Length)
            {
                int size = BitConverter.ToUInt16(data, pos);
                pos += 2;
                if (size == 0 || pos + size > data.Length) break;
                byte id = data[pos];
                var payload = new ReadOnlySpan<byte>(data, pos + 1, size - 1);
                pos += size;
                try
                {
                    switch (id)
                    {
                        case UpdateTabNavigation:
                            var nav = new PickleReader(payload);
                            int tab = nav.Int(), index = nav.Int();
                            string url = nav.String(), title = nav.String16();
                            if (!navs.TryGetValue(tab, out var list)) navs[tab] = list = new();
                            list[index] = new ImportedTab(url, title);
                            break;
                        case SetSelectedNavigationIndex when payload.Length >= 8:
                            selected[Int(payload, 0)] = Int(payload, 4);
                            break;
                        case SetTabWindow when payload.Length >= 8:
                            window[Int(payload, 4)] = Int(payload, 0);
                            break;
                        case SetTabIndexInWindow when payload.Length >= 8:
                            order[Int(payload, 0)] = Int(payload, 4);
                            break;
                        case TabClosed when payload.Length >= 4:
                            closedTabs.Add(Int(payload, 0));
                            break;
                        case WindowClosed when payload.Length >= 4:
                            closedWindows.Add(Int(payload, 0));
                            break;
                    }
                }
                catch { /* commande illisible : on passe à la suivante */ }
            }

            return navs
                .Where(kv => !closedTabs.Contains(kv.Key)
                             && !(window.TryGetValue(kv.Key, out var w) && closedWindows.Contains(w)))
                .OrderBy(kv => window.GetValueOrDefault(kv.Key))
                .ThenBy(kv => order.GetValueOrDefault(kv.Key, int.MaxValue))
                .Select(kv => selected.TryGetValue(kv.Key, out var s) && kv.Value.TryGetValue(s, out var cur)
                    ? cur
                    : kv.Value.Values.Last())
                .ToList();
        }

        static int Int(ReadOnlySpan<byte> s, int at) => BitConverter.ToInt32(s.Slice(at, 4));

        /// <summary>Lecture d'un « Pickle » Chromium : taille (uint32) puis champs alignés sur 4 octets.</summary>
        ref struct PickleReader
        {
            readonly ReadOnlySpan<byte> _s;
            int _p;

            public PickleReader(ReadOnlySpan<byte> s) { _s = s; _p = 4; }

            public int Int() { var v = BitConverter.ToInt32(_s.Slice(_p, 4)); _p += 4; return v; }

            public string String()
            {
                int len = Int();
                var v = Encoding.UTF8.GetString(_s.Slice(_p, len));
                _p += Align(len);
                return v;
            }

            public string String16()
            {
                int bytes = Int() * 2;
                var v = Encoding.Unicode.GetString(_s.Slice(_p, bytes));
                _p += Align(bytes);
                return v;
            }

            static int Align(int n) => (n + 3) & ~3;
        }
    }

    // ───────────────────────── Firefox ─────────────────────────

    public static class Firefox
    {
        static string ProfilesDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mozilla", "Firefox", "Profiles");

        public static IEnumerable<TabSource> Find()
        {
            if (!Directory.Exists(ProfilesDir)) yield break;
            // Pendant que Firefox tourne, l'état à jour est dans recovery.jsonlz4 ;
            // à la fermeture, Firefox écrit sessionstore.jsonlz4. On prend le plus récent.
            var candidates = Directory.GetDirectories(ProfilesDir)
                .Select(dir => new[]
                    {
                        Path.Combine(dir, "sessionstore-backups", "recovery.jsonlz4"),
                        Path.Combine(dir, "sessionstore.jsonlz4"),
                    }
                    .Where(File.Exists).Select(f => new FileInfo(f))
                    .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault())
                .Where(f => f is not null)
                .OrderByDescending(f => f!.LastWriteTimeUtc)
                .ToList();

            foreach (var file in candidates)
            {
                List<ImportedTab> tabs;
                try { tabs = Clean(ReadSession(ReadShared(file!.FullName))); } catch { continue; }
                if (tabs.Count == 0) continue;
                yield return new TabSource("Firefox", tabs);
                yield break; // un seul profil : celui utilisé le plus récemment
            }
        }

        public static List<ImportedTab> ReadSession(byte[] data)
        {
            using var doc = JsonDocument.Parse(MozLz4.Decompress(data));
            var tabs = new List<ImportedTab>();
            if (!doc.RootElement.TryGetProperty("windows", out var windows)) return tabs;
            foreach (var win in windows.EnumerateArray())
            {
                if (!win.TryGetProperty("tabs", out var winTabs)) continue;
                foreach (var tab in winTabs.EnumerateArray())
                {
                    if (!tab.TryGetProperty("entries", out var entries) || entries.GetArrayLength() == 0) continue;
                    int index = tab.TryGetProperty("index", out var i) && i.TryGetInt32(out var n) ? n : entries.GetArrayLength();
                    var entry = entries[Math.Clamp(index - 1, 0, entries.GetArrayLength() - 1)];
                    var url = entry.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
                    var title = entry.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                    tabs.Add(new ImportedTab(url, title));
                }
            }
            return tabs;
        }
    }

    /// <summary>Format « mozLz40 » de Firefox : en-tête de 8 octets, taille décompressée (uint32), puis un bloc LZ4.</summary>
    public static class MozLz4
    {
        static readonly byte[] Magic = "mozLz40\0"u8.ToArray();

        public static byte[] Decompress(byte[] src)
        {
            if (src.Length < 12 || !src.AsSpan(0, 8).SequenceEqual(Magic)) throw new InvalidDataException("Pas un fichier mozLz4");
            int outLen = BitConverter.ToInt32(src, 8);
            if (outLen < 0 || outLen > 512 * 1024 * 1024) throw new InvalidDataException("Taille invalide");
            var dst = new byte[outLen];
            int ip = 12, op = 0;
            while (ip < src.Length)
            {
                int token = src[ip++];
                int lit = token >> 4;
                if (lit == 15) { int b; do { b = src[ip++]; lit += b; } while (b == 255); }
                Buffer.BlockCopy(src, ip, dst, op, lit);
                ip += lit; op += lit;
                if (ip >= src.Length) break; // la dernière séquence ne contient que des littéraux

                int offset = src[ip] | (src[ip + 1] << 8);
                ip += 2;
                if (offset == 0 || offset > op) throw new InvalidDataException("Bloc LZ4 invalide");
                int len = token & 15;
                if (len == 15) { int b; do { b = src[ip++]; len += b; } while (b == 255); }
                len += 4;
                for (int k = 0; k < len; k++, op++) dst[op] = dst[op - offset]; // copie octet par octet : chevauchement permis
            }
            return op == outLen ? dst : dst[..op];
        }
    }
}
