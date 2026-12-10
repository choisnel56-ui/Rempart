using System.IO;
using System.Text.Json;

namespace Rempart;

/// <summary>Réglages enregistrés dans %LOCALAPPDATA%\Rempart\settings.json.</summary>
public sealed class Settings
{
    public bool HttpsOnly { get; set; } = true;
    public bool BlockTrackers { get; set; } = true;
    public bool SendGpc { get; set; } = true;
    public bool BlockYouTubeAds { get; set; } = true;
    public bool ClearDataOnExit { get; set; } = true;
    /// <summary>Retenir et préremplir les mots de passe (conservés même quand le reste est effacé).</summary>
    public bool RememberPasswords { get; set; } = false;
    /// <summary>Proposer de traduire en français les pages en anglais (Google Traduction, sur demande).</summary>
    public bool OfferTranslation { get; set; } = true;
    /// <summary>Certificats non reconnus acceptés malgré tout, "hôte:port" -> empreinte SHA-256 exacte.</summary>
    public Dictionary<string, string> PinnedCertificates { get; set; } = new();
    public bool SecureDns { get; set; } = true; // DNS chiffré via AdGuard DNS
    public string SearchUrl { get; set; } = "https://duckduckgo.com/?q=";
    /// <summary>Pages ouvertes automatiquement au lancement (vide = un nouvel onglet).</summary>
    public List<string> StartupPages { get; set; } = new();
    /// <summary>Chercher les mises à jour une fois par jour au plus.</summary>
    public bool CheckUpdates { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; } = DateTime.MinValue;

    static string FilePath => Path.Combine(Paths.AppData, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { /* fichier corrompu : on repart des valeurs par défaut */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Paths.AppData);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

public static class Paths
{
    public static string AppData { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rempart");

    public static string WebData => Path.Combine(AppData, "WebData");
    public static string BlocklistFile => Path.Combine(AppData, "blocklist.txt");
}
