using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using CraftDeck.Models;
using CraftDeck.Models.Modrinth;
using CraftDeck.Services;

namespace CraftDeck.Views;

public partial class ProjectView : UserControl
{
    private BrowseView _src = null!;
    private BrowseCard _card = null!;
    private Storyboard? _spin;
    private bool _gone;
    private bool _targetReady;

    public ProjectView() => InitializeComponent();

    internal async Task Open(BrowseView src, BrowseCard card)
    {
        _src = src;
        _card = card;
        Title.Text = card.Title;
        Author.Text = card.Author;
        Desc.Text = card.Desc;
        DlCount.Text = card.Downloads;
        FlCount.Text = card.Follows;
        UpdText.Text = card.Updated;
        CrumbType.Text = BrowseView.TLabel(src.CurrentType);
        CrumbTitle.Text = card.Title;
        if (card.Icon != null) ShowIcon(card.Icon);
        else { Letter.Text = card.Letter; CrumbLetter.Text = card.Letter; }
        BuildChips(card);
        card.PropertyChanged += OnCardChanged;
        SyncInstall();
        InitTarget();

        VersionsBusy.Visibility = Visibility.Visible;
        List<VersionRow> rows;
        try { rows = await _src.LoadVersionsAsync(card, all: true); }
        catch { rows = new(); }
        if (_gone) return;
        VersionsBusy.Visibility = Visibility.Collapsed;
        VersionRows.ItemsSource = rows;
        if (rows.Count == 0)
        {
            VersionsHint.Visibility = Visibility.Visible;
            VersionsHint.Text = "No files found.";
        }

        if (card.Hit != null) await OpenModrinth(card);
        else OpenCurseForge(card);
    }

    private void InitTarget()
    {
        _targetReady = false;
        var list = AppServices.Instances.ListAll();
        TargetBox.ItemsSource = list;
        var t = _src.Target;
        var match = t == null ? null : list.FirstOrDefault(i => i.Config.Id == t.Config.Id);
        if (match != null) TargetBox.SelectedItem = match;
        else if (list.Count > 0) TargetBox.SelectedIndex = 0;
        _targetReady = true;
    }

    private void Target_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_targetReady && TargetBox.SelectedItem is Instance inst) _src.SelectTarget(inst);
    }

    private async Task OpenModrinth(BrowseCard card)
    {
        ProjectFull? p = null;
        try { p = await ModrinthService.GetProjectAsync(card.Hit!.project_id); }
        catch { }
        if (_gone) return;
        if (p == null)
        {
            BodyHost.Children.Add(new TextBlock
            {
                Text = card.Desc,
                FontSize = 13.5,
                TextWrapping = TextWrapping.Wrap,
            });
            GalleryTab.Visibility = Visibility.Collapsed;
            return;
        }
        if (card.Icon == null && !string.IsNullOrEmpty(p.icon_url)) LoadIcon(p.icon_url);
        var lic = string.IsNullOrEmpty(p.license?.name) ? p.license?.id : p.license!.name;
        if (!string.IsNullOrEmpty(lic)) AddChip(lic.Length > 26 ? lic[..26] + "…" : lic, false);
        foreach (var el in MarkdownRender.Blocks(p.body ?? "", 940)) BodyHost.Children.Add(el);
        if (BodyHost.Children.Count == 0 && !string.IsNullOrEmpty(p.description))
            BodyHost.Children.Add(new TextBlock
            {
                Text = p.description,
                FontSize = 13.5,
                TextWrapping = TextWrapping.Wrap,
            });
        BodyHost.Children.Add(PageLink($"https://modrinth.com/{p.project_type}/{p.slug}", "View on Modrinth"));
        BuildGallery(p.gallery);
    }

    private void OpenCurseForge(BrowseCard card)
    {
        GalleryTab.Visibility = Visibility.Collapsed;
        if (!string.IsNullOrEmpty(card.Desc))
            BodyHost.Children.Add(new TextBlock
            {
                Text = card.Desc,
                FontSize = 13.5,
                TextWrapping = TextWrapping.Wrap,
            });
        if (card.Cf?.sourceUrl is { Length: > 0 } url)
            BodyHost.Children.Add(PageLink(url, "View on CurseForge"));
    }

    private TextBlock PageLink(string url, string label)
    {
        var tb = new TextBlock { Margin = new Thickness(0, 14, 0, 4) };
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            var link = new Hyperlink(new Run(label))
            {
                Foreground = (Brush)FindResource("AccentBrush"),
                TextDecorations = null,
                NavigateUri = uri,
            };
            link.RequestNavigate += (_, e) =>
            {
                MarkdownRender.OpenUrl(e.Uri.ToString());
                e.Handled = true;
            };
            tb.Inlines.Add(link);
        }
        else tb.Inlines.Add(new Run(label));
        return tb;
    }

    private void BuildChips(BrowseCard card)
    {
        if (!string.IsNullOrEmpty(card.Loader)) AddChip(card.Loader, true);
        foreach (var c in card.Cats.Take(6)) AddChip(c, false);
        AddChip(card.Cf != null ? "CurseForge" : "Modrinth", false);
    }

    private void AddChip(string text, bool accent)
    {
        var chip = new Border
        {
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(0, 0, 6, 4),
            Background = accent ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("Bg2Brush"),
            BorderBrush = (Brush)FindResource("BorderBrush"),
            BorderThickness = new Thickness(accent ? 0 : 1),
            Child = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = accent ? FontWeights.Bold : FontWeights.Normal,
                Foreground = accent
                    ? (Brush)FindResource("AccentFgBrush")
                    : (Brush)FindResource("SubtleBrush"),
            },
        };
        chip.SetResourceReference(Border.CornerRadiusProperty, "RadSwatch");
        Chips.Children.Add(chip);
    }

    private void BuildGallery(List<GalleryImage>? items)
    {
        if (items == null || items.Count == 0)
        {
            GalleryTab.Visibility = Visibility.Collapsed;
            return;
        }
        foreach (var g in items)
        {
            var tile = new Border
            {
                Width = 264,
                Height = 152,
                Margin = new Thickness(0, 0, 12, 12),
                Background = (Brush)FindResource("Bg2Brush"),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = string.IsNullOrEmpty(g.title) ? g.description : g.title,
            };
            tile.SetResourceReference(Border.CornerRadiusProperty, "RadShot");
            var open = string.IsNullOrEmpty(g.raw_url) ? g.url : g.raw_url;
            tile.MouseUp += (_, _) => MarkdownRender.OpenUrl(open);
            GalleryHost.Children.Add(tile);
            var task = BrowseCard.IconBytesAsync(g.url);
            _ = task.ContinueWith(_ =>
            {
                byte[]? bytes = null;
                try { bytes = task.IsCompletedSuccessfully ? task.Result : null; } catch { }
                if (bytes == null || _gone) return;
                Dispatcher.Invoke(() => tile.Background = new ImageBrush(BrowseCard.Decode(bytes!))
                {
                    Stretch = Stretch.UniformToFill,
                });
            }, System.Threading.Tasks.TaskScheduler.Default);
        }
    }

    private void LoadIcon(string url)
    {
        var task = BrowseCard.IconBytesAsync(url);
        _ = task.ContinueWith(_ =>
        {
            byte[]? bytes = null;
            try { bytes = task.IsCompletedSuccessfully ? task.Result : null; } catch { }
            if (bytes == null) return;
            Dispatcher.Invoke(() => ShowIcon(BrowseCard.Decode(bytes!)));
        }, System.Threading.Tasks.TaskScheduler.Default);
    }

    private void ShowIcon(BitmapImage icon)
    {
        Letter.Visibility = Visibility.Collapsed;
        IconImage.Source = icon;
        IconImage.Visibility = Visibility.Visible;
        CrumbLetter.Visibility = Visibility.Collapsed;
        CrumbIcon.Source = icon;
        CrumbIcon.Visibility = Visibility.Visible;
    }

    private void OnCardChanged(object? sender, PropertyChangedEventArgs e) =>
        Dispatcher.BeginInvoke(SyncInstall);

    private void SyncInstall()
    {
        InstallLabel.Text = _card.ActionLabel;
        var busy = _card.Installing;
        InstallBtn.IsEnabled = !busy;
        InstallSpinner.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        InstallGlyph.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        InstallGlyph.Glyph = _card.Installed ? "Check" : "Download";
        if (busy && _spin == null)
        {
            var anim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.85))
            {
                RepeatBehavior = RepeatBehavior.Forever,
            };
            ThemeService.Step(anim);
            _spin = new Storyboard();
            _spin.Children.Add(anim);
            Storyboard.SetTarget(anim, InstallSpinner);
            Storyboard.SetTargetProperty(anim,
                new PropertyPath("(UIElement.RenderTransform).(RotateTransform.Angle)"));
            _spin.Begin();
        }
        else if (!busy && _spin != null)
        {
            _spin.Stop();
            _spin = null;
        }
    }

    private async void Install_Click(object sender, RoutedEventArgs e) => await _src.InstallAsync(_card);

    private async void Version_Install(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: VersionRow row })
            await _src.InstallPinnedAsync(_card, row);
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        _gone = true;
        _card.PropertyChanged -= OnCardChanged;
        MainWindow.Main?.BackToBrowse();
    }
}
