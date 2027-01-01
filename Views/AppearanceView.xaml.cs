using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using CraftDeck.Controls;
using CraftDeck.Services;

namespace CraftDeck.Views;

public partial class AppearanceView : UserControl
{
    private static readonly string[] AccentPaletteColors =
    {
        "#FFF98776", "#FFF9C476", "#FFF2F976", "#FFB5F976", "#FF79F976", "#FF76F9B0", "#FF76F9EC",
        "#FF76C9F9", "#FF768DF9", "#FF9C76F9", "#FFD876F9", "#FFF976DE", "#FFF976A1", "#FFFF2200",
        "#FFFF9800", "#FFF1FF00", "#FF7BFF00", "#FF05FF00", "#FF00FF70", "#FF00FFE6", "#FF00A2FF",
        "#FF002CFF", "#FF4900FF", "#FFBF00FF", "#FFFF00C9", "#FFFF0054", "#FFB31C05", "#FFB36C05",
        "#FFA9B305", "#FF59B305", "#FF08B305", "#FF05B352", "#FF05B3A2", "#FF0574B3", "#FF0523B3",
        "#FF3705B3", "#FF8705B3", "#FFB3058E", "#FFB3053E", "#FF7F1A0A", "#FF7F500A", "#FF797F0A",
        "#FF437F0A", "#FF0D7F0A", "#FF0A7F3E", "#FF0A7F74", "#FF0A557F", "#FF0A1F7F", "#FF2C0A7F",
        "#FF620A7F", "#FF7F0A67", "#FF7F0A31",
    };

    private readonly List<(BackgroundPreset Preset, Border Preview, Button Ring, TextBlock Label)> _bgSwatches = new();
    private readonly ColorCarousel _accent;
    private readonly ColorCarousel _fx;

    public AppearanceView()
    {
        InitializeComponent();
        BuildBackgroundPalette();
        _accent = new ColorCarousel(AccentPaletteColors, AccentPaletteColors, AccentStrip,
            new[] { AccentPrevFar, AccentPrevNear, AccentPreview, AccentNextNear, AccentNextFar },
            AccentPopup, AccentPopupHex, AccentPalette, AccentPrev, AccentNext, AccentPaletteBtn,
            "Accent", "accent color", "#FF0A7DD6",
            () => AppServices.Settings.AccentColor,
            hex =>
            {
                var s = AppServices.Settings;
                s.AccentColor = hex;
                s.Save();
                ThemeService.Apply(hex);
            });
        _fx = new ColorCarousel(FxColorCatalog.All.Select(c => c.Hex).ToArray(), FxColorCatalog.All.Select(c => c.Label).ToArray(), FxStrip,
            new[] { FxPrevFar, FxPrevNear, FxPreview, FxNextNear, FxNextFar },
            FxPopup, FxPopupHex, FxPalette, FxPrev, FxNext, FxPaletteBtn,
            "Effect color", "effect color", FxColorCatalog.Default,
            () => AppServices.Settings.FxColor,
            hex =>
            {
                var s = AppServices.Settings;
                s.FxColor = hex;
                s.Save();
                MainWindow.Main?.RefreshBackgroundFxColors();
            });
        Loaded += (_, _) => Refresh();
    }

    private bool _suppress;
    private static readonly ControlTemplate RingTemplate = ColorCarousel.RingTemplate;

    private void BuildBackgroundPalette()
    {
        foreach (var p in BackgroundCatalog.All)
        {
            var chip = new Border
            {
                Width = 30,
                Height = 8,
                Margin = new Thickness(4, 0, 0, 5),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
            };
            chip.SetResourceReference(Border.CornerRadiusProperty, "RadSwatchSm");
            var preview = new Border
            {
                Height = 26,
                BorderThickness = new Thickness(1),
                Child = chip,
            };
            preview.SetResourceReference(Border.CornerRadiusProperty, "RadSwatch");
            preview.SetResourceReference(Border.BorderBrushProperty, "HairlineBrush");
            PaintPreview(preview, p, ThemeService.CurrentStyle);

            var label = new TextBlock
            {
                Text = p.Label,
                FontSize = 10.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0),
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");

            var content = new StackPanel();
            content.Children.Add(preview);
            content.Children.Add(label);

            var ring = new Button
            {
                Width = 74,
                Height = 52,
                Padding = new Thickness(4, 4, 4, 2),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Template = RingTemplate,
                Content = content,
                Margin = new Thickness(0, 0, 6, 6),
                ToolTip = p.Label + (p.Light ? ", light" : ", dark"),
                Tag = p.Id,
            };
            ring.SetResourceReference(Control.BorderBrushProperty, "AccentBrush");
            ring.Click += BackgroundSwatch_Click;
            ColorCarousel.AttachRingFeedback(ring);
            System.Windows.Automation.AutomationProperties.SetName(ring, "Background " + p.Id);
            BackgroundPalette.Children.Add(ring);
            _bgSwatches.Add((p, preview, ring, label));
        }
    }

    private static void PaintPreview(Border preview, BackgroundPreset p, BackgroundStyle style)
    {
        var stops = p.RampFor(style);
        if (stops.Length == 1)
        {
            preview.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(stops[0]));
        }
        else
        {
            var grad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.4, 1) };
            for (var i = 0; i < stops.Length; i++)
                grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(stops[i]),
                    (double)i / (stops.Length - 1)));
            preview.Background = grad;
        }
        if (preview.Child is Border card)
            card.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(p.Palette(style).CardTop));
    }

    private void RefreshBackgroundPreviews(BackgroundStyle style)
    {
        foreach (var (preset, preview, _, _) in _bgSwatches) PaintPreview(preview, preset, style);
    }

    private void FxMode_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppress) return;
        var mode = ReferenceEquals(sender, FxOff) ? FxMode.Off
            : ReferenceEquals(sender, FxSnow) ? FxMode.Snow
            : ReferenceEquals(sender, FxBubbles) ? FxMode.Bubbles
            : FxMode.Triangles;
        var s = AppServices.Settings;
        s.BackgroundFx = mode.ToString().ToLowerInvariant();
        s.Save();
        MainWindow.Main?.SetBackgroundFx(mode);
    }

    private void UiStyle_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppress) return;
        var s = AppServices.Settings;
        s.UiStyle = ReferenceEquals(sender, UiPixel) ? "pixel" : "smooth";
        s.Save();
        ThemeService.ApplyUiStyle(s.UiStyle);
        ThemeService.Apply(s.AccentColor);
    }

    private void BackgroundSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        var s = AppServices.Settings;
        s.BackgroundPreset = id;
        s.Save();
        ThemeService.ApplyBackground(BackgroundCatalog.Resolve(id, ThemeService.Current.Light), ThemeService.CurrentStyle);
        UpdateBackgroundChecks();
    }

    private void BgStyle_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppress) return;
        var style = ReferenceEquals(sender, BgStatic) ? BackgroundStyle.Static : BackgroundStyle.Gradient;
        var s = AppServices.Settings;
        s.BackgroundStyle = style.ToString().ToLowerInvariant();
        s.Save();
        ThemeService.ApplyBackground(ThemeService.CurrentBackground, style);
        RefreshBackgroundPreviews(style);
    }

    private void Translucent_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppress) return;
        var s = AppServices.Settings;
        s.TranslucentCards = ReferenceEquals(sender, TranslucentOn);
        s.Save();
        ThemeService.ApplyTranslucency(s.TranslucentCards);
    }

    private void ThemeMode_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppress) return;
        var light = ReferenceEquals(sender, ThemeLight);
        var s = AppServices.Settings;
        s.ThemeMode = light ? "light" : "dark";
        s.BackgroundPreset = BackgroundCatalog.DefaultFor(light).Id;
        s.Save();
        ThemeService.ApplyTheme(s.ThemeMode, s.BackgroundPreset, s.BackgroundStyle, s.AccentColor);
        UpdateBackgroundChecks();
    }

    private void UpdateBackgroundChecks()
    {
        var s = AppServices.Settings;
        var light = string.Equals(s.ThemeMode, "light", StringComparison.OrdinalIgnoreCase);
        foreach (var (p, _, ring, label) in _bgSwatches)
        {
            ring.Visibility = p.Light == light ? Visibility.Visible : Visibility.Collapsed;
            var selected = string.Equals(p.Id, s.BackgroundPreset, StringComparison.OrdinalIgnoreCase);
            ring.BorderThickness = new Thickness(selected ? 2 : 0);
            label.FontWeight = selected ? FontWeights.Bold : FontWeights.Normal;
            label.SetResourceReference(TextBlock.ForegroundProperty, selected ? "AccentBrush" : "SubtleBrush");
        }
    }

    private void AccentKeyDown(object sender, KeyEventArgs e)
    {
        _accent.CloseOnEscape(e);
        _fx.CloseOnEscape(e);
    }

    private void FxKeyDown(object sender, KeyEventArgs e) => _fx.CloseOnEscape(e);

    public void Refresh()
    {
        _suppress = true;
        var s = AppServices.Settings;
        var light = string.Equals(s.ThemeMode, "light", StringComparison.OrdinalIgnoreCase);
        ThemeLight.IsChecked = light;
        ThemeDark.IsChecked = !light;
        var pixel = string.Equals(s.UiStyle, "pixel", StringComparison.OrdinalIgnoreCase);
        UiPixel.IsChecked = pixel;
        UiSmooth.IsChecked = !pixel;
        TranslucentOn.IsChecked = s.TranslucentCards;
        TranslucentOff.IsChecked = !s.TranslucentCards;
        var fx = BackgroundFX.ParseMode(s.BackgroundFx);
        FxOff.IsChecked = fx == FxMode.Off;
        FxTriangles.IsChecked = fx == FxMode.Triangles;
        FxSnow.IsChecked = fx == FxMode.Snow;
        FxBubbles.IsChecked = fx == FxMode.Bubbles;
        var style = BackgroundCatalog.ParseStyle(s.BackgroundStyle);
        BgStatic.IsChecked = style == BackgroundStyle.Static;
        BgGradient.IsChecked = style == BackgroundStyle.Gradient;
        RefreshBackgroundPreviews(style);
        UpdateBackgroundChecks();
        s.FxColor = FxColorCatalog.Resolve(s.FxColor);
        _accent.Refresh();
        _fx.Refresh();
        _suppress = false;
    }
}
