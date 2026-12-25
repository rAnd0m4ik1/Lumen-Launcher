using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CraftDeck.Controls;
using CraftDeck.Services;

namespace CraftDeck.Views;

internal sealed partial class ColorCarousel
{
    private readonly string[] _colors;
    private readonly Popup _popup;
    private readonly TextBlock _popupHex;
    private readonly string _namePrefix;
    private readonly string _previewPrefix;
    private readonly Color _fallbackColor;
    private readonly Func<string> _getHex;
    private readonly Action<string> _applyHex;
    private readonly List<(string Hex, Icon Check, Button Ring)> _swatches = new();

    private bool _sliding;
    private int _shown;
    private string _shownHex = "";

    public ColorCarousel(string[] colors, string[] labels, Canvas strip, Border[] tiles, Popup popup, TextBlock popupHex, WrapPanel palette,
        Button prev, Button next, Button paletteBtn, string namePrefix, string previewPrefix, string fallbackHex,
        Func<string> getHex, Action<string> applyHex)
    {
        _colors = colors;
        _strip = strip;
        _tiles = tiles;
        _center = tiles[2];
        _popup = popup;
        _popupHex = popupHex;
        _namePrefix = namePrefix;
        _previewPrefix = previewPrefix;
        _fallbackColor = ThemeService.TryParse(fallbackHex, out var fallback) ? fallback : Colors.White;
        _getHex = getHex;
        _applyHex = applyHex;

        BuildSwatches(palette, colors.Select((h, i) => (h, labels[i])));
        prev.Click += (_, _) => Step(-1);
        next.Click += (_, _) => Step(1);
        paletteBtn.Click += (_, _) =>
        {
            UpdateSwatches();
            _popup.IsOpen = true;
        };
    }

    public void Refresh()
    {
        Snap();
        UpdatePreview();
        UpdateSwatches();
    }

    public void CloseOnEscape(KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape || !_popup.IsOpen) return;
        _popup.IsOpen = false;
        e.Handled = true;
    }

    public void UpdateSwatches()
    {
        var current = _getHex();
        foreach (var (hex, check, ring) in _swatches)
        {
            var selected = string.Equals(hex, current, StringComparison.OrdinalIgnoreCase);
            check.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            ring.BorderThickness = new Thickness(selected ? 2 : 0);
        }
    }

    private int IndexOf(string hex) =>
        Array.FindIndex(_colors, h => string.Equals(h, hex, StringComparison.OrdinalIgnoreCase));

    private void Step(int delta)
    {
        var current = IndexOf(_getHex());
        var from = current;
        var index = current;
        if (index < 0) index = delta > 0 ? -1 : 0;
        index = (index + delta + _colors.Length) % _colors.Length;
        _applyHex(_colors[index]);
        UpdateSwatches();
        if (from < 0)
        {
            Snap();
            UpdatePreview();
            return;
        }
        Slide(delta, from, 1);
    }

    private void PickSwatch(string hex)
    {
        var from = IndexOf(_getHex());
        var to = IndexOf(hex);
        _applyHex(hex);
        UpdateSwatches();
        _popup.IsOpen = false;
        if (from < 0 || to < 0 || from == to)
        {
            Snap();
            UpdatePreview();
            return;
        }
        var forward = to > from;
        var forwardSteps = forward ? to - from : from - to;
        var backSteps = _colors.Length - forwardSteps;
        var direction = forwardSteps <= backSteps ? (forward ? 1 : -1) : (forward ? -1 : 1);
        var steps = Math.Min(forwardSteps, backSteps);
        if (steps > 1 && ThemeService.Pixel)
        {
            Snap();
            UpdatePreview();
            return;
        }
        Slide(direction, from, steps);
    }

    private string At(int index)
    {
        var n = _colors.Length;
        return _colors[((index % n) + n) % n];
    }

    private string[] StateColors(int index, string hex)
    {
        if (index >= 0)
            return new[] { At(index - 2), At(index - 1), At(index), At(index + 1), At(index + 2) };
        return new[] { _colors[^2], _colors[^1], hex, _colors[0], _colors[1] };
    }

    private void UpdatePreview()
    {
        var hex = _getHex();
        var index = IndexOf(hex);
        _shown = index;
        _shownHex = hex;
        var colors = StateColors(index, hex);
        for (var i = 0; i < _tiles.Length; i++)
            PaintTile(_tiles[i], colors[i], i == 2 ? _fallbackColor : Colors.Transparent);
        _popupHex.Text = hex;
        System.Windows.Automation.AutomationProperties.SetName(_center, "Selected " + _previewPrefix + " " + hex);
    }

    private static void PaintTile(Border tile, string hex, Color fallback)
    {
        tile.Background = new SolidColorBrush(ThemeService.TryParse(hex, out var c) ? c : fallback);
        tile.ToolTip = hex;
    }
}
