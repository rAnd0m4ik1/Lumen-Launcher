using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using CraftDeck.Controls;
using CraftDeck.Services;

namespace CraftDeck.Views;

internal sealed partial class ColorCarousel
{
    internal static readonly ControlTemplate RingTemplate = CreateRingTemplate();

    private static ControlTemplate CreateRingTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetBinding(Border.BackgroundProperty, new Binding(nameof(ContentControl.Background)) { RelativeSource = RelativeSource.TemplatedParent });
        bd.SetBinding(Border.BorderBrushProperty, new Binding(nameof(Control.BorderBrush)) { RelativeSource = RelativeSource.TemplatedParent });
        bd.SetBinding(Border.BorderThicknessProperty, new Binding(nameof(Control.BorderThickness)) { RelativeSource = RelativeSource.TemplatedParent });
        bd.SetResourceReference(Border.CornerRadiusProperty, "RadRing");
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Stretch);
        bd.AppendChild(cp);
        t.VisualTree = bd;
        return t;
    }

    private void BuildSwatches(WrapPanel host, IEnumerable<(string Hex, string Label)> items)
    {
        foreach (var (hex, label) in items)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var check = new Icon
            {
                Glyph = "Check",
                Size = 13,
                Weight = 2.6,
                Foreground = new SolidColorBrush(ThemeService.ContrastForeground(hex)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
            };
            var fill = new Border
            {
                Background = new SolidColorBrush(color),
                Child = check,
            };
            fill.SetResourceReference(Border.CornerRadiusProperty, "RadSwatch");
            var ring = new Button
            {
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Template = RingTemplate,
                Content = fill,
                Margin = new Thickness(0, 0, 4, 4),
                ToolTip = label,
                Tag = hex,
            };
            ring.SetResourceReference(Control.BorderBrushProperty, "TextBrush");
            ring.Click += (_, _) => PickSwatch(hex);
            AttachRingFeedback(ring);
            System.Windows.Automation.AutomationProperties.SetHelpText(ring, hex);
            System.Windows.Automation.AutomationProperties.SetName(ring, _namePrefix + " " + label);
            host.Children.Add(ring);
            _swatches.Add((hex, check, ring));
        }
    }

    internal static void AttachRingFeedback(Button ring)
    {
        var scale = new ScaleTransform(1, 1);
        ring.RenderTransformOrigin = new Point(0.5, 0.5);
        ring.RenderTransform = scale;
        ring.MouseEnter += (_, _) =>
        {
            Pop(scale, 1.18, 0.10);
            ring.Effect = new DropShadowEffect
            {
                BlurRadius = 14,
                ShadowDepth = 0,
                Opacity = 0.5,
                Color = ThemeService.TryParse(AppServices.Settings.AccentColor, out var c) ? c : Colors.White,
            };
        };
        ring.MouseLeave += (_, _) =>
        {
            Pop(scale, 1, 0.13);
            ring.Effect = null;
        };
        ring.PreviewMouseLeftButtonDown += (_, _) => Pop(scale, 0.8, 0.05);
        ring.MouseLeftButtonUp += (_, _) => Pop(scale, 1.18, 0.10);
    }

    internal static void Pop(ScaleTransform scale, double to, double seconds)
    {
        var d = TimeSpan.FromSeconds(seconds);
        var sx = new DoubleAnimation(to, d);
        var sy = new DoubleAnimation(to, d);
        ThemeService.Step(sx);
        ThemeService.Step(sy);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
    }
}
