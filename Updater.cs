using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Rempart;

/// <summary>Nouvelle version de Rempart publiée sur GitHub.</summary>
public sealed record AppRelease(Version Version, string Tag, string AssetName, string AssetUrl, string Sha256, long Size);

public enum ReleaseCheck { UpToDate, NewVersion, Unavailable }

/// <summary>
/// Mises à jour : nouvelle version de Rempart (page « Releases » du dépôt GitHub),
/// liste de blocage de plus d'une semaine. Le moteur WebView2 est mis à jour par Windows ;
/// Rempart signale seulement qu'il faut redémarrer pour l'utiliser.
/// </summary>
public static class Updater
{
    const string Repo = "choisnel56-ui/Rempart";
    const long MaxInstallerSize = 400L * 1024 * 1024;
    static readonly TimeSpan BlocklistMaxAge = TimeSpan.FromDays(7);
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    static HttpClient? _http;

    /// <summary>Les requêtes passent par le relais DNS chiffré quand il est actif.</summary>
    public static void Init(int? proxyPort)
    {
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All };
        if (proxyPort is int p)
        {
            handler.Proxy = new WebProxy($"http://127.0.0.1:{p}");
            handler.UseProxy = true;
        }
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Rempart");
    }

    static HttpClient Http => _http ??= new HttpClient { Timeout = TimeSpan.FromMinutes(10) };

    public static Version CurrentVersion => Normalize(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0));

    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    public static bool BlocklistStale()
    {
        try
        {
            return !File.Exists(Paths.BlocklistFile)
                || DateTime.UtcNow - File.GetLastWriteTimeUtc(Paths.BlocklistFile) > BlocklistMaxAge;
        }
        catch { return true; }
    }

    /// <summary>
    /// Cherche une version plus récente sur GitHub. « Unavailable » si le dépôt n'est pas public,
    /// s'il n'y a pas de connexion, ou si la version publiée n'a pas d'empreinte SHA-256 vérifiable.
    /// </summary>
    public static async Task<(ReleaseCheck, AppRelease?)> CheckAppAsync()
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases/latest");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return (ReleaseCheck.Unavailable, null);

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) return (ReleaseCheck.Unavailable, null);
            version = Normalize(version);
            if (version <= CurrentVersion) return (ReleaseCheck.UpToDate, null);

            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                if (!name.StartsWith("Rempart-Installation-", StringComparison.OrdinalIgnoreCase)
                    || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                // GitHub calcule l'empreinte de chaque fichier publié : sans elle, pas de mise à jour.
                var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
                if (!digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return (ReleaseCheck.Unavailable, null);
                var url = asset.GetProperty("browser_download_url").GetString() ?? "";
                if (!url.StartsWith("https://github.com/" + Repo + "/", StringComparison.OrdinalIgnoreCase))
                    return (ReleaseCheck.Unavailable, null);
                return (ReleaseCheck.NewVersion, new AppRelease(version, tag, name, url,
                    digest["sha256:".Length..].ToLowerInvariant(), asset.GetProperty("size").GetInt64()));
            }
            return (ReleaseCheck.Unavailable, null);
        }
        catch { return (ReleaseCheck.Unavailable, null); }
    }

    /// <summary>Télécharge l'installateur et vérifie son empreinte. Renvoie son chemin.</summary>
    public static async Task<string> DownloadAsync(AppRelease release, IProgress<int>? progress)
    {
        if (release.Size > MaxInstallerSize) throw new InvalidDataException("Le fichier annoncé est anormalement gros.");
        var dir = Path.Combine(Path.GetTempPath(), "Rempart-mise-a-jour");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, Path.GetFileName(release.AssetName));

        using var resp = await Http.GetAsync(release.AssetUrl, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var input = await resp.Content.ReadAsStreamAsync())
        await using (var output = File.Create(path))
        {
            var buffer = new byte[256 * 1024];
            long done = 0;
            int n;
            while ((n = await input.ReadAsync(buffer)) > 0)
            {
                done += n;
                if (done > MaxInstallerSize) throw new InvalidDataException("Le fichier reçu est anormalement gros.");
                sha.AppendData(buffer, 0, n);
                await output.WriteAsync(buffer.AsMemory(0, n));
                if (release.Size > 0) progress?.Report((int)(100 * done / release.Size));
            }
        }
        var actual = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
        if (actual != release.Sha256)
        {
            try { File.Delete(path); } catch { }
            throw new InvalidDataException("Le fichier reçu ne correspond pas à la version publiée (empreinte différente) : il a été supprimé.");
        }
        return path;
    }

    /// <summary>Lance l'installateur en mode silencieux ; il rouvre Rempart à la fin.</summary>
    public static void RunInstaller(string path) =>
        Process.Start(new ProcessStartInfo(path, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RELANCER")
        {
            UseShellExecute = true,
        });

    /// <summary>Rouvre Rempart deux secondes après sa fermeture (le temps que le moteur s'arrête).</summary>
    public static void RelaunchAfterExit()
    {
        var exe = Environment.ProcessPath;
        if (exe is null) return;
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 3 127.0.0.1 >nul & start \"\" \"{exe}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        });
    }
}
