using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

// Older milestone jars use the release mod ID and version but contain no client menu.
internal static class ModIntegrity
{
    public static string? Problem(string path, Profile profile)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            return Problem(zip, profile.Game, profile.Loader);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            return "Damaged MCo-op metadata.";
        }
    }

    internal static string? Problem(ZipArchive zip, string game, string loader)
    {
        string Text(string name) => zip.GetEntry(name) is {} entry ? Installer.Metadata(entry) : "";
        bool HasClass(string name)
        {
            if (zip.GetEntry(name + ".class") is not { Length: >= 8 } entry) return false;
            using var stream = entry.Open();
            Span<byte> header = stackalloc byte[4];
            stream.ReadExactly(header);
            return header.SequenceEqual(new byte[] { 0xCA, 0xFE, 0xBA, 0xBE });
        }

        var manifest = Text("META-INF/MANIFEST.MF");
        if (!manifest.Split('\n', StringSplitOptions.TrimEntries).Contains($"Built-On-Minecraft: {game}"))
            return $"MCo-op build does not match Minecraft {game}.";
        var (entrypoint, metadata, config, prefix) = (game, loader) switch
        {
            (_, "Fabric") => ("fabric/DropInFabric", "fabric.mod.json", "dropin.mixins.json", "dropin"),
            ("1.21.1", "NeoForge") => ("neoforge/DropInNeoForge", "META-INF/neoforge.mods.toml", "dropin.neoforge.mixins.json", "dropin.nf"),
            ("26.3", "NeoForge") => ("neoforge/DropInNeoForge", "META-INF/neoforge.mods.toml", "dropin.mixins.json", "dropin"),
            ("1.20.1", "Forge") => ("forge/DropInForge", "META-INF/mods.toml", "dropin.forge.mixins.json", "dropin.fg"),
            ("1.12.2", "Forge") => ("forge/DropInForge", "mcmod.info", "dropin.mixins.json", "dropin"),
            ("1.12.2", "Cleanroom") => ("cleanroom/DropInCleanroom", "mcmod.info", "dropin.mixins.json", "dropin"),
            _ => throw new InvalidDataException("Unsupported loader.")
        };
        var registration = Text(metadata);
        if (!HasClass("dropin/" + entrypoint) || !Registered(registration, loader, game, config))
            return $"Missing MCo-op entry point for {loader}.";
        string root = prefix.Replace('.', '/');
        if (!HasClass(root + "/mc/menu/CoopWorldsScreen") || !HasClass(root + "/mc/DropIn") ||
            !HasClass("dropin/core/ledger/Ledger"))
            return "This build lacks the Co-op Worlds screen.";
        if (zip.GetEntry(config) == null || (loader is "Cleanroom" or "Forge" &&
            !manifest.Split('\n', StringSplitOptions.TrimEntries).Any(l =>
                l.StartsWith("MixinConfigs: ", StringComparison.Ordinal) &&
                l["MixinConfigs: ".Length..].Split(',', StringSplitOptions.TrimEntries).Contains(config))))
            return "Missing Co-op Worlds menu registration.";
        using var json = JsonDocument.Parse(Text(config));
        var obj = json.RootElement;
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty("package", out var package)
            || package.ToString() != prefix + ".mixin" || !obj.TryGetProperty("client", out var client)
            || client.ValueKind != JsonValueKind.Array)
            return "Invalid MCo-op client configuration.";
        foreach (string hook in new[] { "TitleScreenMixin", "SelectWorldScreenMixin" })
            if (!client.EnumerateArray().Any(item => item.ToString() == "mc." + hook)
                || !HasClass(root + "/mixin/mc/" + hook))
                return "Missing Co-op Worlds menu button.";
        return null;
    }

    private static bool Registered(string text, string loader, string game, string config)
    {
        if (loader == "Fabric")
        {
            using var json = JsonDocument.Parse(text);
            var root = json.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("id", out var id) && id.ToString() == "dropin" &&
                root.TryGetProperty("entrypoints", out var entries) && entries.ValueKind == JsonValueKind.Object &&
                entries.TryGetProperty("main", out var main) && main.ValueKind == JsonValueKind.Array &&
                main.EnumerateArray().Any(e => e.ToString() == "dropin.fabric.DropInFabric") &&
                root.TryGetProperty("mixins", out var mixins) && mixins.ValueKind == JsonValueKind.Array &&
                mixins.EnumerateArray().Any(e => e.ToString() == config);
        }
        if (game == "1.12.2") return Regex.IsMatch(text, "\"modid\"\\s*:\\s*\"dropin\"");
        var header = Regex.Split(text, @"(?mi)^\s*\[\[dependencies\.")[0];
        return Regex.IsMatch(header, """(?m)^\s*modId\s*=\s*["']dropin["']""") &&
            (loader != "NeoForge" || Regex.IsMatch(text, "(?m)^\\s*config\\s*=\\s*[\"']" + Regex.Escape(config) + "[\"']"));
    }
}
