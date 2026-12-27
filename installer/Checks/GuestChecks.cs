using MCoop;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class GuestChecks
{
    internal static async Task Run(Profile profile, string root, Action<bool,string> check)
    {
        string store = Directory.CreateDirectory(Path.Combine(profile.Folder,"config","dropin","modstore")).FullName;
        using var buffer = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(buffer,System.IO.Compression.ZipArchiveMode.Create,true))
        {
            using var writer = new StreamWriter(archive.CreateEntry("META-INF/neoforge.mods.toml").Open());
            writer.WriteLine("[[mods]]\nmodId=\"fixture\"\nversion=\"1\"");
        }
        byte[] bytes = buffer.ToArray();
        string sha = Convert.ToHexStringLower(SHA512.HashData(bytes));
        string shortHash = new string('a',40);
        string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"dropin-mods 1\nfixture.jar\t{bytes.Length}\t{sha}\t{shortHash}\tfixture\t1\tpeer\t\t\n")));
        var file = Path.Combine(store,sha+".jar");
        var manifest = Path.Combine(store,hash+".json");
        void Write(string path) => File.WriteAllBytes(manifest,JsonSerializer.SerializeToUtf8Bytes(new {
            files = new[]{new{path,size=bytes.Length,sha512=sha,sha1=shortHash,modId="fixture",version="1",source="peer"}}
        }));
        var activity = new Activity(Guid.NewGuid(),"coop","Pack","neoforge","session",false,"",hash,hash);
        Write("../fixture.jar");
        try { GuestInstance.Review(profile,hash); throw new Exception("Traversal allowed"); }
        catch (IOException) { check(true,"Invalid mod path"); }
        Write("fixture.jar");
        check(GuestInstance.Review(profile,hash).Single()=="fixture.jar","Matches canonical guest manifest");
        File.WriteAllBytes(file,new byte[bytes.Length]);
        try { await GuestInstance.Create(profile,activity,root,default); throw new Exception("Bad checksum installed"); }
        catch (IOException ex) when (ex.Message.Contains("Checksum")) { check(true,"Corrupt guest jar rejected"); }
        File.WriteAllBytes(file,bytes);
        var target = await GuestInstance.Create(profile,activity,root,default);
        check(File.ReadAllBytes(Path.Combine(target,"minecraft","mods","fixture.jar")).SequenceEqual(bytes)
            && !File.Exists(Path.Combine(profile.Mods,"fixture.jar")), "Guest instance isolated");
    }
}
