namespace MCoop;

// Values in the existing preset are percentages, whole numbers or booleans.
// Keep the UI and options.txt allowlist together so unsupported fields stay untouched.
public sealed record GameSetting(string Section,string Key,string Title,int Default=0,
    int Max=0,int Min=0,bool Percent=false,int Since=12,bool Graphics=false)
{
    public bool Supports(string game) => game switch {
        "26.3"=>true,"1.21.1"=>Since<=21,"1.20.1"=>Since<=20,"1.12.2"=>Since<=12,_=>false
    };
    public static readonly Dictionary<string,GameSetting> Extra=Create().ToDictionary(s=>s.Key);

    private static IEnumerable<GameSetting> Create()
    {
        string section="Controls";
        GameSetting Flag(string key,string title,bool enabled=false,int since=12,bool graphics=false)
            =>new(section,key,title,enabled?1:0,Since:since,Graphics:graphics);
        GameSetting Pct(string key,string title,int value=100,int since=12)
            =>new(section,key,title,value,100,Percent:true,Since:since);
        yield return Flag("toggleSprint","Toggle sprint",since:20);
        yield return Flag("toggleCrouch","Toggle sneak",since:20);
        yield return Flag("toggleAttack","Toggle attack",since:26);
        yield return Flag("toggleUse","Toggle use",since:26);
        yield return Flag("invertYMouse","Invert vertical");
        yield return Flag("invertXMouse","Invert horizontal",since:26);
        yield return Flag("discrete_mouse_scroll","Discrete scroll",since:20);
        yield return Flag("pauseOnLostFocus","Pause in background",true);
        yield return Flag("rotateWithMinecart","Rotate in carts",since:26);
        yield return Flag("allowCursorChanges","Cursor changes",true,26);
        yield return Flag("quitShortcuts","Quit shortcuts",true,26);
        section="Video";
        yield return new(section,"simulationDistance","Simulation distance",12,32,5,Since:20,Graphics:true);
        yield return new(section,"mipmapLevels","Mipmap levels",4,4,Graphics:true);
        yield return new(section,"biomeBlendRadius","Biome blending",2,7,Since:20,Graphics:true);
        yield return new(section,"guiScale","GUI scale (0 auto)",0,4);
        yield return Flag("entityShadows","Entity shadows",true,graphics:true);
        yield return Flag("vignette","Vignette",true,26);
        yield return Flag("cutoutLeaves","Cutout leaves",true,26,true);
        yield return Pct("screenEffectScale","Screen effects",100,20);
        yield return Pct("darknessEffectScale","Darkness effect",100,20);
        yield return Pct("damageTiltStrength","Damage tilt",100,20);
        yield return Pct("glintStrength","Glint strength",75,20);
        yield return Pct("glintSpeed","Glint speed",50,20);
        yield return Pct("panoramaScrollSpeed","Panorama speed",100,20);
        section="HUD";
        yield return Flag("advancedItemTooltips","Advanced tooltips");
        yield return Flag("reducedDebugInfo","Compact debug");
        yield return Flag("showAutosaveIndicator","Autosave icon",true,20);
        yield return Flag("hideServerAddress","Hide server IP",false,20);
        yield return Flag("hideLightningFlashes","Hide lightning",false,20);
        yield return Flag("hideSplashTexts","Hide title splash",false,26);
        yield return Flag("darkMojangStudiosBackground","Dark loading screen",false,20);
        yield return Flag("highContrastBlockOutline","Bold block outline",false,26);
        yield return Flag("forceUnicodeFont","Unicode font");
        yield return Flag("japaneseGlyphVariants","Japanese glyphs",false,26);
        yield return Flag("narratorHotkey","Narrator shortcut",true,20);
        section="Chat";
        yield return Flag("autoSuggestions","Auto suggestions",true,20);
        yield return Flag("chatColors","Chat colors",true);
        yield return Flag("chatLinks","Clickable links",true);
        yield return Flag("chatLinksPrompt","Confirm links",true);
        yield return Flag("backgroundForChatOnly","Chat-only backdrop",true,20);
        yield return Flag("saveChatDrafts","Save drafts",false,26);
        yield return Pct("chatOpacity","Chat opacity");
        yield return Pct("chatLineSpacing","Line spacing",0,20);
        yield return Pct("textBackgroundOpacity","Backdrop opacity",50,20);
        yield return Pct("chatHeightFocused","Open chat height");
        yield return Pct("chatHeightUnfocused","Closed chat height",44);
        yield return Pct("chatScale","Chat scale");
        yield return Pct("chatWidth","Chat width");
        section="Sound";
        yield return Flag("showSubtitles","Subtitles");
        yield return Flag("directionalAudio","Directional audio",false,20);
        foreach(var (id,label) in new[]{("master","Master volume"),("music","Music"),("record","Jukebox"),
            ("weather","Weather"),("block","Blocks"),("hostile","Hostile mobs"),("neutral","Friendly mobs"),
            ("player","Players"),("ambient","Ambient"),("voice","Voice"),("ui","Interface")})
            yield return Pct("soundCategory_"+id,label,100,id=="ui"?26:12);
        section="Skin";
        foreach(var (id,label) in new[]{("cape","Cape"),("hat","Hat"),("jacket","Jacket"),
            ("left_sleeve","Left sleeve"),("right_sleeve","Right sleeve"),
            ("left_pants_leg","Left pants leg"),("right_pants_leg","Right pants leg")})
            yield return Flag("modelPart_"+id,label,true);
    }
}
