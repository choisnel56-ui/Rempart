using System.IO;
using System.Net.Http;

namespace Rempart;

/// <summary>
/// Liste de domaines de traqueurs et de publicités. Une liste intégrée sert de base ;
/// une liste complète (format « hosts », ~150 000 domaines) peut être téléchargée depuis le menu.
/// </summary>
public static class Blocklist
{
    const string RemoteUrl = "https://raw.githubusercontent.com/StevenBlack/hosts/master/hosts";

    static readonly string[] BuiltIn =
    {
        // Publicité
        "doubleclick.net", "googlesyndication.com", "googleadservices.com", "googletagservices.com",
        "adservice.google.com", "amazon-adsystem.com", "adnxs.com", "adsrvr.org", "rubiconproject.com",
        "pubmatic.com", "openx.net", "casalemedia.com", "criteo.com", "criteo.net", "taboola.com",
        "outbrain.com", "smartadserver.com", "teads.tv", "adform.net", "media.net", "bidswitch.net",
        "yieldmo.com", "advertising.com", "2mdn.net", "moatads.com", "adsafeprotected.com",
        "doubleverify.com", "ads-twitter.com", "ads.linkedin.com", "ads.tiktok.com",
        // Mesure d'audience et pistage
        "google-analytics.com", "googletagmanager.com", "analytics.google.com", "scorecardresearch.com",
        "quantserve.com", "hotjar.com", "hotjar.io", "mouseflow.com", "crazyegg.com", "clarity.ms",
        "bat.bing.com", "mc.yandex.ru", "analytics.tiktok.com", "connect.facebook.net", "pixel.facebook.com",
        "api.segment.io", "cdn.segment.com", "api.amplitude.com", "cdn.amplitude.com", "api-js.mixpanel.com",
        "cdn.mxpnl.com", "rs.fullstory.com", "edge.fullstory.com", "bam.nr-data.net", "js-agent.newrelic.com",
        "demdex.net", "omtrdc.net", "everesttech.net", "bluekai.com", "krxd.net", "rlcdn.com",
        "chartbeat.com", "chartbeat.net", "xiti.com", "ati-host.net", "smartocto.com",
    };

    static HashSet<string> _domains = new(BuiltIn, StringComparer.OrdinalIgnoreCase);

    public static int Count => _domains.Count;

    /// <summary>Charge la liste téléchargée si elle existe (en plus de la liste intégrée).</summary>
    public static void Load()
    {
        try
        {
            if (File.Exists(Paths.BlocklistFile))
                _domains = Parse(File.ReadAllLines(Paths.BlocklistFile));
        }
        catch { }
    }

    /// <summary>Vrai si l'hôte ou l'un de ses domaines parents est dans la liste.</summary>
    public static bool IsBlocked(string host)
    {
        var set = _domains;
        var h = host.AsSpan().TrimEnd('.');
        while (true)
        {
            if (set.Contains(h.ToString())) return true;
            int dot = h.IndexOf('.');
            if (dot < 0) return false;
            h = h[(dot + 1)..];
            if (h.IndexOf('.') < 0) return false; // ne jamais bloquer un domaine de premier niveau seul
        }
    }

    /// <summary>Télécharge la liste complète, l'enregistre et la charge. Renvoie le nombre de domaines.</summary>
    public static async Task<int> DownloadAsync()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Rempart/1.0");
        var text = await http.GetStringAsync(RemoteUrl);
        var lines = text.Split('\n');
        var parsed = Parse(lines);
        if (parsed.Count < 1000) throw new InvalidDataException("La liste reçue semble incomplète.");
        Directory.CreateDirectory(Paths.AppData);
        await File.WriteAllTextAsync(Paths.BlocklistFile, text);
        _domains = parsed;
        return parsed.Count;
    }

    /// <summary>Accepte le format hosts (« 0.0.0.0 domaine ») ou un domaine par ligne.</summary>
    static HashSet<string> Parse(IEnumerable<string> lines)
    {
        var set = new HashSet<string>(BuiltIn, StringComparer.OrdinalIgnoreCase);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            int hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash].Trim();
            if (line.Length == 0) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var domain = parts.Length >= 2 ? parts[1] : parts[0];
            if (domain is "localhost" or "localhost.localdomain" or "local" or "broadcasthost" or "0.0.0.0"
                || !domain.Contains('.') || domain.StartsWith("ip6-"))
                continue;
            set.Add(domain.TrimEnd('.'));
        }
        return set;
    }
}
