using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Rempart;

/// <summary>
/// Traduction vers le français par Google Traduction (le texte traduit est envoyé à Google).
/// Les requêtes passent par le relais DNS chiffré de Rempart quand il est actif.
/// </summary>
static class GoogleTranslator
{
    const string Endpoint = "https://translate.googleapis.com/translate_a/t?client=gtx&sl=auto&tl=fr&format=html";
    const int MaxChars = 4000, MaxItems = 100;

    static HttpClient? _http;
    static readonly Dictionary<string, string> Cache = new();

    public static void Init(int? proxyPort)
    {
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All };
        if (proxyPort is int p)
        {
            handler.Proxy = new WebProxy($"http://127.0.0.1:{p}");
            handler.UseProxy = true;
        }
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
    }

    /// <summary>Traduit une liste de textes ; le résultat a la même longueur (original conservé en cas d'échec partiel).</summary>
    public static async Task<string[]> TranslateAsync(IReadOnlyList<string> texts)
    {
        _http ??= new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var result = new string[texts.Count];
        var todo = new List<int>();
        for (int i = 0; i < texts.Count; i++)
        {
            lock (Cache)
                if (Cache.TryGetValue(texts[i], out var hit)) { result[i] = hit; continue; }
            todo.Add(i);
        }

        int start = 0;
        while (start < todo.Count)
        {
            var batch = new List<int>();
            int chars = 0;
            while (start < todo.Count && batch.Count < MaxItems)
            {
                int len = texts[todo[start]].Length;
                if (batch.Count > 0 && chars + len > MaxChars) break;
                batch.Add(todo[start++]);
                chars += len;
            }

            var body = string.Join("&", batch.Select(i => "q=" + Uri.EscapeDataString(texts[i])));
            string json;
            try { json = await PostAsync(body); }
            catch { await Task.Delay(1200); json = await PostAsync(body); } // une seconde chance (limite de débit, réseau)
            using var doc = JsonDocument.Parse(json);

            var root = doc.RootElement;
            for (int k = 0; k < batch.Count; k++)
            {
                string? tr = null;
                if (root.ValueKind == JsonValueKind.Array && k < root.GetArrayLength())
                {
                    var el = root[k];
                    tr = el.ValueKind switch
                    {
                        JsonValueKind.String => el.GetString(),
                        JsonValueKind.Array when el.GetArrayLength() > 0 && el[0].ValueKind == JsonValueKind.String => el[0].GetString(),
                        _ => null,
                    };
                }
                else if (root.ValueKind == JsonValueKind.String && batch.Count == 1) tr = root.GetString();

                var i = batch[k];
                result[i] = tr ?? texts[i];
                if (tr is not null) lock (Cache) { if (Cache.Count > 20000) Cache.Clear(); Cache[texts[i]] = tr; }
            }
        }
        return result;
    }

    static async Task<string> PostAsync(string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded");
        using var resp = await _http!.PostAsync(Endpoint, content);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync();
    }

    static readonly HashSet<string> EnWords = new(StringComparer.OrdinalIgnoreCase)
    { "the", "and", "of", "to", "is", "in", "that", "for", "with", "on", "are", "this", "you", "it", "was", "be",
      "as", "your", "have", "from", "by", "not", "or", "can", "will", "what", "how", "all", "more", "about" };
    static readonly HashSet<string> FrWords = new(StringComparer.OrdinalIgnoreCase)
    { "le", "la", "les", "et", "des", "du", "est", "une", "pour", "dans", "que", "qui", "sur", "pas", "vous",
      "avec", "au", "ce", "sont", "par", "plus", "nous", "aux", "mais", "ou", "votre", "cette", "être" };

    /// <summary>La page est-elle en anglais ? (attribut lang + mots courants du texte visible)</summary>
    public static bool LooksEnglish(string lang, string sample)
    {
        lang = lang.Trim().ToLowerInvariant();
        if (lang.StartsWith("fr")) return false;
        int en = 0, fr = 0;
        foreach (var w in sample.Split(new[] { ' ', '\n', '\r', '\t', ',', '.', ';', ':', '!', '?', '(', ')', '"', '\'' },
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (EnWords.Contains(w)) en++;
            else if (FrWords.Contains(w)) fr++;
        }
        if (lang.StartsWith("en")) return en >= fr || en >= 10 && en > fr / 2;
        return en >= 15 && en > 2 * fr;
    }
}
