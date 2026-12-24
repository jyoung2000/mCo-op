using System.IO;
using System.Windows.Media.Imaging;

namespace MCoop;

internal sealed partial class PixelArt
{
    // A stable seed gives each profile its own small landscape at any tile width.
    internal static BitmapSource Panorama(string name)
    {
        int seed = name.Aggregate(7,(a,c) => unchecked(a*31+c)) & int.MaxValue;
        var random = new Random(seed);
        var image = new PixelArt(192,40);
        var (sky,haze,ridge,pine,ground) = (seed % 5) switch
        {
            0 => (0x34759bu,0xa5ddcau,0x528994u,0x215652u,0x103b32u),
            1 => (0x754580u,0xffad7bu,0xad5376u,0x69345cu,0x331f42u),
            2 => (0x29406eu,0x56bdb8u,0x286279u,0x183452u,0x122033u),
            3 => (0x7d649fu,0xf4c0ccu,0x936ea1u,0x604670u,0x372a50u),
            _ => (0x3d7096u,0xf1d693u,0x828677u,0x515f4cu,0x2b412eu)
        };
        for (int i=0;i<10;i++)
        {
            uint Blend(int bit) => (((sky>>bit & 255)*(uint)(10-i)+(haze>>bit & 255)*(uint)i)/10)<<bit;
            image.Box(0,i*4,192,4,Blend(16)|Blend(8)|Blend(0));
        }
        var sun=random.Next(100,160);
        image.Box(sun,7,10,10,0xffe9b0);
        image.Box(sun+1,8,8,8,0xfff4cd);
        for(int i=0;i<11;i++) image.Box(random.Next(188),random.Next(3,19),random.Next(5,24),1,haze);
        for(int x=0;x<192;x++)
        {
            int summit=(int)(19+6*Math.Cos((x+sun)*0.10)+3*Math.Cos(x*0.3));
            image.Box(x,summit,1,40,ridge);
            if (summit < 14) image.Box(x,summit,1,15-summit,0xf0e4e2);
            image.Box(x,(int)(27+3*Math.Sin((x+seed)*0.13)),1,40,pine);
        }
        for(int x=0;x<192;x+=random.Next(3,10))
        {
            int h = random.Next(3,17);
            image.Box(x,39-h,1,h,ground);
            for(int y=1;y<h-2;y++) image.Box(x-y/4,39-h+y,2*(y/4)+1,1,ground);
        }
        image.Box(0,36,192,4,ground);
        return image.Finish();
    }

    internal static BitmapSource? Decode(byte[] bytes)
    {
        if (bytes.Length is 0 or > 3145728) return null;
        try
        {
            using var stream = new MemoryStream(bytes);
            var b = new BitmapImage();
            b.BeginInit();
            b.StreamSource = stream;
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = 96;
            b.DecodePixelHeight = 96;
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or ArgumentException or FormatException or
            InvalidOperationException or System.Runtime.InteropServices.COMException) { return null; }
    }

    internal static BitmapSource IconFor(Profile p)
    {
        if (IntegratedPrism.Default.Owns(p))
        {
            try
            {
                var file = new FileInfo(Path.Combine(p.Folder,"..","mcoop-cover.png"));
                if (file.Exists && file.Length <= 3145728 && file.LinkTarget==null &&
                    Decode(File.ReadAllBytes(file.FullName)) is {} icon) return icon;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {}
        }
        return Block(p.Game);
    }
}
