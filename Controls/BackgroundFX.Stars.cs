using System.Windows;
using System.Windows.Media;
using CraftDeck.Services;

namespace CraftDeck.Controls;

public sealed partial class BackgroundFX
{
    private sealed class Star
    {
        public double X, Y, R, Phase, Twinkle, Base, Speed;
        public int Layer;
        public bool Anchor;
    }

    private sealed class Constellation
    {
        public readonly List<Star> Stars = new();
        public double Cycle, Phase, Speed;
    }

    private sealed class ShootingStar
    {
        public double X, Y, VX, VY, Life, MaxLife, Length;
    }

    private static readonly int[] StarCount = { 220, 130, 64 };
    private static readonly double[] StarRadius = { 0.5, 0.85, 1.45 };
    private static readonly double[] StarTwinkleRate = { 0.9, 1.3, 1.85 };
    private static readonly double[] StarBaseAlpha = { 0.46, 0.68, 0.9 };
    private static readonly double[] StarSpeed = { 0.25, 0.5, 0.8 };
    private static readonly (double X, double Y)[][] ConstellationShapes =
    {
        new[] { (0.00, 0.58), (0.15, 0.44), (0.33, 0.50), (0.52, 0.36), (0.70, 0.42), (0.86, 0.24), (0.98, 0.34) },
        new[] { (0.00, 0.28), (0.22, 0.74), (0.46, 0.32), (0.70, 0.76), (0.96, 0.30) },
        new[] { (0.08, 0.18), (0.40, 0.22), (0.55, 0.48), (0.28, 0.62), (0.62, 0.80), (0.92, 0.72) },
        new[] { (0.05, 0.62), (0.24, 0.36), (0.45, 0.52), (0.64, 0.24), (0.88, 0.42), (0.98, 0.16) },
        new[] { (0.10, 0.48), (0.30, 0.22), (0.52, 0.42), (0.34, 0.70), (0.58, 0.84) },
        new[] { (0.00, 0.30), (0.20, 0.50), (0.40, 0.34), (0.60, 0.60), (0.80, 0.42), (1.00, 0.66) },
    };
    private const int ConstellationMax = 6;
    private const int ShootingMax = 2;
    private const double StarPointerRange = 0.17;

    private readonly Random _starRng = new(0x57A125);
    private readonly List<Star> _stars = new();
    private readonly List<Constellation> _constellations = new();
    private readonly List<ShootingStar> _shooting = new();
    private readonly Brush[] _starCore = new Brush[3];
    private readonly Brush[] _starGlow = new Brush[3];
    private Pen _starLinkPen = new(Brushes.Transparent, 1);
    private Pen _shootPen = new(Brushes.Transparent, 1);
    private double _starNextShoot;

    private void BuildStarBrushes()
    {
        var p = ThemeService.Current;
        var c = ThemeService.TryParse(AppServices.Settings.FxColor, out var fx) ? fx : Colors.White;
        var pixel = ThemeService.Pixel;
        var core = p.Light ? Mix(c, Colors.Black, 0.8) : Mix(c, Colors.White, 0.8);
        var halo = p.Light ? c : Mix(c, Colors.White, 0.25);
        _starCore[0] = Frozen(new SolidColorBrush(Alpha(core, pixel ? (byte)0x90 : (byte)0x9A)));
        _starCore[1] = Frozen(new SolidColorBrush(Alpha(core, pixel ? (byte)0xC0 : (byte)0xCA)));
        _starCore[2] = Frozen(new SolidColorBrush(Alpha(core, pixel ? (byte)0xF0 : (byte)0xF4)));
        _starGlow[0] = Brushes.Transparent;
        _starGlow[1] = pixel ? Brushes.Transparent : MakeStarGlow(Alpha(halo, p.Light ? (byte)0x24 : (byte)0x32));
        _starGlow[2] = pixel ? Brushes.Transparent : MakeStarGlow(Alpha(halo, p.Light ? (byte)0x40 : (byte)0x62));
        var link = p.Light ? Mix(c, Colors.Black, 0.25) : Mix(c, Colors.White, 0.12);
        _starLinkPen = Frozen(new Pen(Frozen(new SolidColorBrush(Alpha(link, pixel ? (byte)0x98 : (byte)0x72))), pixel ? 1 : 0.85));
        _shootPen = Frozen(new Pen(Frozen(new SolidColorBrush(Alpha(core, pixel ? (byte)0xF0 : (byte)0xCA))), pixel ? 2 : 1.35));
    }

    private static Brush MakeStarGlow(Color col)
    {
        var g = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5,
        };
        g.GradientStops.Add(new GradientStop(col, 0));
        g.GradientStops.Add(new GradientStop(Alpha(col, (byte)(col.A * 0.35)), 0.45));
        g.GradientStops.Add(new GradientStop(Alpha(col, 0), 1));
        g.Freeze();
        return g;
    }

    private void EnsureStars()
    {
        if (!_gridDirty || ActualWidth < 1 || ActualHeight < 1) return;
        _gridDirty = false;
        var w = ActualWidth;
        var h = ActualHeight;
        _stars.Clear();
        _constellations.Clear();
        _shooting.Clear();
        for (var l = 0; l < 3; l++)
        {
            for (var i = 0; i < StarCount[l]; i++)
            {
                _stars.Add(new Star
                {
                    X = _starRng.NextDouble() * w,
                    Y = _starRng.NextDouble() * h,
                    R = StarRadius[l] * (0.68 + _starRng.NextDouble() * 0.72),
                    Phase = _starRng.NextDouble() * Math.PI * 2,
                    Twinkle = StarTwinkleRate[l] * (0.65 + _starRng.NextDouble() * 0.75),
                    Base = StarBaseAlpha[l] * (0.72 + _starRng.NextDouble() * 0.36),
                    Speed = StarSpeed[l] * (0.75 + _starRng.NextDouble() * 0.5),
                    Layer = l,
                });
            }
        }
        var boxW = Math.Min(w * 0.34, 310);
        var boxH = Math.Min(h * 0.26, 220);
        var rects = new List<(double X, double Y, double W, double H)>();
        for (var c = 0; c < ConstellationMax; c++)
        {
            double x = 0, y = 0;
            for (var attempt = 0; attempt < 30; attempt++)
            {
                x = Math.Max(0, w - boxW) * _starRng.NextDouble();
                y = Math.Max(0, h - boxH) * _starRng.NextDouble();
                var ok = true;
                foreach (var r in rects)
                {
                    if (x + boxW + 16 < r.X || x > r.X + r.W + 16 || y + boxH + 16 < r.Y || y > r.Y + r.H + 16) continue;
                    ok = false;
                    break;
                }
                if (ok) break;
            }
            rects.Add((x, y, boxW, boxH));
            var shape = ConstellationShapes[c % ConstellationShapes.Length];
            var group = new Constellation
            {
                Phase = _starRng.NextDouble() * Math.PI * 2,
                Speed = 0.85 + _starRng.NextDouble() * 0.55,
            };
            foreach (var pt in shape)
            {
                var star = new Star
                {
                    X = x + pt.X * boxW,
                    Y = y + pt.Y * boxH,
                    R = 2.05 + _starRng.NextDouble() * 1.35,
                    Phase = _starRng.NextDouble() * Math.PI * 2,
                    Twinkle = 1.45 + _starRng.NextDouble() * 0.9,
                    Base = 1.0,
                    Speed = StarSpeed[2],
                    Layer = 2,
                    Anchor = true,
                };
                _stars.Add(star);
                group.Stars.Add(star);
            }
            _constellations.Add(group);
        }
        _starNextShoot = _time + 1.1 + _starRng.NextDouble() * 2.4;
    }

    private void StepStars(double dt)
    {
        _time += dt;
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 1 || h < 1) return;
        EnsureStars();
        var target = _pointerActive ? _pointer : new Point(w * 0.5, h * 0.42);
        var ease = 1 - Math.Pow(0.0025, dt);
        _eased.X += (target.X - _eased.X) * ease;
        _eased.Y += (target.Y - _eased.Y) * ease;
        foreach (var group in _constellations)
            group.Cycle += dt * group.Speed;
        if (_time >= _starNextShoot)
        {
            if (_shooting.Count < ShootingMax) SpawnShooting(w, h);
            _starNextShoot = _time + 3.4 + _starRng.NextDouble() * 5.6;
        }
        for (var i = _shooting.Count - 1; i >= 0; i--)
        {
            var s = _shooting[i];
            s.Life += dt;
            s.X += s.VX * dt;
            s.Y += s.VY * dt;
            if (s.Life >= s.MaxLife || s.X < -s.Length - 30 || s.X > w + s.Length + 30 || s.Y > h + s.Length + 30)
                _shooting.RemoveAt(i);
        }
    }

    private void SpawnShooting(double w, double h)
    {
        var dir = _starRng.NextDouble() < 0.5 ? -1 : 1;
        var angle = 0.28 + _starRng.NextDouble() * 0.38;
        var speed = Math.Max(190, Math.Min(w, h) * (0.52 + _starRng.NextDouble() * 0.34));
        var sx = dir > 0
            ? w * (0.02 + _starRng.NextDouble() * 0.25)
            : w * (0.98 - _starRng.NextDouble() * 0.25);
        var sy = h * (0.04 + _starRng.NextDouble() * 0.36);
        _shooting.Add(new ShootingStar
        {
            X = sx,
            Y = sy,
            VX = dir * Math.Cos(angle) * speed,
            VY = Math.Sin(angle) * speed,
            Life = 0,
            MaxLife = 1.05 + _starRng.NextDouble() * 0.7,
            Length = Math.Max(48, Math.Min(w, h) * (0.10 + _starRng.NextDouble() * 0.07)),
        });
    }

    private void DrawStars(DrawingContext dc, double w, double h)
    {
        if (_stars.Count == 0) return;
        var pixel = ThemeService.Pixel;
        var d = Math.Min(w, h);
        foreach (var group in _constellations)
        {
            for (var k = 0; k < group.Stars.Count - 1; k++)
            {
                var a = group.Stars[k];
                var b = group.Stars[k + 1];
                var pulse = 0.14 + 0.56 * Math.Pow(0.5 + 0.5 * Math.Sin(group.Cycle - k * 0.72 + group.Phase), 2);
                dc.PushOpacity(pulse);
                if (pixel)
                    dc.DrawLine(_starLinkPen, new Point(Snap(a.X), Snap(a.Y)), new Point(Snap(b.X), Snap(b.Y)));
                else
                    dc.DrawLine(_starLinkPen, new Point(a.X, a.Y), new Point(b.X, b.Y));
                dc.Pop();
            }
        }
        for (var layer = 0; layer < 3; layer++)
        {
            var core = _starCore[layer];
            var glow = _starGlow[layer];
            foreach (var s in _stars)
            {
                if (s.Layer != layer) continue;
                var near = 0.0;
                if (_pointerActive)
                {
                    var dx = s.X - _eased.X;
                    var dy = s.Y - _eased.Y;
                    near = Math.Clamp(1 - Math.Sqrt(dx * dx + dy * dy) / (StarPointerRange * d), 0, 1);
                }
                var tw = 0.5 + 0.5 * Math.Sin(_time * s.Twinkle + s.Phase);
                var bright = Math.Clamp(s.Base * (0.42 + 0.58 * tw) + near * (s.Anchor ? 0.42 : 0.55), 0.05, 1);
                var r = s.R * (1 + near * (s.Anchor ? 0.35 : 0.65));
                dc.PushOpacity(bright);
                if (pixel)
                {
                    var x = Snap(s.X);
                    var y = Snap(s.Y);
                    var half = Math.Max(0.5, Math.Round(r));
                    dc.DrawRectangle(core, null, new Rect(x - half, y - half, half * 2, half * 2));
                    if (s.Anchor || near > 0.25)
                    {
                        dc.PushOpacity(0.45);
                        var arm = half * 2;
                        dc.DrawRectangle(core, null, new Rect(Math.Round(x - arm), Math.Round(y - 0.5), arm * 2, 1));
                        dc.DrawRectangle(core, null, new Rect(Math.Round(x - 0.5), Math.Round(y - arm), 1, arm * 2));
                        dc.Pop();
                    }
                }
                else
                {
                    if (layer == 2)
                        dc.DrawEllipse(glow, null, new Point(s.X, s.Y), r * (s.Anchor ? 5.4 : 4.6), r * (s.Anchor ? 5.4 : 4.6));
                    else if (layer == 1)
                        dc.DrawEllipse(glow, null, new Point(s.X, s.Y), r * 2.9, r * 2.9);
                    dc.DrawEllipse(core, null, new Point(s.X, s.Y), r, r);
                }
                dc.Pop();
            }
        }
        foreach (var s in _shooting)
        {
            var pct = Math.Clamp(s.Life / s.MaxLife, 0, 1);
            var env = Math.Sin(Math.PI * pct);
            if (env <= 0.01) continue;
            var speed = Math.Sqrt(s.VX * s.VX + s.VY * s.VY);
            if (speed < 0.01) continue;
            var len = s.Length * Math.Min(1, s.Life * 4.5);
            var head = new Point(s.X, s.Y);
            var tail = new Point(s.X - s.VX / speed * len, s.Y - s.VY / speed * len);
            dc.PushOpacity(env * 0.92);
            if (pixel)
            {
                dc.DrawLine(_shootPen, new Point(Snap(tail.X), Snap(tail.Y)), new Point(Snap(head.X), Snap(head.Y)));
                dc.DrawRectangle(_starCore[2], null, new Rect(Snap(s.X) - 1, Snap(s.Y) - 1, 2, 2));
            }
            else
            {
                dc.DrawLine(_shootPen, tail, head);
                dc.DrawEllipse(_starGlow[2], null, head, 8.5, 8.5);
                dc.DrawEllipse(_starCore[2], null, head, 1.7, 1.7);
            }
            dc.Pop();
        }
    }
}
