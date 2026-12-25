using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CraftDeck.Models;

namespace CraftDeck.Services;

public static class SkinService
{
    private const int MaxSkinBytes = 2 * 1024 * 1024;
    private const int MaxSkinSide = 1024;
    private const string MojangProfile = "https://sessionserver.mojang.com/session/minecraft/profile/";
    private const string ElyProfile = "https://account.ely.by/api/authlib-injector/sessionserver/session/minecraft/profile/";
    private const string MojangName = "https://api.mojang.com/users/profiles/minecraft/";
    private const string ElyNames = "https://account.ely.by/api/authlib-injector/api/profiles/minecraft";

    private static readonly int[] DefaultFace =
    {
        0x2F200D, 0x2B1E0D, 0x2F1F0F, 0x281C0B, 0x241808, 0x261A0A, 0x2B1E0D, 0x2A1D0D,
        0x2B1E0D, 0x2B1E0D, 0x2B1E0D, 0x332411, 0x422A12, 0x3F2A15, 0x2C1E0E, 0x281C0B,
        0x2B1E0D, 0xB6896C, 0xBD8E72, 0xC69680, 0xBD8B72, 0xBD8E74, 0xAC765A, 0x342512,
        0xAA7D66, 0xB4846D, 0xAA7D66, 0xAD806D, 0x9C725C, 0xBB8972, 0x9C694C, 0x9C694C,
        0xB4846D, 0xFFFFFF, 0x523D89, 0xB57B67, 0xBB8972, 0x523D89, 0xFFFFFF, 0xAA7D66,
        0x9C6346, 0xB37B62, 0xB78272, 0x6A4030, 0x6A4030, 0xBE886C, 0xA26A47, 0x805334,
        0x905E43, 0x965F40, 0x774235, 0x774235, 0x774235, 0x774235, 0x8F5E3E, 0x815339,
        0x6F452C, 0x6D432A, 0x815339, 0x815339, 0x7A4E33, 0x83553B, 0x83553B, 0x7A4E33,
    };

    private static readonly ConcurrentDictionary<string, Task<ImageSource>> Heads = new();
    private static readonly ImageSource Steve = Upscale(DefaultPixels());

    public static ImageSource Fallback => Steve;

    public static bool TryGet(Account? account, out ImageSource head)
    {
        head = Steve;
        if (account is not { IsOnline: true }) return true;
        if (!Heads.TryGetValue(Key(account), out var task) || !task.IsCompletedSuccessfully) return false;
        head = task.Result;
        return true;
    }

    public static Task<ImageSource> LoadAsync(Account? account)
    {
        if (account is not { IsOnline: true }) return Task.FromResult(Steve);
        var key = Key(account);
        var type = account.Type;
        var uuid = account.UUID;
        var name = account.Username;
        return Heads.GetOrAdd(key, _ => Task.Run(async () =>
        {
            try
            {
                var bytes = await FetchAsync(type, uuid, name);
                return bytes == null ? Steve : BuildHead(bytes) ?? Steve;
            }
            catch
            {
                return Steve;
            }
        }));
    }

    private static string Key(Account account)
    {
        var id = Hex(account.UUID);
        return account.Type + ":" + (id.Length == 32 ? id : account.Username.ToLowerInvariant());
    }

    private static string Hex(string? uuid)
    {
        if (string.IsNullOrWhiteSpace(uuid)) return "";
        var sb = new StringBuilder(32);
        foreach (var c in uuid.Trim())
        {
            if (c == '-') continue;
            if (!Uri.IsHexDigit(c)) return "";
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    private static async Task<byte[]?> FetchAsync(string type, string? uuid, string name)
    {
        var ely = type == "ElyBy";
        var id = Hex(uuid);
        if (id.Length != 32) id = await ResolveAsync(ely, name);
        if (id.Length != 32) return null;
        var skin = await SkinUrlAsync((ely ? ElyProfile : MojangProfile) + id);
        return skin == null ? null : await DownloadAsync(skin);
    }

    private static async Task<string> ResolveAsync(bool ely, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var nick = name.Trim();
        if (!ely)
        {
            using var doc = await GetJsonAsync(MojangName + Uri.EscapeDataString(nick));
            return doc != null && doc.RootElement.ValueKind == JsonValueKind.Object &&
                   doc.RootElement.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                ? Hex(id.GetString())
                : "";
        }
        using var req = new HttpRequestMessage(HttpMethod.Post, ElyNames)
        {
            Content = new StringContent(JsonSerializer.Serialize(new[] { nick }), Encoding.UTF8, "application/json"),
        };
        using var resp = await Http.Client.SendAsync(req);
        if (!resp.IsSuccessStatusCode) return "";
        await using var stream = await resp.Content.ReadAsStreamAsync();
        using var names = await JsonDocument.ParseAsync(stream);
        if (names.RootElement.ValueKind != JsonValueKind.Array || names.RootElement.GetArrayLength() == 0) return "";
        var first = names.RootElement[0];
        return first.ValueKind == JsonValueKind.Object &&
               first.TryGetProperty("id", out var found) && found.ValueKind == JsonValueKind.String
            ? Hex(found.GetString())
            : "";
    }

    private static async Task<string?> SkinUrlAsync(string url)
    {
        using var profile = await GetJsonAsync(url);
        if (profile == null || profile.RootElement.ValueKind != JsonValueKind.Object ||
            !profile.RootElement.TryGetProperty("properties", out var props) ||
            props.ValueKind != JsonValueKind.Array) return null;
        foreach (var prop in props.EnumerateArray())
        {
            if (prop.ValueKind != JsonValueKind.Object ||
                !prop.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
                name.GetString() != "textures" ||
                !prop.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.String ||
                value.GetString() is not { Length: > 0 } encoded) continue;
            try
            {
                using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("textures", out var textures) && textures.ValueKind == JsonValueKind.Object &&
                    textures.TryGetProperty("SKIN", out var skin) && skin.ValueKind == JsonValueKind.Object &&
                    skin.TryGetProperty("url", out var link) && link.ValueKind == JsonValueKind.String &&
                    link.GetString() is { Length: > 0 } raw)
                    return Https(raw);
            }
            catch (Exception ex) when (ex is FormatException or JsonException) { }
        }
        return null;
    }

    private static string Https(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp
            ? new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri.AbsoluteUri
            : url;

    private static async Task<JsonDocument?> GetJsonAsync(string url)
    {
        using var resp = await Http.Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        if (!resp.IsSuccessStatusCode) return null;
        var text = await resp.Content.ReadAsStringAsync();
        return string.IsNullOrWhiteSpace(text) ? null : JsonDocument.Parse(text);
    }

    private static async Task<byte[]?> DownloadAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        using var resp = await Http.Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
        if (!resp.IsSuccessStatusCode || resp.Content.Headers.ContentLength is > MaxSkinBytes) return null;
        await using var stream = await resp.Content.ReadAsStreamAsync();
        using var output = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            if (output.Length + read > MaxSkinBytes) return null;
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    private static ImageSource? BuildHead(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count == 0) return null;
        var frame = decoder.Frames[0];
        if (frame.PixelWidth < 64 || frame.PixelHeight < 32 ||
            frame.PixelWidth % 64 != 0 ||
            frame.PixelWidth > MaxSkinSide || frame.PixelHeight > MaxSkinSide) return null;
        var scale = frame.PixelWidth / 64;
        if (frame.PixelHeight < 16 * scale) return null;
        var source = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
        var width = source.PixelWidth;
        var height = source.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        source.CopyPixels(pixels, stride, 0);
        var hat = height >= 64 * scale;
        var face = new byte[8 * 8 * 4];
        for (var y = 0; y < 8; y++)
        for (var x = 0; x < 8; x++)
        {
            var i = ((8 + y) * scale) * stride + (8 + x) * scale * 4;
            int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2], a = pixels[i + 3];
            if (hat)
            {
                var j = ((8 + y) * scale) * stride + (40 + x) * scale * 4;
                var topA = pixels[j + 3];
                if (topA > 0)
                {
                    var inv = 255 - topA;
                    b = Math.Min(255, pixels[j] + (b * inv + 127) / 255);
                    g = Math.Min(255, pixels[j + 1] + (g * inv + 127) / 255);
                    r = Math.Min(255, pixels[j + 2] + (r * inv + 127) / 255);
                    a = Math.Min(255, topA + (a * inv + 127) / 255);
                }
            }
            var d = (y * 8 + x) * 4;
            face[d] = (byte)b;
            face[d + 1] = (byte)g;
            face[d + 2] = (byte)r;
            face[d + 3] = (byte)a;
        }
        return Upscale(face);
    }

    private static byte[] DefaultPixels()
    {
        var face = new byte[8 * 8 * 4];
        for (var i = 0; i < DefaultFace.Length; i++)
        {
            var c = DefaultFace[i];
            face[i * 4] = (byte)c;
            face[i * 4 + 1] = (byte)(c >> 8);
            face[i * 4 + 2] = (byte)(c >> 16);
            face[i * 4 + 3] = 255;
        }
        return face;
    }

    private static ImageSource Upscale(byte[] face)
    {
        const int Size = 64;
        const int Scale = 8;
        var output = new byte[Size * Size * 4];
        for (var y = 0; y < 8; y++)
        for (var x = 0; x < 8; x++)
        {
            var s = (y * 8 + x) * 4;
            for (var dy = 0; dy < Scale; dy++)
            {
                var d = ((y * Scale + dy) * Size + x * Scale) * 4;
                for (var dx = 0; dx < Scale; dx++, d += 4)
                {
                    output[d] = face[s];
                    output[d + 1] = face[s + 1];
                    output[d + 2] = face[s + 2];
                    output[d + 3] = face[s + 3];
                }
            }
        }
        var bmp = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Pbgra32, null, output, Size * 4);
        bmp.Freeze();
        return bmp;
    }
}
