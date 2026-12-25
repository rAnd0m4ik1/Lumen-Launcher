using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace CraftDeck.Services;

public static class AuthlibInjector
{
    public const string AuthServer = "https://authserver.ely.by";

    private const string Version = "1.2.8";
    private const long Size = 349681;
    private const string Sha256 = "9c7f4343e6c82034958ffb48c14a2cb0c85928be7283103ce17da00c6d5a7b10";
    private const string Url =
        "https://github.com/yushijinhun/authlib-injector/releases/download/v" + Version +
        "/authlib-injector-" + Version + ".jar";

    public static string JarPath =>
        Path.Combine(AppServices.Settings.SharedDir, "authlib-injector-" + Version + ".jar");

    public static async Task EnsureAsync(IProgress<string>? ui = null, CancellationToken ct = default)
    {
        if (File.Exists(JarPath) && new FileInfo(JarPath).Length == Size) return;
        ui?.Report("Downloading the ely.by auth agent…");
        Directory.CreateDirectory(AppServices.Settings.SharedDir);
        var tmp = JarPath + ".part";
        try
        {
            var bytes = await Http.Client.GetByteArrayAsync(Url, ct);
            using var sha = SHA256.Create();
            if (Convert.ToHexString(sha.ComputeHash(bytes)).ToLowerInvariant() != Sha256)
                throw new IOException("authlib-injector checksum mismatch — the download is corrupt.");
            await File.WriteAllBytesAsync(tmp, bytes, ct);
            File.Move(tmp, JarPath, true);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new Exception("couldn't fetch the ely.by auth agent (" + ex.Message + "). " +
                                "Place authlib-injector-" + Version + ".jar in the shared folder manually.");
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }
}
