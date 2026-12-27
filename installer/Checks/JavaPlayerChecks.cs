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

        using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        var session = new LocalFriends("", ((System.Net.IPEndPoint)server.LocalEndpoint).Port, "local-test");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timeout.Token;
        var account = Guid.NewGuid();
        var pending = new FriendEntry(player.Id, player.Name, "incoming", "offline");
        foreach (var op in new[] { "list", "add", "accept" })
        {
            var task = op switch {
                "list" => session.List(ct),
                "add" => session.Add(account, player, ct),
                _ => session.Accept(account, pending, ct)
            };
            using var client = await server.AcceptTcpClientAsync(ct);
            var stream = client.GetStream();
            var length = new byte[4];
            await stream.ReadExactlyAsync(length, ct);
            var request = new byte[System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(length)];
            await stream.ReadExactlyAsync(request, ct);
            using var body = JsonDocument.Parse(request);
            var root = body.RootElement;
            check(request.Length <= 1024 && root.GetProperty("op").GetString() == op &&
                root.GetProperty("key").GetString() == "local-test", "Local session and action");
            if (op != "list") check(root.GetProperty("account").GetGuid() == account &&
                root.GetProperty("id").GetGuid() == player.Id && root.GetProperty("name").GetString() == player.Name,
                "Account and player bound to action");
            await stream.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new {
                user = "Host", account, ready = true, message = "OK", rows = new[] { pending }
            },JsonSerializerOptions.Web), ct);
            client.Close();
            var result = await task;
            check(result.Ready && result.Account == account && result.Rows.Single() == pending, "Local friend response");
        }
    }
}
