using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MCoop;

public partial class TweakPage
{
    private static string DemoClip(string key)=>key switch {
        "toggleSprint"=>"sprint","toggleCrouch"=>"sneak","toggleAttack"=>"attack","toggleUse"=>"use",
        "hud"=>"hud","autoJump"=>"jump","bobView" or "fov" or "panoramaScrollSpeed"=>"camera",
        "renderDistance" or "simulationDistance"=>"far","gamma" or "vignette" or "darknessEffectScale"=>"light",
        "fullscreenModeEnabled" or "enableVsync" or "maxFps"=>"display",
        "mipmapLevels" or "cutoutLeaves" or "biomeBlendRadius"=>"texture",
        _=>GameSetting.Extra.GetValueOrDefault(key)?.Section switch {
            "Controls"=>"aim","Sound"=>"audio","Skin"=>"skin","Chat"=>"chat","HUD"=>"hud","Video"=>"shader",
            _=>"aim" }
    };

    private static string Description(string key,string title)=>key switch {
        "toggleSprint"=>"Press sprint once to keep running. Press again to stop sprinting.",
        "toggleCrouch"=>"Press sneak once to crouch and again to stand.",
        "toggleAttack"=>"Tap attack to hold the action. Tap again to release.",
        "toggleUse"=>"Keep using an item without holding the button.",
        "invertYMouse"=>"Reverse the up and down camera controls.",
        "invertXMouse"=>"Reverse the left and right camera controls.",
        "autoJump"=>"Step up a block automatically while moving forward.",
        "bobView"=>"Move the camera slightly with each step.",
        "fov"=>"A wider view fits more of the scene on screen.",
        "renderDistance"=>"Higher values draw terrain farther away.",
        "simulationDistance"=>"Adjust how far away game activity continues.",
        "gamma"=>"Raise brightness to see more detail in dark areas.",
        "enableVsync"=>"Match frame presentation to the display refresh cycle.",
        "fullscreenModeEnabled"=>"Choose a window, a borderless window or exclusive fullscreen.",
        "maxFps"=>"Limit the number of frames drawn each second.",
        "mouseSensitivity"=>"Change how far the camera turns with each mouse movement.",
        _=>GameSetting.Extra.GetValueOrDefault(key)?.Section+"   •   "+title+"   •   In-game category preview"
    };

    private static Stream DemoFile(string clip,string ext)=>typeof(TweakPage).Assembly
        .GetManifestResourceStream("Demo."+clip+ext) ?? throw new IOException("Missing preview.");
    private static BitmapSource Poster(string clip)
    {
        using var file=DemoFile(clip,".png");
        var image=BitmapFrame.Create(file,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        image.Freeze();
        return image;
    }

    private static BitmapSource? TextureSamples(System.IO.Compression.ZipArchive zip)
    {
        string[] blocks=["grass_block_side","stone","oak_planks","bricks","cobblestone","diamond_ore","sand","dirt","oak_log","bookshelf","gravel","netherrack"];
        var strip=new DrawingGroup();
        int count=0;
        using(var dc=strip.Open())
        {
            foreach(var block in blocks)
            {
                var entry=zip.GetEntry("assets/minecraft/textures/block/"+block+".png");
                if(entry==null || entry.Length is 0 or >2097152) continue;
                try {
                    using var input=entry.Open();
                    var bytes=new byte[entry.Length];
                    input.ReadExactly(bytes);
                    var image=ContentBrowser.DecodeScene(bytes);
                    if(image.Width!=image.Height) continue;
                    dc.DrawImage(image,new Rect(count%6*84,count/6*84,80,80));
                    count++;
                } catch(Exception e) when(e is IOException or NotSupportedException or FileFormatException or InvalidDataException) {}
            }
        }
        if(count==0) return null;
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.NearestNeighbor);
        using(var dc=visual.RenderOpen()) dc.DrawDrawing(strip);
        var bitmap=new RenderTargetBitmap(Math.Min(count,6)*84,((count+5)/6)*84,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private MediaElement? demo;
    private string? demoPath,playingClip;
    private bool paused;
    private void StopDemo()
    {
        demo?.Close();
        demo=null;
        if(demoPath!=null) {
            try { File.Delete(demoPath); } catch(IOException){} catch(UnauthorizedAccessException){}
        }
        demoPath=playingClip=null;
    }

    private Action<string,string> StartDemo(StackPanel host,string initial,string title,double height)
    {
        var still=new Image { Stretch=Stretch.Uniform,IsHitTestVisible=false };
        var frame=new Grid { Height=height, ClipToBounds=true,Background=ColorOf("#111C24"),Children={still} };
        host.Children.Add(frame);
        var caption=new TextBlock { Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,
            VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,4,0) };
        var pause=new Button { MinWidth=36,Height=34,Padding=new Thickness(4,1,4,1),FontFamily=new FontFamily("Segoe UI Symbol"),
            Background=ColorOf("#365570") };
        var line=new DockPanel { Margin=new Thickness(0,5,0,3) };
        DockPanel.SetDock(pause,Dock.Right);
        line.Children.Add(pause);line.Children.Add(caption);
        host.Children.Add(line);
        var explanation=Text("");
        explanation.FontSize=12;explanation.Foreground=ColorOf("#C2D5DD");
        if(host!=SamplePanel) host.Children.Add(explanation);
        void Playback()
        {
            string action=paused?"Play preview":"Pause preview";
            pause.Content=paused?"▶":"Ⅱ";
            pause.ToolTip=action;
            AutomationProperties.SetName(pause,action);
            if(paused) demo?.Pause(); else demo?.Play();
        }
        pause.Click+=(_,_)=>{paused=!paused; Playback();};
        void Show(string key,string name)
        {
            string clip=key is "shader" or "texture"?key:DemoClip(key);
            caption.Text=name;
            explanation.Text=key is "shader" or "texture"
                ? "Java 26.3   •   Complementary Reimagined   •   Default textures"
                : Description(key,name);
            if(host==SamplePanel) Hint.Text=explanation.Text;
            if(playingClip==clip) return;
            StopDemo();
            if(frame.Children.Count>1) frame.Children.RemoveAt(1);
            still.Source=Poster(clip);
            pause.IsEnabled=true;
            var video=new MediaElement { LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,
                Stretch=Stretch.Uniform,IsMuted=true,IsHitTestVisible=false };
            video.MediaFailed+=(_,_)=>{ if(video==demo) {video.Visibility=Visibility.Collapsed;pause.IsEnabled=false;} };
            video.MediaEnded+=(_,_)=>{ if(video==demo && !paused){video.Position=TimeSpan.Zero;video.Play();} };
            try
            {
                string path=Path.Combine(Path.GetTempPath(),"mcoop-"+Guid.NewGuid().ToString("N")+".mp4");
                using(var input=DemoFile(clip,".mp4"))
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) input.CopyTo(output);
                demoPath=path;
                demo=video;
                playingClip=clip;
                frame.Children.Add(video);
                video.Source=new Uri(path);
                Playback();
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { pause.IsEnabled=false; }
        }
        Show(initial,title);
        return Show;
    }

    private void PreviewButton(DockPanel row,string key,string title)
    {
        var thumb=new Image { Width=72,Height=40,Source=Poster(DemoClip(key)),Margin=new Thickness(0,0,10,0) };
        AutomationProperties.SetName(thumb,title+" example");
        row.Children.Add(thumb);
        if(SamplePanel.Children.Count==0) SamplePanel.Tag=StartDemo(SamplePanel,key,title,104);
        var focus=(Action<string,string>)SamplePanel.Tag;
        row.MouseEnter+=(_,_)=>focus(key,title);
        row.GotKeyboardFocus+=(_,_)=>focus(key,title);
    }
}
