using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CraftDeck.Models;
using CraftDeck.Services;

namespace CraftDeck.Controls;

public class SkinHead : Image
{
    public static readonly DependencyProperty AccountProperty = DependencyProperty.Register(
        nameof(Account), typeof(Account), typeof(SkinHead),
        new PropertyMetadata(null, OnAccountChanged));

    public SkinHead()
    {
        Source = SkinService.Fallback;
        Stretch = Stretch.Uniform;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
    }

    public Account? Account
    {
        get => (Account?)GetValue(AccountProperty);
        set => SetValue(AccountProperty, value);
    }

    private static void OnAccountChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((SkinHead)d).Load((Account?)e.NewValue);

    private async void Load(Account? account)
    {
        Source = SkinService.Fallback;
        if (SkinService.TryGet(account, out var head))
        {
            Source = head;
            return;
        }
        var dispatcher = Dispatcher;
        try
        {
            var loaded = await SkinService.LoadAsync(account).ConfigureAwait(false);
            if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return;
            _ = dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(Account, account)) Source = loaded;
            });
        }
        catch { }
    }
}
