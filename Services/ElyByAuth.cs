using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;

namespace CraftDeck.Services;

public static class ElyByAuth
{
    private const string DeviceEndpoint = "https://account.ely.by/api/oauth2/v1/devicecode";
    private const string TokenEndpoint = "https://account.ely.by/api/oauth2/v1/token";
    private const string InfoEndpoint = "https://account.ely.by/api/account/v1/info";
    private const string DeviceGrant = "urn:ietf:params:oauth:grant-type:device_code";
    private const string Scope = "account_info offline_access minecraft_server_session";
    private const string DefaultClientId = "pineconemc";

    public static async Task<AuthResult> LoginInBrowserAsync(IProgress<string>? ui = null,
        Action<string>? onCode = null, CancellationToken ct = default)
    {
        var clientId = ClientId();
        var start = Read(await Post(DeviceEndpoint, new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["scope"] = Scope,
        }, ct), DeviceEndpoint).RootElement;
        if (!start.TryGetProperty("user_code", out var codeEl))
            throw new Exception("ely.by wouldn't start the sign-in: " + Why(start));

        var userCode = codeEl.GetString()!;
        var deviceCode = start.GetProperty("device_code").GetString()!;
        var url = start.TryGetProperty("verification_uri_complete", out var vc) && vc.ValueKind == JsonValueKind.String
            ? vc.GetString()! : start.GetProperty("verification_uri").GetString()!;
        var interval = start.TryGetProperty("interval", out var iv) ? iv.GetInt32() : 5;
        var expiresIn = start.TryGetProperty("expires_in", out var ei) ? ei.GetInt32() : 900;

        onCode?.Invoke(userCode);
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            throw new Exception("Couldn't open the browser. Go to ely.by and enter the code " + userCode);
        }
        ui?.Report("Confirm the code " + userCode + " in the browser");

        var deadline = DateTime.UtcNow.AddSeconds(expiresIn);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(TimeSpan.FromSeconds(interval), ct);
            var form = new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["grant_type"] = DeviceGrant,
                ["device_code"] = deviceCode,
            };
            WithSecret(form);
            var tokens = Read(await Post(TokenEndpoint, form, ct), TokenEndpoint).RootElement;
            if (tokens.TryGetProperty("access_token", out var at))
                return await CompleteAsync(at.GetString()!, Optional(tokens, "refresh_token"), ct);

            switch (Optional(tokens, "error"))
            {
                case "authorization_pending" when DateTime.UtcNow < deadline:
                    continue;
                case "slow_down":
                    interval += 5;
                    continue;
                case "access_denied":
                    throw new Exception("The sign-in was declined in the browser.");
                case "expired_token" or "invalid_grant" or "authorization_pending":
                    throw new Exception("The code expired before the sign-in finished. Try again.");
                default:
                    throw new Exception("ely.by: " + Why(tokens));
            }
        }
    }

    public static async Task<AuthResult> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = ClientId(),
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["scope"] = Scope,
        };
        WithSecret(form);
        var el = Read(await Post(TokenEndpoint, form, ct), TokenEndpoint).RootElement;
        if (!el.TryGetProperty("access_token", out var at))
            throw new Exception("ely.by refresh failed — sign in again. " + Why(el));
        return await CompleteAsync(at.GetString()!, Optional(el, "refresh_token"), ct);
    }

    private static async Task<AuthResult> CompleteAsync(string accessToken, string? refreshToken,
        CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, InfoEndpoint);
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + accessToken);
        var resp = await Http.Client.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        var el = Read(((int)resp.StatusCode, body), InfoEndpoint).RootElement;
        if (!el.TryGetProperty("username", out var name) || !el.TryGetProperty("uuid", out var uuid))
            throw new Exception("ely.by answered without a profile: " + Cut(body));
        return new AuthResult
        {
            AccessToken = accessToken,
            UUID = uuid.GetString()!,
            Username = name.GetString()!,
            RefreshToken = refreshToken,
        };
    }

    private static string ClientId()
    {
        var id = AppServices.Settings.ElyByClientId;
        return string.IsNullOrWhiteSpace(id) ? DefaultClientId : id.Trim();
    }

    private static void WithSecret(Dictionary<string, string> form)
    {
        var secret = AppServices.Settings.ElyByClientSecret;
        if (!string.IsNullOrWhiteSpace(secret)) form["client_secret"] = secret.Trim();
    }

    private static string Optional(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static string Why(JsonElement el) =>
        Optional(el, "error") == "invalid_client"
            ? "ely.by rejected the sign-in client — register an app at account.ely.by/dev/applications/new " +
              "and put its ID in Settings → Ely.by"
            : Desc(el);

    private static string Desc(JsonElement el)
    {
        var d = Optional(el, "error_description");
        return d.Length > 0 ? d : Optional(el, "error") is { Length: > 0 } e ? e : "no reason given";
    }

    private static async Task<(int Status, string Body)> Post(string url, Dictionary<string, string> form,
        CancellationToken ct)
    {
        using var resp = await Http.Client.PostAsync(url, new FormUrlEncodedContent(form), ct);
        return ((int)resp.StatusCode, await resp.Content.ReadAsStringAsync(ct));
    }

    private static JsonDocument Read((int Status, string Body) resp, string url)
    {
        var trimmed = resp.Body.TrimStart();
        if (trimmed.Length == 0 || (trimmed[0] != '{' && trimmed[0] != '['))
            throw new Exception(new Uri(url).Host + " answered " + resp.Status +
                                (trimmed.Length == 0 ? " with an empty body" : ": " + Cut(resp.Body)));
        return JsonDocument.Parse(resp.Body);
    }

    private static string Cut(string s) => s.Length <= 220 ? s : s[..220] + "…";
}
