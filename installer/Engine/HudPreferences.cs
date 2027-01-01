using System.Text.Json;
namespace MCoop;

public sealed class HudTile
{
    public bool Visible {get;set;}
    public int X {get;set;} = 8;
    public int Y {get;set;}
}

public sealed class HudPreferences
{
    public static readonly string[] Widgets=["FPS","XYZ","DIRECTION","PING","ARMOR","CLOCK","CPS","KEYS",
        "DURABILITY","BLOCK","TARGET","DEATH","EFFECTS","TOTEMS","ATTACK","TNT","COUNT","SPEED","SATURATION","PLAYTIME","MEMORY","PACK","LIGHT","ARROWS"];
    public static readonly string[] Shapes=["VANILLA","PLUS","DOT","RING","CORNERS"];
    public Dictionary<string,HudTile> Tiles {get;set;} = Widgets.Select((key,i)=>(key,i))
        .ToDictionary(t=>t.key,t=>new HudTile{X=t.i<8?8:t.i<16?992:500,Y=t.i==7?970:12+t.i%8*88});
    public string Shape {get;set;}="VANILLA";
    public int Color {get;set;}
    public int Scale {get;set;}=100;
    public int Size {get;set;}=4;
    public int Gap {get;set;}=1;
    public int Zoom {get;set;}=1;
    public int ZoomKey {get;set;}=29;
    public bool Background {get;set;}=true;
    public bool Outline {get;set;}=true;
    private static readonly JsonSerializerOptions Format=new(){PropertyNamingPolicy=JsonNamingPolicy.CamelCase};
    private byte[]? original;

    private void Validate()
    {
        if(!Shapes.Contains(Shape) || Color is <0 or >5 || Scale is <75 or >175 || Scale%25!=0
            || Size is <2 or >10 || Gap<0 || Gap>=Size || Zoom is not (1 or 2 or 4 or 8) || ZoomKey is <4 or >29
            || Tiles==null || Tiles.Count!=Widgets.Length || Widgets.Any(w=>Tiles.GetValueOrDefault(w) is not {X:>=0 and <=1000,Y:>=0 and <=1000}))
            throw new IOException("Check config/mcoop-hud.json before editing.");
    }

    private static (string Path,byte[]? Data) Read(Profile p)
    {
        if(p.Game!="26.3" || p.Loader is not ("Fabric" or "NeoForge") || !Directory.Exists(p.Folder) || p.SetupIssue!=null)
            throw new IOException("Choose a Java 26.3 Fabric or NeoForge instance.");
        var folder=Path.Combine(p.Folder,"config");
        Installer.CheckDirectory(folder);
        var file=new FileInfo(Path.Combine(folder,"mcoop-hud.json"));
        if(file.LinkTarget!=null || file.Exists && (file.Length>16384 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)))
            throw new IOException("Check the HUD file.");
        return (file.FullName,file.Exists?File.ReadAllBytes(file.FullName):null);
    }

    public static HudPreferences Load(Profile p)
    {
        var (_,data)=Read(p);
        var hud=data==null?new HudPreferences():JsonSerializer.Deserialize<HudPreferences>(data,Format)
            ?? throw new IOException("Invalid HUD file");
        if(hud.Tiles is { Count:8 } && Widgets.Take(8).All(hud.Tiles.ContainsKey))
        {
            var defaults=new HudPreferences();
            foreach(var key in Widgets.Skip(8)) hud.Tiles.Add(key,defaults.Tiles[key]);
        }
        hud.Validate();
        hud.original=data;
        return hud;
    }

    // Keep each destination's original bytes for stale-file detection and backups.
    public HudPreferences WithLayout(HudPreferences layout)
    {
        layout.Validate();
        var result=(HudPreferences)MemberwiseClone();
        result.ApplyLayout(layout);
        return result;
    }

    private void ApplyLayout(HudPreferences layout)
    {
        Tiles=layout.Tiles.ToDictionary(pair=>pair.Key,pair=>new HudTile {
            X=pair.Value.X,Y=pair.Value.Y,Visible=pair.Value.Visible });
        Shape=layout.Shape;
        Color=layout.Color;
        Scale=layout.Scale;
        Size=layout.Size;
        Gap=layout.Gap;
        Zoom=layout.Zoom;
        ZoomKey=layout.ZoomKey;
        Background=layout.Background;
        Outline=layout.Outline;
    }

    public void Save(Profile p)
    {
        Validate();
        Installer.RequireClosed(p);
        var (path,data)=Read(p);
        if(!(data??[]).SequenceEqual(original??[])) throw new IOException("HUD changed in Minecraft. Reopen Tweaks to refresh.");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(this,Format);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if(data!=null) File.Copy(path,path+"."+Guid.NewGuid().ToString("N")+".bak");
        Tweaks.Atomic(path,bytes);
        original=bytes;
    }
}
