using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CraftDeck.Services;

public static class ContentMatch
{
    private static readonly HashSet<string> Tags = new(StringComparer.Ordinal)
    {
        "fabric", "quilt", "forge", "neoforge", "optifine", "liteloader", "minecraft", "mc", "mod", "mods",
        "shader", "shaders", "resource", "resources", "resourcepack", "resourcepacks", "pack", "packs",
        "data", "datapack", "datapacks", "texture", "textures", "asset", "assets", "model", "models",
        "release", "snapshot", "beta", "alpha", "final", "latest", "stable", "client", "server",
        "for", "and", "the", "of", "x", "jar", "zip",
    };

    private static readonly ConcurrentDictionary<string, CacheEntry> Cache = new(StringComparer.OrdinalIgnoreCase);

    private sealed record CacheEntry(long Length, long Ticks, Entry Entry);

    public record Entry(string Path, List<HashSet<string>> Variants, HashSet<string> Aliases);

    public static List<Entry> ScanDir(string dir)
    {
        if (!Directory.Exists(dir)) return new();
        try
        {
            var list = new List<Entry>();
            foreach (var path in Directory.EnumerateFileSystemEntries(dir))
            {
                var name = Path.GetFileName(path);
                if (name.Length == 0 || name[0] == '.') continue;
                var entry = ReadEntry(path);
                if (entry != null) list.Add(entry);
            }
            return list;
        }
        catch { return new(); }
    }

    public static bool Any(string? title, string? slug, List<Entry> installed) =>
        SameAs(title, slug, installed).Count > 0;

    public static List<string> SameAs(string? title, string? slug, List<Entry> installed)
    {
        var words = new List<HashSet<string>>();
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        AddName(words, aliases, title);
        AddAlias(aliases, title);
        var bareTitle = Bracketless(title);
        if (bareTitle != title)
        {
            AddVariant(words, Words(bareTitle));
            AddAlias(aliases, bareTitle);
        }
        if (!string.IsNullOrWhiteSpace(slug))
        {
            AddAlias(aliases, slug);
            AddAlias(aliases, slug.Replace('-', ' '));
            AddVariant(words, Words(slug.Replace('-', ' ')));
            AddVariant(words, Words(slug));
            AddVariant(words, Slug(slug));
        }
        if (words.Count == 0 && aliases.Count == 0) return new();
        return installed.Where(i => IsMatch(words, aliases, i)).Select(i => i.Path).ToList();
    }

    public static void ReplaceSame(string dir, string? title, string? slug, string keep)
    {
        var full = Path.GetFullPath(keep);
        foreach (var old in SameAs(title, slug, ScanDir(dir)))
        {
            if (string.Equals(Path.GetFullPath(old), full, StringComparison.OrdinalIgnoreCase)) continue;
            try { File.Delete(old); } catch { }
        }
    }

    private static Entry? ReadEntry(string path)
    {
        var isDir = Directory.Exists(path);
        long length = 0;
        long ticks;
        try
        {
            if (isDir)
            {
                ticks = Directory.GetLastWriteTimeUtc(path).Ticks;
            }
            else
            {
                var info = new FileInfo(path);
                length = info.Length;
                ticks = info.LastWriteTimeUtc.Ticks;
            }
        }
        catch { return null; }

        var key = $"{path}|{length}|{ticks}|{(isDir ? 1 : 0)}";
        if (Cache.TryGetValue(key, out var cached)) return cached.Entry;

        var variants = new List<HashSet<string>>();
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        var stem = Path.GetFileNameWithoutExtension(path);
        AddName(variants, aliases, stem);
        if (isDir) AddName(variants, aliases, Path.GetFileName(path));
        var ext = Path.GetExtension(path);
        if (!isDir && (ext.Equals(".jar", StringComparison.OrdinalIgnoreCase) ||
                       ext.Equals(".zip", StringComparison.OrdinalIgnoreCase)))
            ReadMeta(path, variants, aliases);
        var entry = new Entry(path, variants, aliases);
        if (!isDir && length > 0) Cache[key] = new CacheEntry(length, ticks, entry);
        return entry;
    }

    private static void ReadMeta(string path, List<HashSet<string>> variants, HashSet<string> aliases)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            string? Read(string name)
            {
                var e = zip.Entries.FirstOrDefault(x =>
                    x.FullName.Replace('\\', '/').TrimStart('/').Equals(name, StringComparison.OrdinalIgnoreCase));
                if (e == null || e.Length > 262144) return null;
                using var s = e.Open();
                using var sr = new StreamReader(s, Encoding.UTF8);
                return sr.ReadToEnd();
            }

            var fabric = Read("fabric.mod.json");
            if (fabric != null) JsonMeta(fabric, variants, aliases);
            var quilt = Read("quilt.mod.json");
            if (quilt != null) QuiltMeta(quilt, variants, aliases);
            var neo = Read("META-INF/neoforge.mods.toml");
            if (neo != null) TomlMeta(neo, variants, aliases);
            var forge = Read("META-INF/mods.toml");
            if (forge != null) TomlMeta(forge, variants, aliases);
            var legacy = Read("mcmod.info");
            if (legacy != null) LegacyMeta(legacy, variants, aliases);
        }
        catch { }
    }

    private static void JsonMeta(string text, List<HashSet<string>> variants, HashSet<string> aliases)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            AddJsonStrings(root, variants, aliases);
            if (root.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object)
                AddJsonStrings(meta, variants, aliases);
            if (root.TryGetProperty("quilt_loader", out var ql) && ql.ValueKind == JsonValueKind.Object)
            {
                AddJsonStrings(ql, variants, aliases);
                if (ql.TryGetProperty("metadata", out var qm) && qm.ValueKind == JsonValueKind.Object)
                    AddJsonStrings(qm, variants, aliases);
            }
        }
        catch { }
    }

    private static void QuiltMeta(string text, List<HashSet<string>> variants, HashSet<string> aliases) =>
        JsonMeta(text, variants, aliases);

    private static void AddJsonStrings(JsonElement obj, List<HashSet<string>> variants, HashSet<string> aliases)
    {
        foreach (var key in new[] { "name", "id", "modid", "modId" })
        {
            if (!obj.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.String) continue;
            AddName(variants, aliases, v.GetString());
        }
    }

    private static void TomlMeta(string text, List<HashSet<string>> variants, HashSet<string> aliases)
    {
        foreach (Match m in Regex.Matches(text, @"(?mi)^\s*(?:modId|displayName)\s*=\s*[""']([^""']+)[""']"))
            AddName(variants, aliases, m.Groups[1].Value);
    }

    private static void LegacyMeta(string text, List<HashSet<string>> variants, HashSet<string> aliases)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in root.EnumerateArray())
                    if (item.ValueKind == JsonValueKind.Object) AddJsonStrings(item, variants, aliases);
                return;
            }
            if (root.ValueKind != JsonValueKind.Object) return;
            AddJsonStrings(root, variants, aliases);
            if (root.TryGetProperty("modList", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var item in list.EnumerateArray())
                    if (item.ValueKind == JsonValueKind.Object) AddJsonStrings(item, variants, aliases);
        }
        catch
        {
            foreach (Match m in Regex.Matches(text, @"(?i)""(?:name|modid)""\s*:\s*""([^""]+)"""))
                AddName(variants, aliases, m.Groups[1].Value);
        }
    }

    private static bool IsMatch(List<HashSet<string>> cardWords, HashSet<string> cardAliases, Entry entry)
    {
        foreach (var alias in cardAliases)
            if (entry.Aliases.Contains(alias)) return true;
        foreach (var words in cardWords)
            foreach (var variant in entry.Variants)
                if (Fits(words, variant) || Fits(variant, words)) return true;
        return false;
    }

    private static void AddName(List<HashSet<string>> variants, HashSet<string> aliases, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var name = text.Trim();
        AddVariant(variants, Words(name));
        var bare = Bracketless(name);
        if (bare != name) AddVariant(variants, Words(bare));
        AddAlias(aliases, name);
        if (bare != name) AddAlias(aliases, bare);
    }

    private static void AddAlias(HashSet<string> aliases, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var alias = Alias(text);
        if (alias.Length >= 2) aliases.Add(alias);
    }

    private static void AddVariant(List<HashSet<string>> variants, HashSet<string> words)
    {
        if (words.Count > 0) variants.Add(words);
    }

    private static string Alias(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var sb = new StringBuilder();
        foreach (var ch in text)
            if (char.IsLetter(ch)) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    private static string Bracketless(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var bare = Regex.Replace(text, @"[\[(][^\])]*[\])]", " ").Trim();
        return bare.Length == 0 ? text : bare;
    }

    private static HashSet<string> Slug(string? slug)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(slug)) return set;
        var raw = new string(slug.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (raw.Length > 0 && !Noise(raw)) set.Add(raw);
        return set;
    }

    private static bool Fits(HashSet<string> small, HashSet<string> big)
    {
        if (small.Count == 0 || !big.IsSupersetOf(small)) return false;
        foreach (var extra in big)
            if (!small.Contains(extra) && !Tags.Contains(extra)) return false;
        return true;
    }

    private static HashSet<string> Words(string? text)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text)) return set;
        var spaced = Regex.Replace(text, "(?<=[a-z0-9])(?=[A-Z])", " ");
        foreach (var raw in spaced.Split(new[] { ' ', '-', '_', '+', '.', ',', '(', ')', '[', ']', '~', '\t' },
                     StringSplitOptions.RemoveEmptyEntries))
        {
            var w = raw.ToLowerInvariant();
            if (Noise(w)) continue;
            set.Add(w);
        }
        return set;
    }

    private static bool Noise(string w) => w.Any(char.IsDigit);
}
