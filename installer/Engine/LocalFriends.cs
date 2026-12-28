using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace MCoop;

public sealed record FriendEntry(Guid Id, string Name, string Relation, string State);
public sealed record FriendPack(string Provider, string Project, string Version, string Loader);
public sealed record Activity(Guid Id, string State, string Pack, string Loader, string Session, bool Asks,
    string Progress, string Ready, string Hash, FriendPack? Release = null, string Game = "26.3", string? WorldName = null);
public sealed record FriendList(string User, Guid Account, string Message, bool Ready, FriendEntry[] Rows,
    Activity[]? Activity = null);

public sealed class LocalFriends
{
    private sealed record Endpoint(string Folder, int Port, string Key);
    private readonly Endpoint endpoint;
    internal LocalFriends(string folder, int port, string key) => endpoint = new(folder, port, key);

    public static LocalFriends? Find(Profile profile)
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MCo-op-Friends");
        if (!Directory.Exists(directory)) return null;
        foreach (string path in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                if (!int.TryParse(Path.GetFileNameWithoutExtension(path), out int pid)) continue;
                var file = new FileInfo(path);
                if (file.Length > 8192 || file.LinkTarget != null) continue;
                using var process = Process.GetProcessById(pid);
                if (process.HasExited || process.StartTime.ToUniversalTime() > file.LastWriteTimeUtc) continue;
                var item = JsonSerializer.Deserialize<Endpoint>(File.ReadAllBytes(path), JsonSerializerOptions.Web);
                if (item is { Port: > 0 and < 65536, Key.Length: 64, Folder: not null }
                    && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(profile.Folder)),
                        item.Folder, StringComparison.OrdinalIgnoreCase))
                    return new(item.Folder, item.Port, item.Key);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or InvalidOperationException or System.ComponentModel.Win32Exception or JsonException) { }
        }
        return null;
    }

    public Task<FriendList> List(CancellationToken token) => Send("list", null, null, token);
    public Task<FriendList> Add(Guid account, JavaPlayer player, CancellationToken token)
        => Send("add", account, player, token);
    public Task<FriendList> Accept(Guid account, FriendEntry entry, CancellationToken token)
        => entry.Relation == "incoming" ? Send("accept", account, new(entry.Id, entry.Name), token)
            : throw new InvalidOperationException("Invitation no longer available.");

    public Task<FriendList> Action(Guid account, FriendEntry entry, string op, string value, CancellationToken token)
        => entry.Relation == "friend" ? Send(op, account, new(entry.Id, entry.Name), token, value)
            : throw new InvalidOperationException("Friend unavailable.");

    private async Task<FriendList> Send(string op, Guid? account, JavaPlayer? target, CancellationToken token, string? value = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(op == "list" ? 4 : 24));
        var ct = timeout.Token;
        using var client = new TcpClient(AddressFamily.InterNetwork);
        await client.ConnectAsync(IPAddress.Loopback, endpoint.Port, ct);
        using var stream = client.GetStream();
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(new {
            key = endpoint.Key, op, account, name = target?.Name, id = target?.Id, value
        });
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        await stream.WriteAsync(length, ct);
        await stream.WriteAsync(data, ct);
        using var reply = new MemoryStream();
        var buffer = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(buffer, ct)) > 0)
        {
            if (reply.Length + count > 1048576) throw new IOException("Invalid Friends response.");
            reply.Write(buffer, 0, count);
        }
        return JsonSerializer.Deserialize<FriendList>(reply.ToArray(), JsonSerializerOptions.Web)
            is { User: not null, Rows: not null, Message: not null } result
            ? result : throw new IOException("Friends disconnected.");
    }
}
