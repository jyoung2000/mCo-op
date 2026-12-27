namespace MCoop;

public static class FriendSettings
{
    // The mod consumes this once. It cannot carry a command, account token or invite authorization.
    public static string StageLaunch(Profile profile, JavaPlayer? player)
    {
        if (Read(profile).Length != 0)
            throw new IOException("This instance uses a private directory. Turn it off in Advanced to use Java Friends.");
        Installer.RequireClosed(profile);
        string directory = Path.GetDirectoryName(SettingsPath(profile))!;
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "open-friends.json");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new {
                issued = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), name = player?.Name ?? "", id = player?.Id
            }));
            File.Move(temp, path, true);
            return path;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static string SettingsPath(Profile profile)
    {
        if (profile.Game != "26.3" || Release.For(profile) == null || !Directory.Exists(profile.Folder))
            throw new IOException("Choose a supported Minecraft 26.3 profile.");
        string directory = Path.Combine(profile.Folder, "config", "dropin");
        Installer.CheckDirectory(directory);
        var file = new FileInfo(Path.Combine(directory, "friends-url.txt"));
        if (file.LinkTarget != null || file.Exists && (file.Length > 2048 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)))
            throw new IOException("Check the existing friends-url.txt before changing it.");
        return file.FullName;
    }

    public static string Read(Profile profile)
    {
        string path = SettingsPath(profile);
        return File.Exists(path) ? File.ReadAllText(path).Trim() : "";
    }

    public static string Save(Profile profile, string? value)
    {
        string path = SettingsPath(profile);
        Installer.RequireClosed(profile);
        if (value == null)
        {
            if (File.Exists(path)) File.Move(path, path + "." + Guid.NewGuid().ToString("N") + ".bak");
            return "";
        }
        string input = value.Trim();
        if (input.Length > 512 || !Uri.TryCreate(input, UriKind.Absolute, out var uri)
            || (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.Host == "127.0.0.1"))
            || uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "" || uri.AbsolutePath != "/"
            || uri.Port <= 0 || input.Any(char.IsWhiteSpace) || input.Contains('\\'))
            throw new IOException("Use a server origin like https://friends.example.org without a path or login.");
        string origin = uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, origin);
            if (File.Exists(path)) File.Replace(temp, path, temp + ".bak");
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return origin;
    }
}
