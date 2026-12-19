using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Rempart;

/// <summary>Un onglet : sa vue web, son en-tête dans la barre d'onglets et son état de sécurité.</summary>
public sealed class BrowserTab
{
    static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public WebView2 View { get; }
    public bool IsPrivate { get; }
    public Border Header { get; }
    public Button CloseButton { get; }
    public CoreWebView2? Core => View.CoreWebView2;

    // État de sécurité de la navigation en cours
    public int BlockedCount { get; set; }
    /// <summary>Domaines bloqués sur la page en cours, avec le nombre de requêtes refusées.</summary>
    public Dictionary<string, int> BlockedHosts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool IsActive { get; private set; }
    /// <summary>Icône de la page en cours (PNG), pour les favoris et raccourcis.</summary>
    public byte[]? FaviconPng { get; set; }
    /// <summary>Zoom à appliquer quand la page change de site.</summary>
    public string? ZoomHost { get; set; }
    public string? CurrentNavUri { get; set; }
    public string? OriginalHttpUrl { get; set; }
    public string? PendingUpgradeUrl { get; set; }
    public ulong? PendingUpgradeNavId { get; set; }
    // Traduction
    public bool IsEnglish { get; set; }
    public bool Translated { get; set; }
    public int TranslateGen { get; set; }
    public string? AutoTranslateHost { get; set; }

    readonly TextBlock _title;
    readonly Image _favicon;
    readonly TextBlock _fallbackIcon;
    readonly Grid _iconHost;

    /// <summary>Largeur d'un onglet quand il y a de la place, et la plus petite : juste l'icône.</summary>
    public const double MaxHeaderWidth = 220, MinHeaderWidth = 30;
    double _width = MaxHeaderWidth;

    public BrowserTab(bool isPrivate, Style iconButtonStyle)
    {
        IsPrivate = isPrivate;
        View = new WebView2
        {
            DefaultBackgroundColor = Theme.PageBackground(),
            Visibility = Visibility.Collapsed,
        };

        _favicon = new Image { Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0), Visibility = Visibility.Collapsed };
        _fallbackIcon = new TextBlock
        {
            Text = isPrivate ? "" : "",
            FontFamily = IconFont,
            FontSize = 13,

            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _title = new TextBlock
        {
            Text = isPrivate ? "Onglet privé" : "Nouvel onglet",
            FontSize = 12.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        CloseButton = new Button
        {
            Content = "",
            Style = iconButtonStyle,
            Width = 22,
            Height = 22,
            FontSize = 10,
            Margin = new Thickness(6, 0, 0, 0),
            ToolTip = "Fermer (Ctrl+W)",
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _iconHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
        _iconHost.Children.Add(_fallbackIcon);
        _iconHost.Children.Add(_favicon);
        grid.Children.Add(_iconHost);
        Grid.SetColumn(_title, 1);
        grid.Children.Add(_title);
        Grid.SetColumn(CloseButton, 2);
        grid.Children.Add(CloseButton);

        Header = new Border
        {
            Child = grid,
            Width = MaxHeaderWidth,
            Height = 34,
            CornerRadius = new CornerRadius(8, 8, 0, 0),
            Padding = new Thickness(10, 0, 4, 0),
            Margin = new Thickness(0, 0, 2, 0),
            Cursor = Cursors.Hand,
        };
        _fallbackIcon.SetResourceReference(TextBlock.ForegroundProperty, isPrivate ? "PrivateAccent" : "FgDim");
        _title.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        SetActive(false);
    }

    public void SetTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) title = IsPrivate ? "Onglet privé" : "Nouvel onglet";
        _title.Text = title;
        Header.ToolTip = title;
    }

    public string Title => _title.Text;

    public void SetFavicon(ImageSource? image)
    {
        _favicon.Source = image;
        _favicon.Visibility = image is null ? Visibility.Collapsed : Visibility.Visible;
        _fallbackIcon.Visibility = image is null ? Visibility.Visible : Visibility.Collapsed;
    }

    public void SetActive(bool active)
    {
        IsActive = active;
        if (active) Header.SetResourceReference(Border.BackgroundProperty, IsPrivate ? "TabActivePrivate" : "BgBar");
        else if (IsPrivate) Header.SetResourceReference(Border.BackgroundProperty, "TabInactivePrivate");
        else Header.Background = Brushes.Transparent;
        View.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        ApplyWidth();
    }

    /// <summary>Largeur de l'en-tête, calculée pour que tous les onglets tiennent dans la barre.</summary>
    public void SetWidth(double width)
    {
        if (width == _width) return;
        _width = width;
        ApplyWidth();
    }

    // Plus l'onglet est étroit, moins il montre : d'abord le bouton fermer des onglets inactifs
    // disparaît, puis le titre ; tout petit, l'onglet actif ne garde que son bouton fermer.
    void ApplyWidth()
    {
        double w = _width;
        Header.Width = w;
        bool showClose = IsActive ? w >= 40 : w >= 96;
        bool showTitle = w >= (showClose ? 100 : 64); // un titre de quelques lettres ne sert à rien
        bool showIcon = !(showClose && !showTitle && w < 52);
        _title.Visibility = showTitle ? Visibility.Visible : Visibility.Collapsed;
        CloseButton.Visibility = showClose ? Visibility.Visible : Visibility.Collapsed;
        _iconHost.Visibility = showIcon ? Visibility.Visible : Visibility.Collapsed;

        var iconGap = new Thickness(0, 0, showTitle ? 8 : 0, 0);
        _favicon.Margin = iconGap;
        _fallbackIcon.Margin = iconGap;
        CloseButton.Margin = new Thickness(showTitle ? 6 : 0, 0, 0, 0);

        if (showTitle) Header.Padding = new Thickness(10, 0, 4, 0);
        else
        {
            // Sans titre : on centre ce qui reste.
            double content = (showIcon ? 16 : 0) + (showClose ? CloseButton.Width : 0);
            double left = Math.Max(2, Math.Floor((w - content) / 2));
            Header.Padding = new Thickness(left, 0, 0, 0);
        }
    }

    /// <summary>Après un changement de thème : fond affiché pendant le chargement des pages.</summary>
    public void ApplyTheme() => View.DefaultBackgroundColor = Theme.PageBackground();

    public static ImageSource? DecodePng(byte[] bytes)
    {
        if (bytes.Length == 0) return null;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = new System.IO.MemoryStream(bytes);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }
}
