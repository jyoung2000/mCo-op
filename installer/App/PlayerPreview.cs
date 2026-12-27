using System.Buffers.Binary;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MCoop;

internal static class PlayerPreview
{
    // Front faces from the standard Java skin atlas, including the outer clothing layer.
    internal static BitmapSource Front(JavaSkin skin)
    {
        var bytes = skin.Png.AsSpan();
        if (bytes.Length < 24 || !bytes[..8].SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}) ||
            BinaryPrimitives.ReadInt32BigEndian(bytes[16..]) != 64 ||
            BinaryPrimitives.ReadInt32BigEndian(bytes[20..]) is not (32 or 64))
            throw new IOException("Invalid Java skin.");
        using var stream = new MemoryStream(skin.Png);
        var frame = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        var source = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        bool modern = source.PixelHeight == 64;
        int arm = modern && skin.Slim ? 3 : 4;
        var pixels = new byte[64 * source.PixelHeight * 4];
        source.CopyPixels(pixels, 256, 0);
        var output = new byte[16 * 32 * 4];
        void Face(int u, int v, int x, int y, int width, int height, bool overlay = false, bool mirror = false)
        {
            for (int j = 0; j < height; j++)
            for (int i = 0; i < width; i++)
            {
                int s = ((v+j)*64+u+(mirror ? width-i-1 : i))*4;
                int d = ((y+j)*16+x+i)*4;
                int alpha = overlay ? pixels[s+3] : 255;
                for (int channel=0; channel<3; channel++)
                    output[d+channel] = (byte)((pixels[s+channel]*alpha + output[d+channel]*(255-alpha)+127)/255);
                output[d+3] = 255;
            }
        }
        Face(8,8,4,0,8,8);
        // Legacy skin editors filled the unused hat region with opaque black.
        if (modern || Enumerable.Range(0, 16).Any(y =>
            Enumerable.Range(32, 32).Any(x => pixels[(y*64+x)*4+3] < 128)))
            Face(40,8,4,0,8,8,true);
        Face(20,20,4,8,8,12);
        Face(44,20,4-arm,8,arm,12);
        Face(4,20,4,20,4,12);
        if (modern)
        {
            Face(36,52,12,8,arm,12);
            Face(20,52,8,20,4,12);
            Face(20,36,4,8,8,12,true);
            Face(44,36,4-arm,8,arm,12,true);
            Face(52,52,12,8,arm,12,true);
            Face(4,36,4,20,4,12,true);
            Face(4,52,8,20,4,12,true);
        }
        else
        {
            Face(44,20,12,8,4,12,mirror:true);
            Face(4,20,8,20,4,12,mirror:true);
        }
        var image = BitmapSource.Create(16,32,96,96,PixelFormats.Bgra32,null,output,64);
        image.Freeze();
        return image;
    }
}
