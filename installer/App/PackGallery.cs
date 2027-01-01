using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MCoop;

public partial class ContentBrowser
{
    private List<(string Full,string Small)> photos=[];
    private CancellationTokenSource? frame;
    private int page;

    private async Task LoadGallery(Pack project,CancellationToken ct)
    {
        photos=[];
        Scene.Source=null;
        Gallery.Visibility=Visibility.Visible;
        Prev.IsEnabled=Next.IsEnabled=Zoom.IsEnabled=false;
        Position.Text="PROJECT GALLERY";
        SceneStatus.Text="Loading screenshots…";
        try
        {
            var results=await catalog.Gallery(project,ct);
            if(ct.IsCancellationRequested) return;
            photos=results;
            if(photos.Count==0) { SceneStatus.Text="No screenshots provided."; return; }
            Prev.IsEnabled=Next.IsEnabled=photos.Count>1;
            await ShowPhoto(0);
        }
        catch(Exception) { if(!ct.IsCancellationRequested) SceneStatus.Text="Preview unavailable."; }
    }

    private void Step(object sender,RoutedEventArgs args)
    {
        if(photos.Count>0) _=ShowPhoto((page+(sender==Next?1:-1)+photos.Count)%photos.Count);
    }

    private async Task ShowPhoto(int index)
    {
        frame?.Cancel();
        using var current=CancellationTokenSource.CreateLinkedTokenSource(details.Token);
        frame=current;
        var token=current.Token;
        page=index;
        Position.Text=$"GALLERY  {page+1} / {photos.Count}";
        SceneStatus.Text="Loading screenshot…";
        Scene.Source=null;
        Zoom.IsEnabled=false;
        var (full,small)=photos[page];
        try
        {
            foreach(var url in new[]{full,small}.Distinct().Where(s=>s!=""))
            {
                if(token.IsCancellationRequested) return;
                try
                {
                    using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);
                    limit.CancelAfter(TimeSpan.FromSeconds(10));
                    var bytes=await catalog.Screenshot(url,limit.Token);
                    var bitmap=await Task.Run(()=>DecodeScene(bytes),token);
                    if(token.IsCancellationRequested) return;
                    Scene.Source=bitmap;
                    SceneStatus.Text="";
                    Zoom.IsEnabled=true;
                    return;
                }
                catch(Exception) when(!token.IsCancellationRequested) { /* Try the smaller CDN image. */ }
            }
            if(!token.IsCancellationRequested) SceneStatus.Text="Screenshot unavailable.";
        }
        catch(Exception) when(token.IsCancellationRequested) { }
        finally { if(frame==current) frame=null; }
    }

    internal static BitmapSource DecodeScene(byte[] bytes,int maxWidth=1440,int maxHeight=1080)
    {
        using var stream=new MemoryStream(bytes);
        var header=BitmapFrame.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
        if(header.PixelWidth<1 || header.PixelHeight<1 || (long)header.PixelWidth*header.PixelHeight>40000000)
            throw new InvalidDataException();
        using var input=new MemoryStream(bytes);
        var image=new BitmapImage();
        image.BeginInit();
        image.StreamSource=input;
        image.CacheOption=BitmapCacheOption.OnLoad;
        if(header.PixelWidth>=header.PixelHeight) image.DecodePixelWidth=Math.Min(maxWidth,header.PixelWidth);
        else image.DecodePixelHeight=Math.Min(maxHeight,header.PixelHeight);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void ZoomClick(object sender,RoutedEventArgs args)
    {
        if(Scene.Source==null) return;
        var grid=new DockPanel { Margin=new Thickness(10) };
        var bar=new DockPanel { Margin=new Thickness(0,0,0,8) };
        DockPanel.SetDock(bar,Dock.Top);
        grid.Children.Add(bar);
        var close=new Button { Content="Done",IsCancel=true };
        DockPanel.SetDock(close,Dock.Right);
        bar.Children.Add(close);
        foreach(var original in new[]{Prev,Next})
        {
            var button=new Button { Content=original==Prev?"Previous":"Next",IsEnabled=original.IsEnabled,
                Margin=new Thickness(0,0,8,0) };
            button.Click+=(_,e)=>Step(original,e);
            bar.Children.Add(button);
        }
        var count=new TextBlock { Foreground=Brushes.Wheat,VerticalAlignment=VerticalAlignment.Center };
        count.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Text"){Source=Position});
        bar.Children.Add(count);
        var photo=new Image { Stretch=Stretch.Uniform };
        photo.SetBinding(Image.SourceProperty,new System.Windows.Data.Binding("Source"){Source=Scene});
        var message=new TextBlock { Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
        message.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Text"){Source=SceneStatus});
        grid.Children.Add(new Grid { Children={photo,message} });
        new Window { Owner=Window.GetWindow(this),Title=Chosen.Text+" • Project gallery",Background=Background,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(SystemParameters.WorkArea.Width-24,1250),
            Height=Math.Min(SystemParameters.WorkArea.Height-24,800),Content=grid }.ShowDialog();
    }

    private static async Task KeepPreview(Profile profile,ContentKind kind,string name,BitmapSource image)
    {
        try
        {
            await Task.Run(()=>{
                var path=Tweaks.Default.PreviewFile(profile,kind,name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                encoder.Save(file);
            });
        }
        catch(Exception) { /* An optional thumbnail must never block installation. */ }
    }
}
