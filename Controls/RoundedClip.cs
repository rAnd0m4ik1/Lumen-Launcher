using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace CraftDeck.Controls;

public static class RoundedClip
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
        "Radius", typeof(double), typeof(RoundedClip), new PropertyMetadata(0.0, OnRadius));

    public static double GetRadius(DependencyObject o) => (double)o.GetValue(RadiusProperty);

    public static void SetRadius(DependencyObject o, double value) => o.SetValue(RadiusProperty, value);

    private static readonly ConditionalWeakTable<FrameworkElement, SizeChangedEventHandler> Handlers = new();

    private static void OnRadius(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement el) return;
        if (!Handlers.TryGetValue(el, out var handler))
        {
            handler = (_, _) => Apply(el);
            Handlers.Add(el, handler);
            el.SizeChanged += handler;
        }
        Apply(el);
    }

    private static void Apply(FrameworkElement el)
    {
        var r = GetRadius(el);
        var size = el.RenderSize;
        if (r <= 0 || size.Width <= 0 || size.Height <= 0)
        {
            el.Clip = null;
            return;
        }
        var geo = new RectangleGeometry(new Rect(0, 0, size.Width, size.Height), r, r);
        geo.Freeze();
        el.Clip = geo;
    }
}
