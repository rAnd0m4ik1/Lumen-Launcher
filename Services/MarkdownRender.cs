using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CraftDeck.Views;

namespace CraftDeck.Services;

public static class MarkdownRender
{
    private static readonly Regex InlineRx = new(
        @"\*\*(.+?)\*\*|\*(.+?)\*|`(.+?)`|(!?)\[(.*?)\]\((.*?)\)");
    private static readonly Regex ListRx = new(@"^(\s*)([-*+]|\d+[.)])\s+(.*)$");
    private static readonly Regex ImgOnlyRx = new(@"^!\[(.*?)\]\((.*?)\)$");
    private static readonly Regex LinkImgRx = new(@"^\[!\[(.*?)\]\((.*?)\)\]\((.*?)\)$");
    private static readonly Regex HtmlImgRx = new(@"<img[^>]*src=""([^""]+)""[^>]*>", RegexOptions.IgnoreCase);
    private static readonly Regex HtmlTagRx = new(@"<(?:br\s*/?|[^>]+)>", RegexOptions.IgnoreCase);

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    public static List<UIElement> Blocks(string text, double maxWidth)
    {
        var outBlocks = new List<UIElement>();
        var para = new List<string>();
        var code = new StringBuilder();
        var fence = "";

        void FlushPara()
        {
            foreach (var line in para) AddLine(outBlocks, line, maxWidth);
            para.Clear();
        }

        foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
        {
            var line = Clean(raw);
            if (fence.Length > 0)
            {
                if (raw.TrimStart().StartsWith(fence))
                {
                    outBlocks.Add(CodeBlock(code.ToString(), maxWidth));
                    code.Clear();
                    fence = "";
                }
                else code.AppendLine(raw.TrimStart().StartsWith("    ") ? raw[4..] : raw);
                continue;
            }
            var t = line.Trim();
            if (t.StartsWith("```") || t.StartsWith("~~~"))
            {
                FlushPara();
                fence = t[..3];
                continue;
            }
            if (t.Length == 0) { FlushPara(); continue; }
            var hash = t.TakeWhile(c => c == '#').Count();
            if (hash is >= 1 and <= 6 && t.Length > hash && t[hash] == ' ')
            {
                FlushPara();
                outBlocks.Add(new TextBlock
                {
                    Text = t[(hash + 1)..].Trim('*', ' '),
                    FontWeight = FontWeights.Bold,
                    FontSize = Math.Max(13.5, 19.5 - hash * 1.6),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, hash <= 2 ? 12 : 8, 0, 3),
                });
                continue;
            }
            if (t is { Length: >= 3 } && t.All(c => c == '-') || t is { Length: >= 3 } && t.All(c => c == '*'))
            {
                FlushPara();
                outBlocks.Add(new Border
                {
                    Height = 1,
                    Background = (Brush)Application.Current.FindResource("BorderBrush"),
                    Margin = new Thickness(0, 10, 0, 10),
                });
                continue;
            }
            var li = ListRx.Match(raw.Replace("\t", "  "));
            if (li.Success)
            {
                FlushPara();
                var indent = Math.Min(4, li.Groups[1].Value.Length / 2) * 16.0;
                var marker = li.Groups[2].Value;
                var bullet = char.IsDigit(marker[0]) ? marker : "•";
                var tb = Inline(bullet + "  " + li.Groups[3].Value, 13.5);
                tb.Margin = new Thickness(indent + 4, 1, 0, 1);
                outBlocks.Add(tb);
                continue;
            }
            if (t.StartsWith(">"))
            {
                FlushPara();
                var inner = Inline(t.TrimStart('>', ' '), 13);
                inner.Foreground = (Brush)Application.Current.FindResource("SubtleBrush");
                inner.FontStyle = FontStyles.Italic;
                outBlocks.Add(new Border
                {
                    BorderBrush = (Brush)Application.Current.FindResource("BorderBrush"),
                    BorderThickness = new Thickness(2, 0, 0, 0),
                    Padding = new Thickness(10, 2, 0, 2),
                    Margin = new Thickness(0, 3, 0, 3),
                    Child = inner,
                });
                continue;
            }
            para.Add(line);
        }
        if (fence.Length > 0 && code.Length > 0) outBlocks.Add(CodeBlock(code.ToString(), maxWidth));
        FlushPara();
        return outBlocks;
    }

    private static void AddLine(List<UIElement> blocks, string line, double maxWidth)
    {
        var t = line.Trim();
        var only = ImgOnlyRx.Match(t);
        if (only.Success) { blocks.Add(ImageBlock(only.Groups[2].Value, maxWidth)); return; }
        var badge = LinkImgRx.Match(t);
        if (badge.Success)
        {
            var img = ImageBlock(badge.Groups[2].Value, maxWidth);
            img.Margin = new Thickness(0, 4, 8, 4);
            img.Cursor = System.Windows.Input.Cursors.Hand;
            var url = badge.Groups[3].Value;
            img.MouseUp += (_, _) => OpenUrl(url);
            blocks.Add(img);
            return;
        }
        var imgRx = new Regex(@"!\[(.*?)\]\((.*?)\)");
        var last = 0;
        foreach (Match m in imgRx.Matches(t))
        {
            var text = t[last..m.Index].Trim();
            if (text.Length > 0) blocks.Add(Inline(text, 13.5));
            blocks.Add(ImageBlock(m.Groups[2].Value, maxWidth));
            last = m.Index + m.Length;
        }
        var tail = t[last..].Trim();
        if (tail.Length > 0 || last == 0) blocks.Add(Inline(tail.Length > 0 ? tail : t, 13.5));
    }

    private static UIElement CodeBlock(string text, double maxWidth)
    {
        var block = new Border
        {
            Background = (Brush)Application.Current.FindResource("Bg2Brush"),
            BorderBrush = (Brush)Application.Current.FindResource("BorderBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 6, 0, 6),
            MaxWidth = maxWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = text.TrimEnd('\n'),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
            },
        };
        block.SetResourceReference(Border.CornerRadiusProperty, "RadRing");
        return block;
    }

    private static TextBlock Inline(string s, double size)
    {
        var tb = new TextBlock
        {
            FontSize = size,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 3),
        };
        var subtle = (Brush)Application.Current.FindResource("SubtleBrush");
        var accent = (Brush)Application.Current.FindResource("AccentBrush");
        var last = 0;
        foreach (Match m in InlineRx.Matches(s))
        {
            if (m.Index > last) tb.Inlines.Add(new Run(s[last..m.Index]));
            last = m.Index + m.Length;
            if (m.Groups[1].Success)
            {
                tb.Inlines.Add(new Run(m.Groups[1].Value) { FontWeight = FontWeights.Bold });
            }
            else if (m.Groups[2].Success)
            {
                tb.Inlines.Add(new Run(m.Groups[2].Value) { FontStyle = FontStyles.Italic });
            }
            else if (m.Groups[3].Success)
            {
                tb.Inlines.Add(new Run(m.Groups[3].Value)
                {
                    FontFamily = new FontFamily("Consolas"),
                    Foreground = subtle,
                });
            }
            else if (m.Groups[4].Value == "!")
            {
            }
            else
            {
                var url = m.Groups[6].Value;
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                {
                    var link = new Hyperlink(new Run(m.Groups[5].Value.Length > 0 ? m.Groups[5].Value : url))
                    {
                        Foreground = accent,
                        TextDecorations = null,
                        NavigateUri = uri,
                    };
                    link.RequestNavigate += (_, e) => { OpenUrl(e.Uri.ToString()); e.Handled = true; };
                    tb.Inlines.Add(link);
                }
                else
                {
                    tb.Inlines.Add(new Run(m.Groups[5].Value));
                }
            }
        }
        if (last < s.Length) tb.Inlines.Add(new Run(s[last..]));
        return tb;
    }

    private static Image ImageBlock(string url, double maxWidth)
    {
        var img = new Image
        {
            MaxWidth = Math.Min(640, maxWidth),
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 6, 0, 6),
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var task = BrowseCard.IconBytesAsync(url);
        _ = task.ContinueWith(_ =>
        {
            byte[]? bytes = null;
            try { bytes = task.IsCompletedSuccessfully ? task.Result : null; } catch { }
            if (bytes == null) return;
            Application.Current.Dispatcher.Invoke(() => img.Source = BrowseCard.Decode(bytes));
        }, TaskScheduler.Default);
        return img;
    }

    private static string Clean(string line)
    {
        var s = HtmlImgRx.Replace(line, "![]($1)");
        s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        s = HtmlTagRx.Replace(s, " ");
        s = s.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">")
             .Replace("&quot;", "\"").Replace("&#39;", "'").Replace("&nbsp;", " ");
        return s;
    }
}
