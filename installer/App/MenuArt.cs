using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MCoop;

internal sealed partial class PixelArt
{
    internal static BitmapSource Glyph(string kind)
    {
        if(kind=="texture") return Block("26.3");
        var art=new PixelArt(16,16);
        const uint shadow=0x09131b, pale=0xecf6eb, gold=0xffd060, blue=0x76dcff, green=0x9ce869;
        void Box(int x,int y,int w,int h,uint rgb)=>art.Box(x,y,w,h,rgb);
        switch(kind)
        {
            case "hud":
                Box(0,1,16,14,shadow); Box(1,2,14,12,0x37506b);
                Box(2,3,5,2,green); Box(2,6,4,1,pale); Box(3,12,10,1,gold);
                Box(9,5,1,5,pale); Box(7,7,5,1,pale);
                break;
            case "sound":
                Box(1,6,4,5,pale);
                for(int i=0;i<4;i++) Box(4+i,5-i,1,7+2*i,blue);
                Box(10,6,2,5,green); Box(13,4,1,9,green);
                break;
            case "chat":
                Box(1,2,14,10,shadow); Box(2,3,12,8,green); Box(4,10,4,3,green); Box(4,13,2,1,green);
                Box(4,5,8,1,shadow); Box(4,8,5,1,shadow);
                break;
            case "settings":
                foreach(var (x,y,color) in new[]{(4,2,green),(9,7,blue),(6,12,gold)})
                {
                    Box(1,y,14,3,shadow); Box(1,y,14,1,0xc0cbd2);
                    Box(x-1,y-1,5,5,shadow); Box(x,y-1,3,4,color); Box(x,y-1,3,1,pale);
                }
                break;
            case "keys":
                Box(0,3,16,11,shadow); Box(1,4,14,9,0x57799b); Box(1,4,14,1,pale);
                for(int i=0;i<4;i++) for(int j=0;j<2;j++) Box(2+i*3,6+j*3,2,2,j==0&&i==1?gold:pale);
                Box(4,12,8,1,blue);
                break;
            case "shader": case "gamma":
                Box(2,5,12,6,0xfc9635); Box(5,2,6,12,0xfc9635);
                Box(4,4,8,8,gold); Box(5,5,6,6,0xfff5ae);
                foreach(int x in new[]{1,13}) foreach(int y in new[]{1,13}) Box(x,y,2,2,gold);
                Box(7,0,2,16,gold); Box(0,7,16,2,gold); Box(6,6,4,4,pale);
                break;
            case "mouseSensitivity":
                Box(4,1,8,14,shadow); Box(3,3,10,10,shadow); Box(4,3,8,9,blue);
                Box(5,2,6,12,0x6ba4cc); Box(5,2,6,5,pale); Box(7,2,2,6,shadow); Box(7,4,2,3,gold);
                break;
            case "fov":
                Box(1,6,14,4,pale); Box(3,4,10,8,pale); Box(5,3,6,10,blue);
                Box(6,5,4,6,0x1c446b); Box(6,5,2,2,pale);
                break;
            case "renderDistance":
                for(int i=0;i<6;i++) Box(6-i,3+2*i,2+2*i,2,i<2?pale:0x669ec0);
                for(int i=0;i<4;i++) Box(10-i,7+i*2,2+2*i,2,i==0?pale:green);
                break;
            case "maxFps": case "enableVsync": case "fullscreenModeEnabled":
                Box(0,1,16,12,shadow); Box(1,2,14,9,0x7394aa); Box(2,3,12,7,0x1c394d);
                Box(7,12,2,3,pale); Box(4,14,8,1,pale);
                for(int i=0;i<3;i++) Box(4+i*3,8-i*2,2,1+i*2,green);
                break;
            case "person":
                Box(2,2,12,13,shadow); Box(2,1,12,11,0x467795); Box(3,4,10,9,0xd79565);
                Box(3,4,8,2,0xffba86); Box(2,1,7,4,0x5fa2bd); Box(2,2,3,5,0x5fa2bd);
                Box(4,8,3,2,pale); Box(9,8,3,2,pale); Box(5,8,2,2,shadow); Box(9,8,2,2,shadow);
                Box(6,12,4,1,0x985253);
                break;
            default:
                for(int i=0;i<4;i++) Box(7-2*i,2+2*i,2+4*i,2,green);
                Box(6,7,4,6,green); Box(3,14,10,1,pale);
                break;
        }
        return art.Finish();
    }

    internal static Image MenuIcon(string name,int size=24) => new() {
        Source=Glyph(name), Width=size,Height=size,Margin=new Thickness(0,0,10,0),
        VerticalAlignment=VerticalAlignment.Center
    };
}
