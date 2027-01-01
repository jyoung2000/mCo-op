using MCoop;
using System.IO.Compression;
using System.Text;
internal static class TweakChecks
{
    public static void Run(string root,Action<bool,string> check,Action<Action,string> reject)
    {
        string Dir(string path)=>Directory.CreateDirectory(Path.Combine(root,path)).FullName;
        var engine=new Tweaks(Dir("shared tweaks"));
        var fabric=new Profile("Prism","First",Dir("tweaks-first"),"26.3","Fabric","0.20.1");
        var forge=fabric with {Folder=Dir("tweaks-forge"),Game="1.20.1",Loader="Forge"};
        var legacy=forge with {Folder=Dir("tweaks-legacy"),Game="1.12.2"};
        var modes=new Tweaks(Dir("display preferences"));
        var display=new TweakPreset { Enabled=true };
        foreach(string game in new[]{"1.12.2","1.20.1","1.21.1","26.3","26.4.1"})
        {
            var target=fabric with { Game=game,Folder=Dir("mode-"+game) };
            bool modern=game.StartsWith("26.");
            foreach(string mode in new[]{"exclusive","borderless","windowed","true","false"})
            {
                display.Shared.Values["fullscreenModeEnabled"]=mode;
                modes.Save(display);
                modes.Apply(target,out _,out bool frame,out bool managed);
                check(managed==(mode is "exclusive" or "borderless" or "windowed"),"Explicit display choice");
                string[] lines=File.ReadAllLines(Path.Combine(target.Folder,"options.txt"));
                bool full=mode is "exclusive" or "true" || (modern && mode=="borderless");
                check(frame==(!modern && mode=="borderless") &&
                    lines.Contains("fullscreen:"+(full?"true":"false")) &&
                    (modern ? lines.Contains("exclusiveFullscreen:"+(mode=="exclusive"?"true":"false")) :
                        !lines.Any(l=>l.StartsWith("exclusiveFullscreen:"))),game+" display "+mode);
            }
        }
        string options=Path.Combine(fabric.Folder,"options.txt");
        string original="version:5023\r\nresourcePacks:[\"fabric\",\"file/Old.zip\"]\r\nkey_key.jump:key.keyboard.space\r\nunknown:leave:alone\r\n";
        File.WriteAllText(options,original);
        engine.Apply(fabric);
        check(File.ReadAllText(options)==original,"Tweaks default to off");
        File.WriteAllText(options,"fov:0.375\nmouseSensitivity:0.37\ngamma:0.81\nrenderDistance:19\nmaxFps:80\nfullscreen:true\nbobView:false\nautoJump:true\nenableVsync:false\n");
        var settings=Tweaks.ProfileSettings(fabric);
        check(settings["fov"]=="85" && settings["gamma"]=="81" && settings["mouseSensitivity"]=="37" &&
            settings["renderDistance"]=="19" && settings["maxFps"]=="80" && settings["fullscreenModeEnabled"]=="true" &&
            settings["bobView"]=="false" && settings["autoJump"]=="true" && settings["enableVsync"]=="false",
            "Settings reflect Minecraft values before opting in");
        File.WriteAllText(options,original);
        void Zip(Profile p,string folder,string name,params (string path,string value)[] entries)
        {
            string dest=Directory.CreateDirectory(Path.Combine(p.Folder,folder)).FullName;
            using var file=ZipFile.Open(Path.Combine(dest,name),ZipArchiveMode.Create);
            foreach(var entry in entries)
            {
                using var writer=new StreamWriter(file.CreateEntry(entry.path).Open());
                writer.Write(entry.value);
            }
        }
        Zip(fabric,"mods","iris.jar",("fabric.mod.json","{\"id\":\"iris\"}"));
        Zip(forge,"mods","oculus.jar",("META-INF/mods.toml","[[mods]]\nmodId=\"oculus\""));
        Zip(fabric,"shaderpacks","Soft Light.zip",("shaders/color.fsh","test"));
        Zip(fabric,"resourcepacks","Test.zip",("pack.mcmeta","{\"pack\":{}}"),("assets/demo/test","test"));
        const string java="JDK_JAVA_OPTIONS";
        var start=new System.Diagnostics.ProcessStartInfo("prismlauncher.exe");
        start.Environment[java]="-Xms128m";
        var request=new LaunchRequest(start,true,"Prism Launcher");
        ClientLauncher.ConfigureGraphics(forge,request);
        ClientLauncher.ConfigureGraphics(fabric,request with {Direct=false});
        ClientLauncher.ConfigureGraphics(fabric with {Folder=Dir("no-iris")},request);
        check(start.Environment[java]=="-Xms128m","Skip older versions, indirect launches and instances without Iris");
        ClientLauncher.ConfigureGraphics(fabric with {Folder=Dir("no-iris")},request,true);
        check(start.Environment[java]=="-Xms128m -Dmax.bg.threads=1","Managed 26.3 display startup");
        start.Environment[java]="-Xms128m";
        ClientLauncher.ConfigureGraphics(fabric,request);
        ClientLauncher.ConfigureGraphics(fabric,request);
        check(start.Environment[java]=="-Xms128m -Dmax.bg.threads=1","Serialize 26.3 Iris background compilation once per process");
        start.Environment[java]="-Dmax.bg.threads=3";
        ClientLauncher.ConfigureGraphics(fabric,request);
        check(start.Environment[java]=="-Dmax.bg.threads=3","Respect explicit thread limits");

        var all=new TweakPreset { Enabled=true };
        var other=fabric with {Folder=Dir("all-tweaks")};
        check(GameSetting.Extra.Count==68,"68 additional options besides the nine basics");
        foreach(var setting in GameSetting.Extra.Values)
            all.Shared.Values[setting.Key]=setting.Max==0?(setting.Default==0?"true":"false"):
                (setting.Percent?61:setting.Max).ToString();
        engine.Save(all);
        engine.Apply(other);
        var actual=Tweaks.ProfileSettings(other);
        foreach(var (key,value) in all.Shared.Values)
            check(actual.GetValueOrDefault(key)==value,"Round-trip "+key);
        var oldProfile=legacy with { Folder=Dir("legacy-tweaks") };
        engine.Apply(oldProfile);
        string oldText=File.ReadAllText(Path.Combine(oldProfile.Folder,"options.txt"));
        check(!oldText.Contains("toggleSprint:") && !oldText.Contains("toggleAttack:") &&
            oldText.Contains("invertMouse:true") && oldText.Contains("soundCategory_music:0.61"),
            "Legacy version compatibility for controls and volumes");
        engine.Save(new());
        var preset=engine.Load();
        preset.Enabled=true;
        preset.Shared.Values=new() { ["jump"]="r",["sprint"]="left.control",["attack"]="mouse.left",
            ["fov"]="90",["autoJump"]="false",["gamma"]="90",["swapOffhand"]="f" };
        preset.For("26.3").Values["jump"]="g";
        preset.Shared.Shader=engine.Remember(fabric,ContentKind.Shader,"Soft Light.zip");
        check(Path.GetFileName(engine.PreviewFile(fabric,ContentKind.Shader,"Soft Light.zip"))==preset.Shared.Shader.Hash+".png",
            "Installed preview uses the pack content hash");
        preset.For("26.3").Texture=engine.Remember(fabric,ContentKind.ResourcePack,"Test.zip");
        engine.Save(preset);
        engine.Apply(fabric);
        var result=File.ReadAllText(options);
        check(result.Contains("key_key.jump:key.keyboard.g") && result.Contains("fov:0.5") &&
            result.Contains("gamma:0.9") && result.Contains("unknown:leave:alone"),"Version override and safe merge");
        check(result.Contains("resourcePacks:[\"fabric\",\"file/Test.zip\"]"),"Preserves built-in resources");
        check(!result.Contains("graphicsPreset:"),"Unmanaged render distance leaves graphics preset alone");
        var backup=Path.Combine(fabric.Folder,"mcoop-tweaks-backups");
        check(File.ReadAllText(Directory.GetFiles(backup,"options.txt",SearchOption.AllDirectories).Single())==original,"Original settings backed up");
        engine.Apply(fabric);
        check(Directory.GetDirectories(backup).Length==1,"No duplicate writes");
        check(File.ReadAllText(Path.Combine(fabric.Folder,"config","iris.properties")).Contains(@"shaderPack=Soft\u0020Light.zip"),"Iris selection");
        engine.Apply(forge);
        check(File.ReadAllText(Path.Combine(forge.Folder,"options.txt")).Contains("key_key.jump:key.keyboard.r") &&
            File.Exists(Path.Combine(forge.Folder,"shaderpacks","Soft Light.zip")) &&
            File.ReadAllText(Path.Combine(forge.Folder,"config","oculus.properties")).Contains("enableShaders=true"),"Shared shader with Oculus");
        engine.Apply(legacy,out var warning);
        check(warning!=null,"Missing shader support reported for batch saves");
        var old=File.ReadAllText(Path.Combine(legacy.Folder,"options.txt"));
        check(Tweaks.ProfileKeys(legacy)["jump"]=="r" && Tweaks.ProfileKeys(legacy)["swapOffhand"]=="f" &&
            Tweaks.ProfileKeys(forge)["jump"]=="r","Keycap labels reflect legacy and modern bindings");
        check(old.Contains("key_key.jump:19") && old.Contains("key_key.attack:-100") &&
            old.Contains("key_key.swapHands:33") && !Directory.Exists(Path.Combine(legacy.Folder,"shaderpacks")),"Legacy keys without unsupported shader changes");
        preset.For("26.3").Shader=new VisualPack("","");
        preset.For("26.3").Texture=new VisualPack("","");
        preset.Shared.Values["renderDistance"]="6";
        preset.For("26.3").Values["attack"]="mouse.5";
        engine.Save(preset);
        new Tweaks(Dir("shared tweaks")).Apply(fabric);
        check(File.ReadAllText(options).Contains("resourcePacks:[\"fabric\"]") &&
            File.ReadAllText(Path.Combine(fabric.Folder,"config","iris.properties")).Contains("enableShaders=false") &&
            Tweaks.ProfileKeys(fabric)["attack"]=="mouse.5" && Tweaks.ProfileSettings(fabric)["fov"]=="90",
            "Reloaded preset disables shaders, restores default textures and applies mouse binding");
        check(File.ReadAllText(options).Contains("graphicsPreset:\"custom\"") && Tweaks.ProfileSettings(fabric)["renderDistance"]=="6",
            "Managed 26.3 distance survives graphics preset application");
        engine.Apply(forge);
        check(!File.ReadAllText(Path.Combine(forge.Folder,"options.txt")).Contains("graphicsPreset:"),
            "Older games retain their graphics configuration");
        preset.For("26.3").Shader=null;
        preset.For("26.3").Texture=engine.Remember(fabric,ContentKind.ResourcePack,"Test.zip");
        engine.Save(preset);
        engine.Apply(fabric);
        check(File.ReadAllText(Path.Combine(fabric.Folder,"config","iris.properties")).Contains("enableShaders=true") &&
            File.ReadAllText(options).Contains("file/Test.zip"),"Restore shared shader and per-version texture");
        string logs=Directory.CreateDirectory(Path.Combine(fabric.Folder,"logs")).FullName;
        using(File.Create(Path.Combine(logs,"latest.log"))) reject(()=>engine.Apply(fabric),"Changed running profile");
        File.WriteAllText(Path.Combine(forge.Folder,"shaderpacks","Soft Light.zip"),"other");
        reject(()=>engine.Apply(forge),"Clobbered unrelated shader");
        preset.Enabled=false;
        check(preset.AutoKeys,"New presets enable saved keys by default");
        engine.Save(preset);
        File.WriteAllText(options,original);
        engine.Apply(fabric);
        var onlyKeys=File.ReadAllLines(options);
        check(onlyKeys.Contains("key_key.jump:key.keyboard.g") && onlyKeys.Where(line=>!line.StartsWith("key_key."))
            .SequenceEqual(original.Split("\r\n",StringSplitOptions.RemoveEmptyEntries).Where(line=>!line.StartsWith("key_key."))),
            "Keybinds apply independently");
        preset.AutoKeys=false;
        engine.Save(preset);
        File.WriteAllText(options,original);
        engine.Apply(fabric);
        check(File.ReadAllText(options)==original,"Opt out stops shared changes");
        var settingsOnly=new TweakPreset{ Enabled=true,AutoKeys=false };
        settingsOnly.Shared.Values["jump"]="r";
        settingsOnly.Shared.Values["bobView"]="false";
        engine.Save(settingsOnly);
        engine.Apply(fabric);
        check(File.ReadAllLines(options).Contains("key_key.jump:key.keyboard.space") &&
            File.ReadAllLines(options).Contains("bobView:false"),"Pausing keybinds still applies managed settings");
        var layout=HudPreferences.Load(fabric);
        check(layout.Tiles.Count==24 && layout.Tiles.Values.All(t=>!t.Visible),"All 24 HUD widgets default off");
        var stale=HudPreferences.Load(fabric);
        layout.Tiles["XYZ"].Visible=true;
        layout.Tiles["XYZ"].X=614;
        layout.Shape="RING";
        layout.Save(fabric);
        check(HudPreferences.Load(fabric).Tiles["XYZ"] is {Visible:true,X:614},"Persistent HUD position");
        reject(()=>stale.Save(fabric),"Changed in game");
        reject(()=>HudPreferences.Load(legacy),"Unsupported HUD profile");
        var originalLayout=new HudPreferences();
        foreach(var key in HudPreferences.Widgets.Skip(8)) originalLayout.Tiles.Remove(key);
        originalLayout.Tiles["KEYS"].Visible=true;
        originalLayout.Tiles["KEYS"].X=417;
        File.WriteAllText(Path.Combine(fabric.Folder,"config","mcoop-hud.json"),
            System.Text.Json.JsonSerializer.Serialize(originalLayout,System.Text.Json.JsonSerializerOptions.Web));
        var migrated=HudPreferences.Load(fabric);
        check(migrated.Tiles.Count==24 && migrated.Tiles["KEYS"] is {Visible:true,X:417} &&
            HudPreferences.Widgets.Skip(8).All(key=>!migrated.Tiles[key].Visible),"Upgrade eight-widget HUD layout");
        var copied=migrated.WithLayout(layout);
        copied.Tiles["XYZ"].X=222;
        check(layout.Tiles["XYZ"].X==614 && copied.Shape=="RING","Copied HUD layouts are independent");
        copied.Save(fabric);
        check(HudPreferences.Load(fabric).Tiles["XYZ"].X==222,"HUD copy retains destination file guard");
        var prior=new Tweaks(Dir("previous-preset"));
        File.WriteAllText(Path.Combine(Dir("previous-preset"),"preset.json"),"{\"Enabled\":false}");
        check(!prior.Load().AutoKeys,"Previous opt-out preserved");
    }
}
