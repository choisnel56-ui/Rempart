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
    /// <summary>La question « Retenir les mots de passe ? » a déjà été posée (une seule fois, au premier lancement).</summary>
    public bool PasswordQuestionAsked { get; set; } = false;
    /// <summary>Proposer de traduire en français les pages en anglais (Google Traduction, sur demande).</summary>
    public bool OfferTranslation { get; set; } = true;
    /// <summary>Certificats non reconnus acceptés malgré tout, "hôte:port" -> empreinte SHA-256 exacte.</summary>
    public Dictionary<string, string> PinnedCertificates { get; set; } = new();
    public bool SecureDns { get; set; } = true; // DNS chiffré via AdGuard DNS
    public string SearchUrl { get; set; } = "https://duckduckgo.com/?q=";
    /// <summary>Pages ouvertes automatiquement au lancement (vide = un nouvel onglet).</summary>
    public List<string> StartupPages { get; set; } = new();
    /// <summary>L'import des onglets de Chrome/Firefox a déjà été proposé au premier lancement après l'installation.</summary>
    public bool TabImportFirstRunDone { get; set; } = false;
    /// <summary>Reproposer l'import à chaque ouverture, quand de nouveaux sites sont ouverts (désactivé par défaut).</summary>
    public bool OfferTabImportEveryStartup { get; set; } = false;
    /// <summary>Empreintes hachées des sites déjà proposés à l'import, pour ne reproposer que s'il y en a de nouveaux.</summary>
    public List<string> TabImportSeenSites { get; set; } = new();
    /// <summary>Chercher les mises à jour une fois par jour au plus.</summary>
    public bool CheckUpdates { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; } = DateTime.MinValue;

    // ── Apparence ──
    /// <summary>"dark", "light" ou "system" (suivre Windows).</summary>
    public string Theme { get; set; } = "dark";
    /// <summary>Couleur d'accent, au format #RRGGBB.</summary>
    public string Accent { get; set; } = "#4CC38A";
    /// <summary>Zoom appliqué par défaut aux pages, en pour cent.</summary>
    public int DefaultZoom { get; set; } = 100;
    public bool ShowHomeButton { get; set; } = true;
    public bool ShowSaveButton { get; set; } = true;
    public bool ShowBookmarksBar { get; set; } = true;
    public bool ShowShortcuts { get; set; } = true;

    // ── Historique et zoom par site ──
    /// <summary>Garder l'historique des pages visitées (jamais pour les onglets privés).</summary>
    public bool KeepHistory { get; set; } = true;
    /// <summary>Zoom retenu pour chaque site (hôte -> pour cent). Effacé avec les données de navigation.</summary>
    public Dictionary<string, int> SiteZoom { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // ── Exceptions par site ──
    /// <summary>Sites (et leurs sous-domaines) où le blocage des traqueurs et publicités est désactivé.</summary>
    public List<string> BlockingExceptions { get; set; } = new();
    /// <summary>Sites autorisés en HTTP non chiffré malgré le mode HTTPS uniquement.</summary>
    public List<string> HttpExceptions { get; set; } = new();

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
    /// <summary>Dossier des données. La variable REMPART_DATA_DIR permet d'en utiliser un autre (tests, développement).</summary>
    public static string AppData { get; } =
        Environment.GetEnvironmentVariable("REMPART_DATA_DIR") is { Length: > 0 } dir
            ? Path.GetFullPath(dir)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rempart");

    public static string WebData => Path.Combine(AppData, "WebData");
    public static string BlocklistFile => Path.Combine(AppData, "blocklist.txt");
    public static string UserDataFile => Path.Combine(AppData, "favoris.json");
    public static string HistoryFile => Path.Combine(AppData, "historique.json");
}
