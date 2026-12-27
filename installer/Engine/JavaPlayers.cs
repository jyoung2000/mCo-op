using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public sealed record JavaPlayer(Guid Id, string Name);
public sealed record JavaSkin(byte[] Png, bool Slim);

public sealed class JavaPlayers
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(12) };
    private readonly HttpClient http;
    public JavaPlayers() : this(Client) { }
    internal JavaPlayers(HttpClient http) => this.http = http;

    private async Task<byte[]> Read(string url, int maximum, CancellationToken token)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent)
            throw new IOException("No Java player found. Check the exact username.");
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new IOException("Too many lookups. Please wait a minute.");
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(maximum, token);
        return await response.Content.ReadAsByteArrayAsync(token);
    }

    public async Task<JavaPlayer> Search(string query, CancellationToken token)
    {
        string name = query.Trim();
        if (!Regex.IsMatch(name, @"\A[A-Za-z0-9_]{1,16}\z"))
            throw new IOException("Enter a Java username using letters, numbers and underscores.");
        using var profile = JsonDocument.Parse(await Read(
            "https://api.minecraftservices.com/minecraft/profile/lookup/name/" + name, 8192, token));
        var root = profile.RootElement;
        string? canonical = root.GetProperty("name").GetString();
        if (canonical == null || !name.Equals(canonical, StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParseExact(root.GetProperty("id").GetString(), "N", out var id) || id == Guid.Empty)
            throw new IOException("Could not verify this Java player.");
        return new(id, canonical);
    }

    public async Task<JavaSkin?> Skin(Guid id, CancellationToken token)
    {
        using var profile = JsonDocument.Parse(await Read(
            $"https://sessionserver.mojang.com/session/minecraft/profile/{id:N}", 65536, token));
        var root = profile.RootElement;
        if (Guid.ParseExact(root.GetProperty("id").GetString()!, "N") != id) throw new IOException("Profile changed.");
        foreach (var property in root.GetProperty("properties").EnumerateArray())
        {
            if (property.GetProperty("name").GetString() != "textures") continue;
            using var payload = JsonDocument.Parse(Convert.FromBase64String(property.GetProperty("value").GetString()!));
            if (!payload.RootElement.GetProperty("textures").TryGetProperty("SKIN", out var skin)) return null;
            var match = Regex.Match(skin.GetProperty("url").GetString() ?? "",
                @"\Ahttps?://textures\.minecraft\.net/texture/([a-f0-9]{32,64})\z");
            if (!match.Success) throw new IOException("Unrecognized skin provider.");
            bool slim = skin.TryGetProperty("metadata", out var meta) && meta.TryGetProperty("model", out var model)
                        && model.GetString() == "slim";
            byte[] png = await Read("https://textures.minecraft.net/texture/" + match.Groups[1].Value, 262144, token);
            return new(png, slim);
        }
        return null;
    }
}
