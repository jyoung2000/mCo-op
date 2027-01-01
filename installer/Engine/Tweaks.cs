using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MCoop;

public sealed record VisualPack(string Name, string Hash);
public sealed class TweakSet
{
    public Dictionary<string,string> Values { get; set; } = new();
    public VisualPack? Shader { get; set; }
    public VisualPack? Texture { get; set; }
}

public sealed class TweakPreset
{
    public bool Enabled { get; set; }
    public bool AutoKeys { get; set; } = true;
    public TweakSet Shared { get; set; } = new();
    public Dictionary<string,TweakSet> Versions { get; set; } = new();
    public TweakSet For(string game)
    {
        if (!Versions.TryGetValue(game,out var set)) Versions[game] = set = new();
        return set;
    }
}

public sealed class Tweaks
{
    public static Tweaks Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MCo-op","Tweaks"));
    private readonly string home;
    internal Tweaks(string directory) => home = directory;
    private string PresetFile => Path.Combine(home,"preset.json");
    public static readonly Dictionary<string,string> Bindings = new() {
        ["forward"]="Forward", ["back"]="Back", ["left"]="Left", ["right"]="Right",
        ["jump"]="Jump", ["sneak"]="Sneak", ["sprint"]="Sprint", ["inventory"]="Inventory",
        ["attack"]="Attack", ["use"]="Use item", ["pickItem"]="Pick block", ["drop"]="Drop item",
        ["swapOffhand"]="Swap hands", ["chat"]="Chat", ["command"]="Command", ["playerlist"]="Player list",
        ["togglePerspective"]="Perspective", ["fullscreen"]="Fullscreen",
        ["hotbar.1"]="Hotbar 1", ["hotbar.2"]="Hotbar 2", ["hotbar.3"]="Hotbar 3", ["hotbar.4"]="Hotbar 4",
        ["hotbar.5"]="Hotbar 5", ["hotbar.6"]="Hotbar 6", ["hotbar.7"]="Hotbar 7",
        ["hotbar.8"]="Hotbar 8", ["hotbar.9"]="Hotbar 9"
    };
    public static readonly Dictionary<string,int> Keys = BuildKeys();
    public static Dictionary<string,string> ProfileKeys(Profile p)
    {
        var mappings=new Dictionary<string,string> {
            ["forward"]="w",["back"]="s",["left"]="a",["right"]="d",["jump"]="space",
            ["sneak"]="left.shift",["sprint"]="left.control",["inventory"]="e",["attack"]="mouse.left",
            ["use"]="mouse.right",["pickItem"]="mouse.middle",["drop"]="q",["swapOffhand"]="f",
            ["chat"]="t",["command"]="slash",["playerlist"]="tab",["togglePerspective"]="f5",["fullscreen"]="f11"
        };
        for (int i=1;i<=9;i++) mappings["hotbar."+i]=i.ToString();
        string file=Path.Combine(p.Folder,"options.txt");
        Installer.CheckDirectory(p.Folder);
        CheckFile(file);
        if (File.Exists(file)) foreach(string line in File.ReadLines(file))
        {
            if (!line.StartsWith("key_key.") || line.IndexOf(':')<9) continue;
            var parts=line[8..].Split(':');
            string action=parts[0]=="swapHands"?"swapOffhand":parts[0];
            if (!Bindings.ContainsKey(action)) continue;
            string v=parts[1].Replace("key.keyboard.","").Replace("key.mouse.","mouse.");
            if(p.Game=="1.12.2" && int.TryParse(v,out int number))
                v=Keys.FirstOrDefault(x=>x.Value==number).Key ?? "unknown";
            mappings[action]=v;
        }
        return mappings;
    }
    public static Dictionary<string,string> ProfileSettings(Profile profile)
    {
        var values=new Dictionary<string,string>();
        string path=Path.Combine(profile.Folder,"options.txt");
        Installer.CheckDirectory(profile.Folder);
        CheckFile(path);
        if(!File.Exists(path)) return values;
        foreach(string line in File.ReadLines(path))
        {
            int split=line.IndexOf(':');
            if(split<1) continue;
            string key=line[..split], raw=line[(split+1)..];
            if(profile.Game=="1.12.2" && key=="invertMouse") key="invertYMouse";
            GameSetting.Extra.TryGetValue(key,out var extra);
            if(extra!=null && !extra.Supports(profile.Game)) continue;
            if(extra?.Max==0 || key is "exclusiveFullscreen" or "autoJump" or "bobView" or "enableVsync" or "fullscreen")
            {
                if(bool.TryParse(raw,out var flag))
                    values[key=="fullscreen"?"fullscreenModeEnabled":key]=flag?"true":"false";
                continue;
            }
            if(!double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out double number)) continue;
            double display=key switch {
                "fov"=>number*40+70,
                "gamma" or "mouseSensitivity"=>number*100,
                "renderDistance" or "maxFps"=>number,
                _ when extra!=null=>extra.Percent?number*100:number,
                _=>double.NaN
            };
            if(double.IsFinite(display)) values[key]=Math.Round(display).ToString(CultureInfo.InvariantCulture);
        }
        return values;
    }

    private static Dictionary<string,int> BuildKeys()
    {
        var keys = new Dictionary<string,int> {
            ["space"]=57,["left.shift"]=42,["left.control"]=29,["left.alt"]=56,["right.shift"]=54,
            ["right.control"]=157,["right.alt"]=184,["tab"]=15,["enter"]=28,["backspace"]=14,
            ["up"]=200,["down"]=208,["left"]=203,["right"]=205,["slash"]=53,["comma"]=51,
            ["period"]=52,["minus"]=12,["equal"]=13,["grave.accent"]=41,["caps.lock"]=58,
            ["mouse.left"]=-100,["mouse.right"]=-99,["mouse.middle"]=-98,["mouse.4"]=-97,["mouse.5"]=-96,
            ["f11"]=87,["f12"]=88,["unknown"]=0
        };
        foreach (var (row,start) in new[]{("1234567890",2),("qwertyuiop",16),("asdfghjkl",30),("zxcvbnm",44)})
            for (int i=0;i<row.Length;i++) keys[row[i].ToString()] = start+i;
        for(int i=1;i<=10;i++) keys["f"+i]=58+i;
        return keys;
    }

    public TweakPreset Load()
    {
        Installer.CheckDirectory(home);
        if (!File.Exists(PresetFile)) return new();
        CheckFile(PresetFile);
        var bytes=File.ReadAllBytes(PresetFile);
        var data = JsonSerializer.Deserialize<TweakPreset>(bytes);
        // Older saved presets used one master switch. Keep a prior opt-out.
        using var json=JsonDocument.Parse(bytes);
        if(data!=null && !json.RootElement.TryGetProperty("AutoKeys",out _)) data.AutoKeys=data.Enabled;
        return data is { Shared.Values: not null, Versions: not null } ? data : throw new IOException("Check the Tweaks preset.");
    }

    public void Save(TweakPreset data)
    {
        Installer.CheckDirectory(home);
        Directory.CreateDirectory(home);
        CheckFile(PresetFile);
        Atomic(PresetFile,JsonSerializer.SerializeToUtf8Bytes(data,new JsonSerializerOptions { WriteIndented=true }));
    }

    private static void CheckFile(string path)
    {
        var file = new FileInfo(path);
        if (file.LinkTarget != null || file.Exists && (file.Length > 4194304 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)))
            throw new IOException("Check the settings file " + file.Name);
    }

    internal static void Atomic(string path,byte[] bytes)
    {
        var temp = path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllBytes(temp,bytes); File.Move(temp,path,true); }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }

    public static string? ShaderLoader(Profile p)
    {
        if (p.Game=="1.12.2" || p.Loader is not ("Fabric" or "NeoForge" or "Forge")) return null;
        var ids=PackCatalog.ExistingIds(p,p.Mods);
        return p.Loader=="Forge" ? ids.Contains("oculus") ? "oculus" : null : ids.Contains("iris") ? "iris" : null;
    }

    private static string Hash(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(file));
    }

    private static string PackPath(Profile p,ContentKind kind,string name)
    {
        if (kind == ContentKind.Mod || name.Length > 200 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            !name.EndsWith(".zip",StringComparison.OrdinalIgnoreCase) || name.Contains(".."))
            throw new IOException("Select a pack ZIP.");
        var path = Path.Combine(PackCatalog.ContentDirectory(p,kind),name);
        if (new FileInfo(path).LinkTarget != null) throw new IOException("Linked packs cannot be shared.");
        return path;
    }

    public string PreviewFile(Profile profile,ContentKind kind,string name)
    {
        var path=PackPath(profile,kind,name);
        Installer.CheckDirectory(Path.GetDirectoryName(path)!);
        Installer.CheckDirectory(home);
        return Path.Combine(home,Hash(path)+".png");
    }

    public VisualPack Remember(Profile p,ContentKind kind,string name)
    {
        string path=PackPath(p,kind,name);
        PackCatalog.InspectArchive(path,p,kind);
        var hash=Hash(path);
        Installer.CheckDirectory(home);
        Directory.CreateDirectory(home);
        var cache=Path.Combine(home,hash+".zip");
        if (!File.Exists(cache)) CopyPack(path,cache,hash);
        return new(name,hash);
    }

    private static void CopyPack(string src,string dest,string hash)
    {
        string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.Copy(src,tmp);
            if (Hash(tmp)!=hash) throw new IOException("Pack checksum changed. Select the pack again.");
            File.Move(tmp,dest);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    private void Install(Profile p,ContentKind kind,VisualPack pack,List<string> created)
    {
        if (pack.Hash.Length!=64 || !pack.Hash.All(char.IsAsciiHexDigit)) throw new IOException("Invalid pack hash.");
        string dest=PackPath(p,kind,pack.Name);
        if (File.Exists(dest))
        {
            if (Hash(dest)!=pack.Hash) throw new IOException("A different file already uses "+pack.Name+". Choose a version override.");
            return;
        }
        var cache=Path.Combine(home,pack.Hash+".zip");
        if (!File.Exists(cache) || new FileInfo(cache).LinkTarget!=null) throw new IOException("Reselect missing "+pack.Name);
        PackCatalog.InspectArchive(cache,p,kind);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        CopyPack(cache,dest,pack.Hash);
        created.Add(dest);
    }

    private static Dictionary<string,string> Encode(TweakSet set,string game)
    {
        bool legacy=game=="1.12.2";
        var patch=new Dictionary<string,string>();
        foreach(var (key,value) in set.Values)
        {
            if (Bindings.ContainsKey(key) && Keys.TryGetValue(value,out int code))
            {
                string id=legacy && key=="swapOffhand" ? "swapHands" : key;
                patch["key_key."+id]=legacy ? code.ToString(CultureInfo.InvariantCulture) :
                    (value.StartsWith("mouse.",StringComparison.Ordinal) ? "key." : "key.keyboard.") + value;
            }
            else if(GameSetting.Extra.TryGetValue(key,out var setting))
            {
                if(!setting.Supports(game)) continue;
                if(setting.Max==0)
                {
                    if(bool.TryParse(value,out bool on))
                        patch[legacy && key=="invertYMouse"?"invertMouse":key]=on?"true":"false";
                }
                else if(int.TryParse(value,out int raw))
                {
                    int number=Math.Clamp(raw,setting.Min,setting.Max);
                    patch[key]=(setting.Percent?number/100d:number).ToString("0.####",CultureInfo.InvariantCulture);
                }
            }
            else if (key is "autoJump" or "bobView" or "enableVsync" or "fullscreenModeEnabled")
            {
                if (bool.TryParse(value,out bool enabled)) patch[key=="fullscreenModeEnabled"?"fullscreen":key]=enabled?"true":"false";
            }
            else if (int.TryParse(value,out int n))
            {
                double? result=key switch {
                    "fov" => (Math.Clamp(n,30,110)-70)/40d,
                    "gamma" or "mouseSensitivity" => Math.Clamp(n,0,100)/100d,
                    "maxFps" => Math.Clamp(n,10,260),
                    "renderDistance" => Math.Clamp(n,2,32),
                    _ => null
                };
                if(result.HasValue) patch[key]=result.Value.ToString("0.####",CultureInfo.InvariantCulture);
            }
        }
        return patch;
    }

    private static string Property(string text) => string.Concat(text.Select(c =>
        c > 126 || c=='\\' || c==' ' ? "\\u"+((int)c).ToString("x4") : c.ToString()));

    public static bool NativeBorderless(string game) =>
        Version.TryParse(game,out var v) && v.Major>=26;

    public static string DisplayChoice(string? value, string game, bool exclusive) => value switch
    {
        "windowed" or "borderless" or "exclusive" => value,
        "true" => NativeBorderless(game) && !exclusive ? "borderless" : "exclusive",
        _ => "windowed"
    };

    public string Apply(Profile p) => Apply(p,out _);

    public string Apply(Profile p,out string? warning) => Apply(p,out warning,out _);

    public string Apply(Profile p,out string? warning,out bool borderlessWindow) =>
        Apply(p,out warning,out borderlessWindow,out _);

    public string Apply(Profile p,out string? warning,out bool borderlessWindow,out bool managedDisplay)
    {
        managedDisplay=false;
        warning=null;
        borderlessWindow=false;
        var data=Load();
        var custom=data.For(p.Game);
        bool applyKeys=data.AutoKeys && (custom.Values.Keys.Any(Bindings.ContainsKey) || data.Shared.Values.Keys.Any(Bindings.ContainsKey));
        if (!data.Enabled && !applyKeys) return "Preset saved. No automatic changes.";
        if (p.SetupIssue!=null || !Directory.Exists(p.Folder)) throw new IOException("Check the selected game folder.");
        Installer.RequireClosed(p);
        Installer.CheckDirectory(p.Folder);
        string options=Path.Combine(p.Folder,"options.txt");
        CheckFile(options);
        int version=p.Game switch {"1.12.2"=>1343,"1.20.1"=>3465,"1.21.1"=>3955,"26.3"=>5023,"26.4.1"=>5141,_=>0};
        if (version==0 && !File.Exists(options)) return warning="Start this version once to create options.txt.";
        var patch=Encode(data.Shared,p.Game);
        foreach(var (k,v) in Encode(custom,p.Game)) patch[k]=v;
        foreach(string key in patch.Keys.ToArray())
            if(!(key.StartsWith("key_key.",StringComparison.Ordinal) ? applyKeys : data.Enabled)) patch.Remove(key);
        // Old boolean presets continue to manage fullscreen alone. Explicit modes also select the backend.
        const string modeKey="fullscreenModeEnabled";
        string? mode=custom.Values.GetValueOrDefault(modeKey) ?? data.Shared.Values.GetValueOrDefault(modeKey);
        if(data.Enabled && mode is ("windowed" or "borderless" or "exclusive"))
        {
            managedDisplay=true;
            borderlessWindow=mode=="borderless" && !NativeBorderless(p.Game);
            patch["fullscreen"]=mode=="windowed" || borderlessWindow ? "false" : "true";
            if(NativeBorderless(p.Game)) patch["exclusiveFullscreen"]=mode=="exclusive"?"true":"false";
        }
        // 26.3 reapplies the graphics preset after loading options, overriding the chosen distance.
        if(p.Game=="26.3" && (patch.ContainsKey("renderDistance") ||
            GameSetting.Extra.Values.Any(s=>s.Graphics && patch.ContainsKey(s.Key)))) patch["graphicsPreset"]="\"custom\"";
        var shader=data.Enabled ? custom.Shader ?? data.Shared.Shader : null;
        var texture=data.Enabled ? custom.Texture : null;
        var created=new List<string>();
        var changes=new List<(string path,byte[]? before,byte[] after)>();
        bool skipped=false;
        void Prepare(string path,Dictionary<string,string> fields,char separator)
        {
            Installer.CheckDirectory(Path.GetDirectoryName(path)!);
            CheckFile(path);
            byte[]? before=File.Exists(path)?File.ReadAllBytes(path):null;
            var encoding=separator==':' ? (Encoding)new UTF8Encoding(false,true) : Encoding.Latin1;
            string original=before==null?"":encoding.GetString(before);
            var lines=original.TrimStart('\uFEFF').Split('\n').Select(line=>line.TrimEnd('\r')).ToList();
            if (lines.Count>0 && lines[^1]=="") lines.RemoveAt(lines.Count-1);
            if (separator==':' && !lines.Any(l=>l.StartsWith("version:")) && version>0) fields["version"]=version.ToString();
            if (separator==':' && texture!=null)
            {
                var old=lines.LastOrDefault(l=>l.StartsWith("resourcePacks:"))?["resourcePacks:".Length..] ?? "[]";
                var packs=JsonSerializer.Deserialize<List<string>>(old) ?? throw new IOException("Invalid resource pack list.");
                packs.RemoveAll(name=>name.StartsWith("file/",StringComparison.Ordinal) || p.Game=="1.12.2" && name.EndsWith(".zip",StringComparison.OrdinalIgnoreCase));
                if (texture.Name!="") packs.Add((p.Game=="1.12.2"?"":"file/")+texture.Name);
                fields["resourcePacks"]=JsonSerializer.Serialize(packs);
            }
            var seen=new HashSet<string>();
            for(int i=0;i<lines.Count;i++)
            {
                int at=lines[i].IndexOf(separator);
                if (at<0) continue;
                string key=lines[i][..at].Trim();
                if (fields.TryGetValue(key,out string? value)) { lines[i]=key+separator+value; seen.Add(key); }
            }
            foreach(var (key,value) in fields) if(!seen.Contains(key)) lines.Add(key+separator+value);
            var bytes=encoding.GetBytes(string.Join(original.Contains("\r\n")?"\r\n":"\n",lines)+(original.Contains("\r\n")?"\r\n":"\n"));
            if (before==null || !bytes.SequenceEqual(before)) changes.Add((path,before,bytes));
        }
        var applied=new Stack<(string path,byte[]? before)>();
        try
        {
            if (shader!=null)
            {
                if (ShaderLoader(p) is {} loader)
                {
                    if(shader.Name!="") Install(p,ContentKind.Shader,shader,created);
                    var values=new Dictionary<string,string>{{"enableShaders",shader.Name==""?"false":"true"}};
                    if(shader.Name!="") values["shaderPack"]=Property(shader.Name);
                    Prepare(Path.Combine(p.Folder,"config",loader+".properties"),values,'=');
                }
                else skipped=true;
            }
            if (texture is {Name.Length:>0}) Install(p,ContentKind.ResourcePack,texture,created);
            if (patch.Count>0 || texture!=null) Prepare(options,patch,':');
            Installer.RequireClosed(p);
            string backup=Path.Combine(p.Folder,"mcoop-tweaks-backups",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff"));
            foreach(var item in changes)
            {
                if(item.before!=null)
                {
                    Installer.CheckDirectory(backup);
                    Directory.CreateDirectory(backup);
                    File.WriteAllBytes(Path.Combine(backup,Path.GetFileName(item.path)),item.before);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(item.path)!);
                Atomic(item.path,item.after);
                applied.Push((item.path,item.before));
            }
            if(skipped) warning="Shaders need a supported loader.";
            return warning==null ? "Saved for launch • "+p.Name : "Saved. "+warning;
        }
        catch
        {
            while(applied.TryPop(out var item))
                if(item.before==null) File.Delete(item.path); else Atomic(item.path,item.before);
            foreach(var path in created) File.Delete(path);
            throw;
        }
    }
}
