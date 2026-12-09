using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Rempart;

// Traduction des pages anglaises en français (Google Traduction), proposée par un bouton dans la barre d'outils.
public partial class MainWindow
{
    static readonly Lazy<string?> TranslateScript = new(() =>
    {
        try { return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Scripts", "translate.js")); }
        catch { return null; }
    });

    const string DetectScript =
        "(() => [ (document.documentElement.lang || ''), (document.body ? document.body.innerText : '').slice(0, 4000) ])()";

    /// <summary>Appelé à la fin de chaque chargement de page.</summary>
    async Task OnPageLoadedForTranslationAsync(BrowserTab tab, bool success)
    {
        tab.TranslateGen++;
        tab.Translated = false;
        tab.IsEnglish = false;
        if (tab == _active) UpdateTranslateButton();

        var core = tab.Core;
        var src = core?.Source ?? "";
        if (core is null || !success || !_settings.OfferTranslation
            || !src.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            || src.StartsWith(InternalOrigin, StringComparison.OrdinalIgnoreCase)) return;

        int gen = tab.TranslateGen;
        try
        {
            await Task.Delay(400); // laisser le texte s'afficher
            if (gen != tab.TranslateGen) return;
            using var doc = JsonDocument.Parse(await core.ExecuteScriptAsync(DetectScript));
            if (gen != tab.TranslateGen) return;
            var lang = doc.RootElement[0].GetString() ?? "";
            var sample = doc.RootElement[1].GetString() ?? "";
            tab.IsEnglish = GoogleTranslator.LooksEnglish(lang, sample);
        }
        catch { return; }

        if (tab == _active) UpdateTranslateButton();

        // Site déjà traduit dans cet onglet : on continue de traduire automatiquement ses pages.
        if (tab.IsEnglish && tab.AutoTranslateHost is { } h && string.Equals(h, HostOf(src), StringComparison.OrdinalIgnoreCase))
            await TranslateTabAsync(tab);
    }

    async void Translate_Click(object sender, RoutedEventArgs e)
    {
        if (_active is not { Core: not null } tab) return;
        if (tab.Translated) await RestoreOriginalAsync(tab);
        else
        {
            tab.AutoTranslateHost = HostOf(tab.Core.Source ?? "");
            await TranslateTabAsync(tab);
        }
    }

    async Task RestoreOriginalAsync(BrowserTab tab)
    {
        tab.TranslateGen++;
        tab.Translated = false;
        tab.AutoTranslateHost = null;
        if (tab == _active) UpdateTranslateButton();
        try { await tab.Core!.ExecuteScriptAsync("window.__rempartTr && window.__rempartTr.restore()"); } catch { }
    }

    async Task TranslateTabAsync(BrowserTab tab)
    {
        var core = tab.Core;
        if (core is null || TranslateScript.Value is not { } script) return;
        int gen = ++tab.TranslateGen;
        tab.Translated = true;
        if (tab == _active) { UpdateTranslateButton(); ShowStatus("Traduction…", sticky: true); }

        try
        {
            await core.ExecuteScriptAsync(script);
            // Premier passage : toute la page.
            for (int round = 0; round < 40 && await TranslateRoundAsync(tab, gen) > 0; round++) { }
            if (gen != tab.TranslateGen) return;
            if (tab == _active) ShowStatus("Page traduite en français");

            // Ensuite, traduction au fil de l'eau du contenu qui apparaît (défilement, commentaires, etc.).
            while (gen == tab.TranslateGen && _tabs.Contains(tab))
            {
                await Task.Delay(1500);
                if (gen != tab.TranslateGen || tab.Core is null) break;
                if (tab != _active) continue;
                try
                {
                    await core.ExecuteScriptAsync(script); // ré-injecte si la page l'a perdu
                    for (int round = 0; round < 10 && await TranslateRoundAsync(tab, gen) > 0; round++) { }
                }
                catch { await Task.Delay(5000); } // incident passager : on réessaiera au tour suivant
            }
        }
        catch (Exception ex)
        {
            if (gen != tab.TranslateGen) return;
            tab.Translated = false;
            tab.AutoTranslateHost = null;
            if (tab == _active)
            {
                UpdateTranslateButton();
                ShowStatus("Traduction impossible : " + (ex is HttpRequestException or TaskCanceledException ? "Google Traduction ne répond pas" : ex.Message), error: true);
            }
        }
    }

    /// <summary>Traduit un lot de textes de la page ; rend le nombre de textes traités.</summary>
    async Task<int> TranslateRoundAsync(BrowserTab tab, int gen)
    {
        var core = tab.Core;
        if (core is null || gen != tab.TranslateGen) return 0;
        var raw = await core.ExecuteScriptAsync("window.__rempartTr ? window.__rempartTr.collect(300) : []");
        using var doc = JsonDocument.Parse(raw);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0) return 0;

        var ids = new List<int>();
        var texts = new List<string>();
        foreach (var pair in doc.RootElement.EnumerateArray())
        {
            ids.Add(pair[0].GetInt32());
            texts.Add(pair[1].GetString() ?? "");
        }

        var translated = await GoogleTranslator.TranslateAsync(texts);
        if (gen != tab.TranslateGen) return 0;

        var pairs = ids.Select((id, i) => new object[] { id, translated[i] }).ToArray();
        await core.ExecuteScriptAsync("window.__rempartTr && window.__rempartTr.apply(" + JsonSerializer.Serialize(pairs) + ")");
        return ids.Count;
    }

    void UpdateTranslateButton()
    {
        var tab = _active;
        bool show = tab is not null && (tab.Translated || tab.IsEnglish);
        TranslateButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        TranslateText.Text = tab!.Translated ? "Afficher l'original" : "Traduire en français";
        TranslateButton.ToolTip = tab.Translated
            ? "Revenir au texte original en anglais"
            : "Traduire cette page en français (le texte est envoyé à Google Traduction)";
    }
}
