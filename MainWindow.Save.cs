using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Rempart;

/// <summary>Bouton « Copier / Enregistrer » : copie la page dans le presse-papier ou l'enregistre dans Documents.</summary>
public partial class MainWindow
{
    static string SaveFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Pages enregistrées");

    DispatcherTimer? _statusTimer;

    void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        SaveMenu.PlacementTarget = SaveButton;
        SaveMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        SaveMenu.IsOpen = true;
    }

    // ───────────── Presse-papier ─────────────

    async void CopyText_Click(object sender, RoutedEventArgs e)
    {
        if (!TryGetWebPage(out var core)) return;
        try
        {
            var text = await GetPageTextAsync(core, preferSelection: true);
            if (string.IsNullOrWhiteSpace(text)) { ShowStatus("Aucun texte à copier", error: true); return; }
            SetClipboard(text);
            ShowStatus($"✓ Texte copié ({text.Length:N0} caractères)");
        }
        catch (Exception ex) { ShowStatus("Échec de la copie : " + ex.Message, error: true); }
    }

    void CopyLink_Click(object sender, RoutedEventArgs e)
    {
        if (!TryGetWebPage(out var core)) return;
        try
        {
            SetClipboard(core.Source);
            ShowStatus("✓ Lien copié");
        }
        catch (Exception ex) { ShowStatus("Échec de la copie : " + ex.Message, error: true); }
    }

    // ───────────── Fichiers ─────────────

    async void SaveMhtml_Click(object sender, RoutedEventArgs e) => await SavePageAsync("mhtml");
    async void SavePdf_Click(object sender, RoutedEventArgs e) => await SavePageAsync("pdf");
    async void SaveText_Click(object sender, RoutedEventArgs e) => await SavePageAsync("txt");

    async Task SavePageAsync(string format)
    {
        if (!TryGetWebPage(out var core)) return;
        try
        {
            Directory.CreateDirectory(SaveFolder);
            var path = UniquePath(SaveFolder, SafeFileName(core.DocumentTitle, core.Source), format);
            ShowStatus("Enregistrement…", sticky: true);

            switch (format)
            {
                case "mhtml":
                    // Page complète (texte, images, styles) en un seul fichier, qui se rouvre dans le navigateur.
                    var json = await core.CallDevToolsProtocolMethodAsync("Page.captureSnapshot", "{\"format\":\"mhtml\"}");
                    using (var doc = JsonDocument.Parse(json))
                        await File.WriteAllTextAsync(path, doc.RootElement.GetProperty("data").GetString() ?? "");
                    break;
                case "pdf":
                    var settings = core.Environment.CreatePrintSettings();
                    settings.ShouldPrintBackgrounds = true;
                    if (!await core.PrintToPdfAsync(path, settings)) throw new IOException("le moteur n'a pas pu créer le PDF");
                    break;
                default:
                    var text = await GetPageTextAsync(core, preferSelection: false);
                    await File.WriteAllTextAsync(path, $"{core.DocumentTitle}\r\n{core.Source}\r\n\r\n{text}");
                    break;
            }
            ShowStatus($"✓ Enregistré : {Path.GetFileName(path)}");
            SaveStatusText.ToolTip = path;
        }
        catch (Exception ex) { ShowStatus("Échec de l'enregistrement : " + ex.Message, error: true); }
    }

    void OpenSaveFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(SaveFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SaveFolder}\"") { UseShellExecute = true });
    }

    // ───────────── Utilitaires ─────────────

    bool TryGetWebPage(out CoreWebView2 core)
    {
        core = _active?.Core!;
        if (core is not null && IsSavableUrl(core.Source)) return true;
        ShowStatus("Ouvrez d'abord une page web", error: true);
        return false;
    }

    static async Task<string> GetPageTextAsync(CoreWebView2 core, bool preferSelection)
    {
        var script = preferSelection
            ? "(String(window.getSelection()) || (document.body ? document.body.innerText : ''))"
            : "(document.body ? document.body.innerText : '')";
        var json = await core.ExecuteScriptAsync(script);
        return JsonSerializer.Deserialize<string>(json) ?? "";
    }

    static void SetClipboard(string text)
    {
        // Le presse-papier peut être brièvement occupé par une autre application : on réessaie.
        for (int attempt = 0; ; attempt++)
        {
            try { Clipboard.SetText(text); return; }
            catch (System.Runtime.InteropServices.COMException) when (attempt < 5) { Thread.Sleep(60); }
        }
    }

    static string SafeFileName(string title, string url)
    {
        var name = string.IsNullOrWhiteSpace(title) ? (Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "page") : title;
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > 80) name = name[..80].TrimEnd();
        return $"{name} - {DateTime.Now:yyyy-MM-dd HH'h'mm}";
    }

    static string UniquePath(string folder, string baseName, string ext)
    {
        var path = Path.Combine(folder, $"{baseName}.{ext}");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{baseName} ({i}).{ext}");
        return path;
    }

    void ShowStatus(string message, bool error = false, bool sticky = false)
    {
        SaveStatusText.Text = message;
        SaveStatusText.Foreground = (System.Windows.Media.Brush)FindResource(error ? "Danger" : "Accent");
        SaveStatusText.ToolTip = null;
        SaveStatusText.Visibility = Visibility.Visible;
        _statusTimer?.Stop();
        if (sticky) return;
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(error ? 5 : 4) };
        _statusTimer.Tick += (_, _) => { SaveStatusText.Visibility = Visibility.Collapsed; _statusTimer!.Stop(); };
        _statusTimer.Start();
    }
}
