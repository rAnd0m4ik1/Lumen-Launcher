using System.Windows;
using System.Windows.Media;
using CraftDeck.Services;

namespace CraftDeck.Controls;

public sealed partial class BackgroundFX
{
    private sealed class Bubble
    {
        public double X, Y, R, Speed, Drift, Wobble, Sway, Phase;
    }

    private static readonly int[] BubbleCount = { 20, 15, 9 };
    private static readonly double[] BubbleRadius = { 5.0, 11.0, 21.0 };
    private static readonly double[] BubbleRise = { 13, 24, 40 };
    private static readonly double[] BubbleWobble = { 1.15, 0.82, 0.58 };
    private static readonly double[] BubbleSway = { 4.5, 8.0, 13.0 };
    private static readonly double[] BubbleDrift = { 1.8, 3.0, 4.0 };
    private static readonly double[] BubbleRimWidth = { 0.8, 1.15, 1.55 };
    private const double BubblePointerRange = 0.16;

    private readonly List<Bubble>[] _bubbles = { new(), new(), new() };
    private readonly Brush[] _bubbleFill = new Brush[3];
    private readonly Pen[] _bubbleRim = new Pen[3];
    private readonly Brush[] _bubbleGlint = new Brush[3];

    private void BuildBubbleBrushes()
    {
        var p = ThemeService.Current;
        var c = ThemeService.TryParse(AppServices.Settings.FxColor, out var fx) ? fx : Colors.White;
        var bodyColor = p.Light ? Mix(c, Colors.Black, 0.34) : Mix(c, Colors.White, 0.06);
        var glintColor = p.Light ? Mix(bodyColor, Colors.White, 0.5) : Mix(bodyColor, Colors.White, 0.62);
        var pixel = ThemeService.Pixel;
        byte[] edge = { 0x20, 0x2E, 0x40 };
        byte[] rim = { 0x54, 0x7A, 0xA4 };
        byte[] glint = { 0x48, 0x70, 0x9C };
        if (pixel)
        {
            for (var l = 0; l < 3; l++)
            {
                rim[l] = (byte)Math.Min(255, rim[l] + 0x14);
                glint[l] = (byte)Math.Min(255, glint[l] + 0x18);
            }
        }
        for (var l = 0; l < 3; l++)
        {
            var fill = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.5),
                GradientOrigin = new Point(0.46, 0.44),
                RadiusX = 0.5,
                RadiusY = 0.5,
            };
            fill.GradientStops.Add(new GradientStop(Alpha(bodyColor, 0x04), 0));
            fill.GradientStops.Add(new GradientStop(Alpha(bodyColor, (byte)(edge[l] / 2)), 0.58));
            fill.GradientStops.Add(new GradientStop(Alpha(bodyColor, edge[l]), 0.86));
            fill.GradientStops.Add(new GradientStop(Alpha(bodyColor, (byte)Math.Min(255, edge[l] + 0x20)), 1));
            fill.Freeze();
            _bubbleFill[l] = fill;
            _bubbleRim[l] = Frozen(new Pen(Frozen(new SolidColorBrush(Alpha(bodyColor, rim[l]))),
                pixel ? 1 : BubbleRimWidth[l]));
            _bubbleGlint[l] = Frozen(new SolidColorBrush(Alpha(glintColor, glint[l])));
        }
    }

    private void EnsureBubbles()
    {
        if (!_gridDirty || ActualWidth < 1 || ActualHeight < 1) return;
        _gridDirty = false;
        var w = ActualWidth;
        var h = ActualHeight;
        for (var l = 0; l < 3; l++)
        {
            _bubbles[l].Clear();
            for (var i = 0; i < BubbleCount[l]; i++)
            {
                var b = new Bubble();
                SpawnBubble(b, l, w, h, true);
                _bubbles[l].Add(b);
            }
        }
    }

    private void SpawnBubble(Bubble b, int layer, double w, double h, bool anywhere)
    {
        b.R = BubbleRadius[layer] * (0.62 + _rng.NextDouble() * 0.88);
        b.X = _rng.NextDouble() * w;
        b.Y = anywhere ? _rng.NextDouble() * h : h + b.R + _rng.NextDouble() * h * 0.08;
        b.Speed = BubbleRise[layer] * (0.72 + _rng.NextDouble() * 0.72);
        b.Drift = BubbleDrift[layer] * (_rng.NextDouble() * 2 - 1);
        b.Wobble = BubbleWobble[layer] * (0.65 + _rng.NextDouble() * 0.7);
        b.Sway = BubbleSway[layer] * (0.6 + _rng.NextDouble() * 0.8);
        b.Phase = _rng.NextDouble() * Math.PI * 2;
    }

    private void StepBubbles(double dt)
    {
        _time += dt;
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 1 || h < 1) return;
        EnsureBubbles();
        var d = Math.Min(w, h);
        var target = _pointerActive ? _pointer : new Point(w * 0.5, h * 0.42);
        var ease = 1 - Math.Pow(0.0025, dt);
        _eased.X += (target.X - _eased.X) * ease;
        _eased.Y += (target.Y - _eased.Y) * ease;
        var pull = _pointerActive ? 1.0 : 0.0;
        for (var l = 0; l < 3; l++)
        {
            foreach (var b in _bubbles[l])
            {
                b.Y -= b.Speed * dt;
                b.X += (Math.Sin(_time * b.Wobble + b.Phase) * b.Sway + b.Drift) * dt;
                if (pull > 0)
                {
                    var ox = (b.X - _eased.X) / d;
                    var oy = (b.Y - _eased.Y) / d;
                    var dist = Math.Sqrt(ox * ox + oy * oy);
                    if (dist is > 0.001 and < BubblePointerRange)
                    {
                        var f = (1 - dist / BubblePointerRange) * pull * 46 * dt;
                        b.X += ox / dist * f;
                        b.Y += oy / dist * f;
                    }
                }
                var margin = b.R * 2 + 8;
                if (b.X < -margin) b.X += w + margin * 2;
                else if (b.X > w + margin) b.X -= w + margin * 2;
                if (b.Y < -b.R * 2.2) SpawnBubble(b, l, w, h, false);
            }
        }
    }

    private void DrawBubbles(DrawingContext dc, double w, double h)
    {
        var pixel = ThemeService.Pixel;
        for (var l = 0; l < 3; l++)
        {
            var fill = _bubbleFill[l];
            var rim = _bubbleRim[l];
            var glint = _bubbleGlint[l];
            foreach (var b in _bubbles[l])
            {
                var alpha = Math.Clamp(Math.Min(b.Y / (h * 0.16), (h - b.Y) / (h * 0.09)), 0, 1);
                if (alpha <= 0.01) continue;
                alpha = alpha * alpha * (3 - 2 * alpha);
                var wob = Math.Sin(_time * 1.7 + b.Phase);
                var rx = b.R * (1 + wob * 0.035);
                var ry = b.R * (1 - wob * 0.035);
                dc.PushOpacity(alpha * (0.86 + 0.14 * Math.Sin(_time * 0.9 + b.Phase * 1.7)));
                if (pixel)
                {
                    var size = Math.Max(2, Math.Round(rx * 2));
                    var left = Math.Round(b.X - size / 2);
                    var top = Math.Round(b.Y - size / 2);
                    dc.DrawRectangle(fill, rim, new Rect(left, top, size, size));
                    var g = Math.Max(1, Math.Round(size * 0.2));
                    var pad = Math.Max(1, Math.Round(size * 0.18));
                    dc.DrawRectangle(glint, null, new Rect(left + pad, top + pad, g, g));
                }
                else
                {
                    dc.DrawEllipse(fill, rim, new Point(b.X, b.Y), rx, ry);
                    dc.DrawEllipse(glint, null, new Point(b.X - rx * 0.36, b.Y - ry * 0.4), rx * 0.22, ry * 0.13);
                }
                dc.Pop();
            }
        }
    }
}
