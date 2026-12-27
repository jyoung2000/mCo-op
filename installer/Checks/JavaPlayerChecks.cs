using System.Text.Json;
using MCoop;

internal sealed class JavaPlayerChecks : HttpMessageHandler
{
    private readonly Guid id = Guid.NewGuid();
    private int calls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        calls++;
        var uri = request.RequestUri!;
        string payload = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new {
            textures = new { SKIN = new { url = "https://example.org/texture/" + new string('a',64) } }
        }));
        string json = uri.Host switch {
            "api.minecraftservices.com" => JsonSerializer.Serialize(new { id = id.ToString("N"), name = "Player_1" }),
            "sessionserver.mojang.com" => JsonSerializer.Serialize(new { id = id.ToString("N"),
                properties = new[] { new { name = "textures", value = payload } } }),
            _ => throw new Exception("Unexpected network request")
        };
        return Task.FromResult(new HttpResponseMessage { Content = new StringContent(json) });
    }

    internal static async Task Run(Action<bool,string> check)
    {
        var handler = new JavaPlayerChecks();
        using var http = new HttpClient(handler);
        var players = new JavaPlayers(http);
        async Task Reject(Task operation)
        {
            try { await operation; }
            catch (IOException) { return; }
            throw new Exception("Unexpected player lookup success");
        }
        await Reject(players.Search("../bad", default));
        check(handler.calls == 0, "Reject invalid username before lookup");
        var player = await players.Search(" player_1 ", default);
        check(player == new JavaPlayer(handler.id, "Player_1"), "Canonical profile lookup");
        await Reject(players.Search("another", default));
        await Reject(players.Skin(player.Id, default));
        check(handler.calls == 3, "Reject mismatched name and external texture provider");
    }
}
