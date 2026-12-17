using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Rempart;

/// <summary>Thèmes clair et sombre, couleur d'accent. Les couleurs sont des ressources de l'application
/// (utilisées en DynamicResource), remplacées à chaud quand l'utilisateur change de thème.</summary>
public static class Theme
{
    public static readonly (string Name, string Hex)[] Accents =
    {
        ("Vert", "#4CC38A"), ("Bleu", "#4C9AFF"), ("Cyan", "#2FB8C9"), ("Violet", "#A98BFF"),
        ("Rose", "#F06BA8"), ("Rouge", "#F0645A"), ("Orange", "#F5A623"),
    };

    static readonly Dictionary<string, string> Dark = new()
    {
        ["BgDark"] = "#1E1F24", ["BgBar"] = "#2A2C33", ["BgInput"] = "#18191D",
        ["Fg"] = "#E8E9ED", ["FgDim"] = "#9A9CA5", ["Danger"] = "#F0645A", ["PrivateAccent"] = "#A98BFF",
        ["MenuBg"] = "#2A2C33", ["MenuBorder"] = "#3A3D46", ["MenuHover"] = "#3A3D46",
        ["Hover"] = "#3A3D46", ["Pressed"] = "#474B56", ["Disabled"] = "#55575F", ["MenuDisabled"] = "#6A6C74",
        ["TabActivePrivate"] = "#3B305E", ["TabInactivePrivate"] = "#29243D",
    };

    static readonly Dictionary<string, string> Light = new()
    {
        ["BgDark"] = "#E9EBEF", ["BgBar"] = "#FFFFFF", ["BgInput"] = "#F0F1F4",
        ["Fg"] = "#1F2128", ["FgDim"] = "#5F636E", ["Danger"] = "#C93A33", ["PrivateAccent"] = "#7A5AF0",
        ["MenuBg"] = "#FFFFFF", ["MenuBorder"] = "#D6D9DF", ["MenuHover"] = "#E8EAEE",
        ["Hover"] = "#E2E4E9", ["Pressed"] = "#D3D6DC", ["Disabled"] = "#A8ABB2", ["MenuDisabled"] = "#9A9DA5",
        ["TabActivePrivate"] = "#E4DCFF", ["TabInactivePrivate"] = "#EFEAFF",
    };

    public static bool IsDark { get; private set; } = true;
    public static string AccentHex { get; private set; } = "#4CC38A";
    public static IReadOnlyDictionary<string, string> Colors => IsDark ? Dark : Light;

    /// <summary>Vrai si Windows est réglé en mode sombre pour les applications.</summary>
    public static bool SystemIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not int v || v == 0;
        }
        catch { return true; }
    }

    public static bool ResolveDark(string setting) => setting switch
    {
        "light" => false,
        "system" => SystemIsDark(),
        _ => true,
    };

    public static void Apply(Settings settings)
    {
        IsDark = ResolveDark(settings.Theme);
        AccentHex = NormalizeHex(settings.Accent) ?? "#4CC38A";
        var res = Application.Current.Resources;
        foreach (var (key, hex) in Colors) res[key] = Brush(hex);
        res["Accent"] = Brush(AccentHex);
        res["OnAccent"] = Brush(IsLight(AccentHex) ? "#10241A" : "#FFFFFF");
        res["Selection"] = Brush(AccentHex);
    }

    public static Color ToColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static System.Drawing.Color PageBackground()
    {
        var c = ToColor(Colors["BgDark"]);
        return System.Drawing.Color.FromArgb(255, c.R, c.G, c.B);
    }

    /// <summary>Feuille de style servie aux pages internes (Nouvel onglet, Paramètres, Historique).</summary>
    public static string Css()
    {
        var c = Colors;
        return $$"""
            :root {
              color-scheme: {{(IsDark ? "dark" : "light")}};
              --bg: {{c["BgDark"]}}; --bar: {{c["BgBar"]}}; --input: {{c["BgInput"]}};
              --fg: {{c["Fg"]}}; --dim: {{c["FgDim"]}}; --danger: {{c["Danger"]}};
              --border: {{c["MenuBorder"]}}; --hover: {{c["Hover"]}};
              --accent: {{AccentHex}}; --on-accent: {{(IsLight(AccentHex) ? "#10241A" : "#FFFFFF")}};
              --glow: {{AccentHex}}{{(IsDark ? "22" : "18")}};
            }
            """;
    }

    /// <summary>Barre de titre Windows sombre ou claire, assortie au thème.</summary>
    public static void ApplyTitleBar(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = IsDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
            // Redessine le cadre tout de suite (sinon le changement n'apparaît qu'au prochain redimensionnement).
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020); // NOSIZE|NOMOVE|NOZORDER|NOACTIVATE|FRAMECHANGED
        }
        catch { }
    }

    public static string? NormalizeHex(string? hex)
    {
        if (hex is null) return null;
        hex = hex.Trim();
        if (hex.Length == 7 && hex[0] == '#' && hex[1..].All(Uri.IsHexDigit)) return hex.ToUpperInvariant();
        return null;
    }

    static bool IsLight(string hex)
    {
        var c = ToColor(hex);
        return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 150;
    }

    static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush(ToColor(hex));
        b.Freeze();
        return b;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
