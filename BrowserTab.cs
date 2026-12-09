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
    static readonly Brush Fg = Frozen(0xE8, 0xE9, 0xED);
    static readonly Brush FgDim = Frozen(0x9A, 0x9C, 0xA5);
    static readonly Brush PrivateAccent = Frozen(0xA9, 0x8B, 0xFF);
    static readonly Brush ActiveBg = Frozen(0x2A, 0x2C, 0x33);
    static readonly Brush ActivePrivateBg = Frozen(0x3B, 0x30, 0x5E);
    static readonly Brush InactivePrivateBg = Frozen(0x29, 0x24, 0x3D);

    public WebView2 View { get; }
    public bool IsPrivate { get; }
    public Border Header { get; }
    public Button CloseButton { get; }
    public CoreWebView2? Core => View.CoreWebView2;

    // État de sécurité de la navigation en cours
    public int BlockedCount { get; set; }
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

    public BrowserTab(bool isPrivate, Style iconButtonStyle)
    {
        IsPrivate = isPrivate;
        View = new WebView2
        {
            DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 30, 31, 36),
            Visibility = Visibility.Collapsed,
        };

        _favicon = new Image { Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0), Visibility = Visibility.Collapsed };
        _fallbackIcon = new TextBlock
        {
            Text = isPrivate ? "" : "",
            FontFamily = IconFont,
            FontSize = 13,
            Foreground = isPrivate ? PrivateAccent : FgDim,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _title = new TextBlock
        {
            Text = isPrivate ? "Onglet privé" : "Nouvel onglet",
            Foreground = Fg,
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
        var iconHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
        iconHost.Children.Add(_fallbackIcon);
        iconHost.Children.Add(_favicon);
        grid.Children.Add(iconHost);
        Grid.SetColumn(_title, 1);
        grid.Children.Add(_title);
        Grid.SetColumn(CloseButton, 2);
        grid.Children.Add(CloseButton);

        Header = new Border
        {
            Child = grid,
            Width = 220,
            Height = 34,
            CornerRadius = new CornerRadius(8, 8, 0, 0),
            Padding = new Thickness(10, 0, 4, 0),
            Margin = new Thickness(0, 0, 2, 0),
            Cursor = Cursors.Hand,
        };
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
        Header.Background = active
            ? (IsPrivate ? ActivePrivateBg : ActiveBg)
            : (IsPrivate ? InactivePrivateBg : Brushes.Transparent);
        View.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
    }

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

    static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
