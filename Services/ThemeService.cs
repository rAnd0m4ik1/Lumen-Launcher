using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CraftDeck.Services;

public static class ThemeService
{
    private const string BaseSource = "Themes/Dark.xaml";
    private const string PixelSource = "Themes/Pixel.xaml";
    private const int PixelFrameRate = 12;
    private static readonly List<ResourceDictionary> _stale = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Timeline, object> _stepped = new();

    public static event Action? ThemeChanged;

    public static ThemePreset Current { get; private set; } = ThemeCatalog.DefaultFor(false);

    public static BackgroundPreset CurrentBackground { get; private set; } = BackgroundCatalog.DefaultFor(false);

    public static BackgroundStyle CurrentStyle { get; private set; } = BackgroundStyle.Gradient;

    public static bool Pixel { get; private set; }

    public static bool TranslucentCards { get; private set; } = true;

    public static void ApplyTranslucency(bool on)
    {
        TranslucentCards = on;
        ApplyPalette(Current);
    }

    public static void ApplyTheme(string? mode, string? presetId, string? styleId, string? accentHex)
    {
        var light = string.Equals(mode, "light", StringComparison.OrdinalIgnoreCase);
        ApplyBackground(BackgroundCatalog.Resolve(presetId, light), BackgroundCatalog.ParseStyle(styleId));
        Apply(accentHex);
    }

    public static void Step(object root)
    {
        var seen = new HashSet<object>();
        Tune(root, Fps(), seen);
    }

    private static void StepTree(DependencyObject root)
    {
        if (root is FrameworkElement element)
        {
            var seen = new HashSet<object>();
            Tune(element.ReadLocalValue(FrameworkElement.StyleProperty), Fps(), seen);
            Tune(element.ReadLocalValue(Control.TemplateProperty), Fps(), seen);
        }
        foreach (var child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject d) StepTree(d);
    }

    public static void ApplyUiStyle(string? id)
    {
        Pixel = string.Equals(id, "pixel", StringComparison.OrdinalIgnoreCase);
        try
        {
            _stepped.Clear();
            SwapDictionaries();
            RemapLive();
        }
        catch (Exception ex) { App.Log("ui style: " + ex); }
        ApplyPalette(Current);
        foreach (Window w in System.Windows.Application.Current.Windows) ApplyTo(w);
    }

    private static int Fps() => Pixel ? PixelFrameRate : 0;

    private static void SwapDictionaries()
    {
        var dicts = Application.Current.Resources.MergedDictionaries;
        _stale.Clear();
        for (var i = dicts.Count - 1; i >= 0; i--)
        {
            var merged = dicts[i];
            if (Match(merged, BaseSource))
            {
                _stale.Add(merged);
                dicts[i] = Tuned(BaseSource);
            }
            else if (Match(merged, PixelSource))
            {
                _stale.Add(merged);
                dicts.RemoveAt(i);
            }
        }
        if (Pixel) dicts.Add(Tuned(PixelSource));
    }

    private static ResourceDictionary Tuned(string file)
    {
        var dict = new ResourceDictionary { Source = new Uri(file, UriKind.Relative) };
        Tune(dict, Fps(), new HashSet<object>());
        return dict;
    }

    private static void Tune(object? node, int fps, HashSet<object> seen)
    {
        if (node == null || !seen.Add(node)) return;
        switch (node)
        {
            case ResourceDictionary dict:
                foreach (var key in dict.Keys.Cast<object>().ToArray()) Tune(dict[key], fps, seen);
                foreach (var merged in dict.MergedDictionaries) Tune(merged, fps, seen);
                break;
            case Style style:
                foreach (Setter setter in style.Setters) Tune(setter.Value, fps, seen);
                Tune(style.BasedOn, fps, seen);
                foreach (TriggerBase trigger in style.Triggers) Tune(trigger, fps, seen);
                break;
            case ControlTemplate template:
                Tune(template.Resources, fps, seen);
                foreach (TriggerBase trigger in template.Triggers) Tune(trigger, fps, seen);
                break;
            case Trigger trigger:
                foreach (TriggerAction action in trigger.EnterActions.Concat(trigger.ExitActions)) Tune(action, fps, seen);
                break;
            case MultiTrigger multi:
                foreach (TriggerAction action in multi.EnterActions.Concat(multi.ExitActions)) Tune(action, fps, seen);
                break;
            case DataTrigger data:
                foreach (TriggerAction action in data.EnterActions.Concat(data.ExitActions)) Tune(action, fps, seen);
                break;
            case EventTrigger eventTrigger:
                foreach (TriggerAction action in eventTrigger.Actions) Tune(action, fps, seen);
                break;
            case BeginStoryboard begin:
                Tune(begin.Storyboard, fps, seen);
                break;
            case Storyboard storyboard:
                foreach (Timeline child in storyboard.Children) Tune(child, fps, seen);
                break;
            case Timeline timeline:
                if (fps <= 0 || timeline.IsFrozen || _stepped.TryGetValue(timeline, out _)) break;
                timeline.SetValue(Timeline.DesiredFrameRateProperty, fps);
                _stepped.Add(timeline, true);
                break;
        }
    }

    private static void RemapLive()
    {
        if (_stale.Count == 0) return;
        var map = new Dictionary<object, object>();
        foreach (var stale in _stale)
        {
            foreach (var key in stale.Keys.Cast<object>().ToArray())
            {
                var oldValue = stale[key];
                if (oldValue is not Style and not ControlTemplate) continue;
                var newValue = Application.Current.Resources[key];
                if (newValue is Style or ControlTemplate && !ReferenceEquals(newValue, oldValue))
                    map[oldValue] = newValue;
            }
        }
        _stale.Clear();
        foreach (Window window in System.Windows.Application.Current.Windows) RemapTree(window, map);
    }

    private static void RemapTree(DependencyObject parent, Dictionary<object, object> map)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            RemapTree(child, map);
            if (child is not FrameworkElement element) continue;
            var style = element.ReadLocalValue(FrameworkElement.StyleProperty);
            if (style != DependencyProperty.UnsetValue && map.TryGetValue(style, out var newStyle)
                && newStyle is Style resolved)
                element.Style = resolved;
            if (element is not Control control) continue;
            var template = control.ReadLocalValue(Control.TemplateProperty);
            if (template != DependencyProperty.UnsetValue && map.TryGetValue(template, out var newTemplate)
                && newTemplate is ControlTemplate resolvedTemplate)
                control.Template = resolvedTemplate;
        }
    }

    private static bool Match(ResourceDictionary d, string file) =>
        d.Source != null && d.Source.OriginalString.EndsWith(file, StringComparison.OrdinalIgnoreCase);

    public static void ApplyTo(Window w)
    {
        StepTree(w);
        TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
        RenderOptions.SetBitmapScalingMode(w, Pixel ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        w.UseLayoutRounding = Pixel;
        Controls.WindowCorners.Refresh(w);
    }

    public static void ApplyBackground(BackgroundPreset b, BackgroundStyle style)
    {
        CurrentBackground = b;
        CurrentStyle = style;
        ApplyPalette(b.Palette(style));
    }

    public static void ApplyPalette(ThemePreset p)
    {
        Current = p;
        var res = Application.Current.Resources;

        Set(res, "Bg", C(p.BgTop));
        Set(res, "Bg2", C(p.Bg2));
        Set(res, "Card", C(p.CardTop));
        Set(res, "CardHover", C(p.CardHover));
        Set(res, "Text", C(p.Text));
        Set(res, "Subtle", C(p.Subtle));
        Set(res, "Danger", C(p.Danger));

        res["BorderBrush"] = new SolidColorBrush(Pixel ? Punch(p.Border, p.Light) : C(p.Border));
        res["SidebarEdgeBrush"] = new SolidColorBrush(C(p.SidebarBottom));
        res["HairlineBrush"] = new SolidColorBrush(C(p.Hairline));
        res["HairlineDarkBrush"] = new SolidColorBrush(C(p.HairlineSoft));
        res["ChipBrush"] = new SolidColorBrush(C(p.Chip));
        res["ThumbBrush"] = new SolidColorBrush(C(p.Thumb));

        res["BgGradBrush"] = Grad(0, 0, 0, 1, new[] { p.BgTop, p.BgMid, p.BgBottom });
        res["SidebarGradBrush"] = Grad(0, 0, 0, 1, new[] { p.SidebarTop, p.SidebarBottom });
        res["TitleGradBrush"] = Grad(0, 0, 1, 0, new[] { p.BgMid, p.BgTop });
        res["CardBrush"] = Grad(0, 0, 1, 1, new[] { p.CardTop, p.CardBottom });
        var cardAlpha = TranslucentCards ? (p.Light ? 0.84 : 0.72) : 1.0;
        var hoverAlpha = TranslucentCards ? (p.Light ? 0.92 : 0.84) : 1.0;
        var tileAlpha = TranslucentCards ? (p.Light ? 0.86 : 0.76) : 1.0;
        res["GlassCardBrush"] = Grad(0, 0, 1, 1, new[] { p.CardTop, p.CardBottom }, cardAlpha);
        res["GlassCardHoverBrush"] = new SolidColorBrush(Fade(C(p.CardHover), hoverAlpha));
        res["TileGradBrush"] = Grad(0, 0, 1, 1, new[] { p.CardHover, p.CardBottom }, tileAlpha);
        res["CardEdgeBrush"] = new SolidColorBrush(TranslucentCards
            ? (p.Light ? Color.FromArgb(0x2A, 0x00, 0x00, 0x00) : Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF))
            : C(p.HairlineSoft));
        ThemeChanged?.Invoke();
    }

    private static Color Fade(Color c, double alpha) =>
        Color.FromArgb((byte)Math.Round(c.A * Math.Clamp(alpha, 0, 1)), c.R, c.G, c.B);

    private static Brush Grad(double x1, double y1, double x2, double y2, string[] hexes, double alpha = 1)
    {
        if (Pixel) return new SolidColorBrush(Fade(C(hexes[hexes.Length / 2]), alpha));
        var b = new LinearGradientBrush { StartPoint = new Point(x1, y1), EndPoint = new Point(x2, y2) };
        for (var i = 0; i < hexes.Length; i++)
            b.GradientStops.Add(new GradientStop(Fade(C(hexes[i]), alpha), hexes.Length == 1 ? 0 : (double)i / (hexes.Length - 1)));
        return b;
    }

    private static Color Punch(string hex, bool light)
    {
        var (h, s, l) = Shade.ToHsl(hex);
        return C(Shade.FromHsl(h, Math.Min(s * 1.4, 0.6), light ? l - 0.17 : l + 0.13));
    }

    private static Color C(string hex) => TryParse(hex, out var c) ? c : Color.FromRgb(0x12, 0x14, 0x1B);

    public static void Apply(string? argbHex)
    {
        var res = Application.Current.Resources;
        if (!TryParse(argbHex, out var accent))
            accent = Color.FromRgb(0x1F, 0xDB, 0x62);
        Set(res, "Accent", accent);
        Set(res, "AccentDim", Darken(accent, 0.82));
        Set(res, "AccentFg", Luminance(accent) > 0.55
            ? Color.FromRgb(0x06, 0x13, 0x0A)
            : Color.FromRgb(0xFF, 0xFF, 0xFF));
        res["GlowColor"] = Pixel ? Color.FromArgb(0, 0, 0, 0) : accent;
        ThemeChanged?.Invoke();
    }

    public static bool TryParse(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        try
        {
            color = (Color)ColorConverter.ConvertFromString(hex.Trim());
            return true;
        }
        catch { return false; }
    }

    public static Color ContrastForeground(string? hex)
    {
        if (!TryParse(hex, out var c)) c = Color.FromRgb(0x1F, 0xDB, 0x62);
        return Luminance(c) > 0.55 ? Color.FromRgb(0x06, 0x13, 0x0A) : Colors.White;
    }

    private static void Set(ResourceDictionary res, string keyBase, Color color)
    {
        res[keyBase + "Color"] = color;
        res[keyBase + "Brush"] = new SolidColorBrush(color);
    }

    private static Color Darken(Color c, double factor) =>
        Color.FromArgb(c.A, (byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor));

    private static double Luminance(Color c) =>
        (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
}
