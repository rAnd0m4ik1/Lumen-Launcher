using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using CraftDeck.Services;

namespace CraftDeck.Views;

internal sealed partial class ColorCarousel
{
    private static readonly double[] SlotCenters = { 12, 35, 66, 97, 120 };
    private static readonly double[] SlotSizes = { 16, 22, 28, 22, 16 };
    private const double StripHeight = 28;
    private const double EdgeSize = 10;
    private const double EdgeStep = 23;
    private const double SingleStepMs = 280;
    private const double SpinStepMs = 420;
    private const double MinStepMs = 18;

    private readonly Canvas _strip;
    private readonly Border[] _tiles;
    private readonly Border _center;

    private void Slide(int direction, int fromIndex, int steps)
    {
        var stepMs = steps <= 1 ? SingleStepMs : Math.Max(MinStepMs, SpinStepMs / steps);
        RunStep(direction, fromIndex, steps, stepMs);
    }

    private void RunStep(int direction, int fromIndex, int stepsLeft, double stepMs)
    {
        Snap();
        var fromColors = StateColors(fromIndex, _colors[fromIndex]);
        for (var i = 0; i < _tiles.Length; i++)
            PaintTile(_tiles[i], fromColors[i], i == 2 ? _fallbackColor : Colors.Transparent);
        var toIndex = ((fromIndex + direction) % _colors.Length + _colors.Length) % _colors.Length;
        _sliding = true;
        _shown = toIndex;
        _shownHex = _colors[toIndex];
        var toColors = StateColors(toIndex, _shownHex);
        var enteringSlot = direction > 0 ? _tiles.Length - 1 : 0;
        var incoming = new Border();
        incoming.SetResourceReference(Border.CornerRadiusProperty, "RadSwatch");
        PaintTile(incoming, toColors[enteringSlot], Colors.Transparent);
        _strip.Children.Add(incoming);

        IEasingFunction? ease = stepMs >= SingleStepMs ? new CubicEase { EasingMode = EasingMode.EaseInOut }
            : stepsLeft == 1 ? new CubicEase { EasingMode = EasingMode.EaseOut }
            : null;
        var duration = TimeSpan.FromMilliseconds(stepMs);
        DoubleAnimation Make(double from, double to)
        {
            var anim = new DoubleAnimation(from, to, duration) { EasingFunction = ease };
            ThemeService.Step(anim);
            return anim;
        }

        for (var i = 0; i < _tiles.Length; i++)
        {
            var target = i - direction;
            var exiting = target < 0 || target >= _tiles.Length;
            var toCenter = target < 0 ? SlotCenters[0] - EdgeStep
                : target >= _tiles.Length ? SlotCenters[^1] + EdgeStep
                : SlotCenters[target];
            var toSize = exiting ? EdgeSize : SlotSizes[target];
            AnimateTile(_tiles[i], SlotCenters[i], SlotSizes[i], 1, toCenter, toSize, exiting ? 0 : 1, Make);
        }

        var startCenter = enteringSlot == 0 ? SlotCenters[0] - EdgeStep : SlotCenters[^1] + EdgeStep;
        AnimateTile(incoming, startCenter, EdgeSize, 0,
            SlotCenters[enteringSlot], SlotSizes[enteringSlot], 1, Make, () =>
            {
                if (!_sliding) return;
                if (stepsLeft > 1) RunStep(direction, toIndex, stepsLeft - 1, stepMs);
                else Stop();
            });
    }

    private static void AnimateTile(Border tile, double fromCenter, double fromSize, double fromOpacity,
        double toCenter, double toSize, double toOpacity, Func<double, double, DoubleAnimation> make, Action? completed = null)
    {
        var left = make(fromCenter - fromSize / 2, toCenter - toSize / 2);
        if (completed != null) left.Completed += (_, _) => completed();
        tile.BeginAnimation(Canvas.LeftProperty, left);
        tile.BeginAnimation(Canvas.TopProperty, make((StripHeight - fromSize) / 2, (StripHeight - toSize) / 2));
        tile.BeginAnimation(FrameworkElement.WidthProperty, make(fromSize, toSize));
        tile.BeginAnimation(FrameworkElement.HeightProperty, make(fromSize, toSize));
        tile.BeginAnimation(UIElement.OpacityProperty, make(fromOpacity, toOpacity));
    }

    private void Snap()
    {
        _sliding = false;
        for (var i = 0; i < _tiles.Length; i++)
        {
            var tile = _tiles[i];
            tile.BeginAnimation(Canvas.LeftProperty, null);
            tile.BeginAnimation(Canvas.TopProperty, null);
            tile.BeginAnimation(FrameworkElement.WidthProperty, null);
            tile.BeginAnimation(FrameworkElement.HeightProperty, null);
            tile.BeginAnimation(UIElement.OpacityProperty, null);
            SetSlot(tile, i);
        }
        for (var i = _strip.Children.Count - 1; i >= 0; i--)
            if (_strip.Children[i] is Border b && Array.IndexOf(_tiles, b) < 0)
                _strip.Children.RemoveAt(i);
    }

    private static void SetSlot(Border tile, int slot)
    {
        var size = SlotSizes[slot];
        tile.Width = size;
        tile.Height = size;
        Canvas.SetLeft(tile, SlotCenters[slot] - size / 2);
        Canvas.SetTop(tile, (StripHeight - size) / 2);
        tile.Opacity = 1;
    }

    private void Stop()
    {
        Snap();
        UpdatePreview();
        UpdateSwatches();
    }
}
