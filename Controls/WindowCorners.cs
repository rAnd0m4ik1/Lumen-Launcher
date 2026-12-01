using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using CraftDeck.Services;

namespace CraftDeck.Controls;

public static class WindowCorners
{
    private const int CornerPreference = 33;
    private const int DoNotRound = 1;
    private const int Round = 2;

    public static void Apply(Window window)
    {
        window.SourceInitialized += (_, _) => Refresh(window);
        window.StateChanged += (_, _) => Refresh(window);
    }

    public static void Refresh(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var pref = window.WindowState == WindowState.Maximized || ThemeService.Pixel ? DoNotRound : Round;
        DwmSetWindowAttribute(handle, CornerPreference, ref pref, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
