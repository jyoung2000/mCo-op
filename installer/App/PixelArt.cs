using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MCoop;

// Original low-resolution artwork. Draw at integer pixel coordinates, then use nearest-neighbour scaling.
internal sealed partial class PixelArt(int width, int height)
{
    private readonly uint[] pixels = new uint[width * height];

    private void Box(int x, int y, int w, int h, uint rgb)
    {
        int left = Math.Max(0, x), right = Math.Min(width, x + w);
        if (left >= right) return;
        for (int row = Math.Max(0, y); row < Math.Min(height, y + h); row++)
            Array.Fill(pixels, 0xff000000 | rgb, row * width + left, right - left);
    }

    private BitmapSource Finish()
    {
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        image.Freeze();
        return image;
    }

    public static ImageBrush Dirt()
    {
        var art = new PixelArt(32, 32);
        var rand = new Random(901);
        uint[] soil = [0x30231e, 0x392920, 0x422f25, 0x37271f, 0x31221c, 0x493628, 0x382b25];
        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
            art.Box(x, y, rand.Next(1, 4), 1, soil[rand.Next(soil.Length)]);
        return new ImageBrush(art.Finish()) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 112, 112), Stretch = Stretch.Fill };
    }

    public static BitmapSource Block(string game)
    {
        var a = new PixelArt(20, 20);
        var (top, edge, baseColor) = game switch
        {
            "1.12.2" => (0xffcb66u, 0xd68e37u, 0x895233u),
            "1.20.1" => (0xffbfcbu, 0xe17c9cu, 0x815243u),
            "1.21.1" => (0x7fe2d1u, 0x359d88u, 0x525066u),
            "26.3" => (0xabe861u, 0x62ae3fu, 0x9d6241u),
            _ => (0xd2d7ddu, 0x8995a4u, 0x666570u)
        };
        static uint Shade(uint c, int d) => ((c >> 16) * (uint)d / 100 << 16)
            | (((c >> 8) & 255) * (uint)d / 100 << 8) | ((c & 255) * (uint)d / 100);
        var rng = new Random(412);
        for (int x = 0; x < 20; x++)
        {
            int slope = Math.Min(x, 19 - x) / 2;
            a.Box(x, 4 - slope, 1, 12 + 2 * slope, 0x151213);
        }
        for (int x = 1; x < 19; x++)
        {
            int slope = Math.Min(x, 19 - x) / 2;
            int last = 4 + slope;
            for (int y = 5 - slope; y <= last; y++)
                a.Box(x, y, 1, 1, Shade(top, rng.Next(81, 101)));
            int depth = rng.Next(2, 5);
            for (int y = 1; y <= 10; y++)
                a.Box(x, last + y, 1, 1, Shade(y <= depth ? edge : baseColor, rng.Next(72, 101) - (x < 10 ? 0 : 21)));
        }
        return a.Finish();
    }

    public static BitmapSource Landscape()
    {
        var art = new PixelArt(336, 48);
        var rand = new Random(378);
        void B(int x, int y, int w, int h, uint c) => art.Box(x, y, w, h, c);
        uint[] sky = [0x4165ab, 0x527ac0, 0x638dd1, 0x80a6d9, 0x9fbbe2, 0xe1c2c0, 0xffbf8c, 0xffd391, 0xffdf9b];
        for (int i = 0; i < sky.Length; i++) B(0, i * 4, 336, 4, sky[i]);
        B(219, 6, 23, 23, 0xe7bc94); B(221, 8, 19, 19, 0xffde93); B(224, 11, 13, 13, 0xfff5c3);
        foreach (var (x, y, w) in new[] { (4, 5, 14), (52, 10, 24), (111, 5, 22), (163, 11, 24),
            (199, 17, 17), (246, 6, 26), (295, 13, 16), (326, 3, 22) })
        {
            B(x - 8, y, w + 16, 3, 0xfcd8bf); B(x - 4, y - 1, w + 7, 2, 0xffedce);
            B(x, y - 3, w / 2, 3, 0xffedce); B(x + w + 12, y + 2, 6, 1, 0xffd9ad);
        }
        for (int x = 0; x < 336; x += 3)
        {
            int peak = (int)(22 + 5 * Math.Sin(x / 10.0) + 3 * Math.Cos(x / 6.0));
            B(x, peak, 3, 34 - peak, 0x786f91);
            if (peak < 17) B(x, peak, 3, 3, 0xf3d9d0);
            int near = (int)(26 + 4 * Math.Sin((x + 6) / 8.0) + 2 * Math.Cos(x / 5.0));
            B(x, near, 3, 34 - near, 0x484e74);
        }
        B(0, 33, 336, 15, 0x527caf); B(0, 35, 336, 4, 0x608fbb);
        for (int i = 0; i < 95; i++)
            B(rand.Next(120, 282), rand.Next(34, 48), rand.Next(2, 10), 1, i % 2 == 0 ? 0x76adcbU : 0x41629cU);
        for (int y = 33; y < 48; y += 2)
            B(220 + rand.Next(0, 9), y, rand.Next(7, 17), 1, y < 40 ? 0xffde95U : 0xd4aaa2U);

        void Pine(int x, int y, int h, uint light, uint dark)
        {
            B(x - 1, y - h, 2, h, 0x3c3030);
            for (int k = 0; k < 3; k++)
            {
                int w = (k + 2) * h / 14 + 1, top = y - h + k * h / 5;
                B(x - w, top + 2, w * 2, h / 4, dark); B(x - w + 2, top, w * 2 - 3, 3, dark);
                B(x - w, top + 2, w, 2, light); B(x - w + 2, top, w - 1, 2, light);
            }
        }
        for (int x = 0; x < 336; x += 5)
        {
            if (x is > 200 and < 256) continue;
            Pine(x, 34, rand.Next(6, 13), 0x476470, 0x303f58);
        }
        void Bank(int x, int y, int w)
        {
            B(x, y, w, 48 - y, 0x35262c); B(x, y, w, 7, 0x684033);
            for (int i = 0; i < w * 2; i++) B(x + rand.Next(w), y + rand.Next(2, 13), 2, 2, i % 2 == 0 ? 0x543130U : 0x855442U);
            B(x, y, w, 3, 0x46833f); B(x, y, w, 1, 0xaacc55);
            for (int i = 0; i < w / 2; i++) B(x + rand.Next(w), y + 2, 2, rand.Next(1, 4), 0x3e6738);
        }
        Bank(253, 42, 83); Bank(263, 38, 73); Bank(270, 34, 66); Bank(318, 29, 18);
        Bank(0, 31, 164); Bank(158, 36, 25); Bank(182, 41, 14); Bank(195, 45, 11);
        Pine(158, 35, 21, 0x497449, 0x223e3c); Pine(172, 36, 31, 0x538649, 0x214231);
        Pine(182, 41, 19, 0x72a44b, 0x285333); Pine(269, 38, 17, 0x688337, 0x30482e);
        Pine(313, 34, 25, 0x547339, 0x233d30); Pine(328, 30, 33, 0x304f39, 0x152c2b);
        // A small hilltop cabin, lit windows and a stepped shingle roof.
        B(278, 21, 28, 13, 0x39252a); B(280, 21, 24, 12, 0xad633a);
        for (int y = 23; y < 34; y += 3) B(280, y, 24, 1, 0x85452c);
        B(298, 12, 5, 8, 0x564656); B(298, 12, 2, 7, 0x82707a);
        B(297, 11, 7, 2, 0x392c39); B(300, 7, 3, 2, 0xd9c4ca); B(303, 4, 5, 2, 0xe9d7d1);
        for (int i = 0; i < 5; i++)
        {
            B(274 + i * 3, 21 - i * 2, 36 - 6 * i, 3, 0x512d2c);
            B(274 + i * 3, 20 - i * 2, 36 - 6 * i, 2, 0x783728);
            B(274 + i * 3, 20 - i * 2, 7, 1, 0xf3893f);
        }
        B(289, 25, 6, 9, 0x482832); B(290, 26, 4, 7, 0x75412e); B(293, 30, 1, 1, 0xffc547);
        foreach (var x in new[] { 281, 297 })
        {
            B(x, 25, 6, 6, 0x602f26); B(x + 1, 26, 4, 4, 0xffab31); B(x + 1, 26, 3, 3, 0xffec75);
        }
        // Shade only the wordmark area, leaving the sunset bright.
        for (int x = 0; x < 160; x++)
        for (int y = 0; y < 48; y++)
        {
            int i = y * 336 + x;
            uint c = art.pixels[i], d = (uint)Math.Clamp(x - 98, 19, 62);
            uint Blend(uint channel, uint dest) => ((channel & 255) * d + dest * (62 - d)) / 62;
            art.pixels[i] = 0xff000000 | (Blend(c >> 16, 12) << 16) | (Blend(c >> 8, 17) << 8) | Blend(c, 29);
        }
        return art.Finish();
    }

    public static BitmapSource Logo()
    {
        string[][] letters =
        [
            ["1100011","1110111","1111111","1101011","1100011","1100011","1100011","1100011","1100011"],
            ["000000","000000","011110","110011","110011","110011","110011","110011","011110"],
            ["0111110","1100011","1100011","1100000","1100000","1100000","1100000","1100011","0111110"],
            ["0000","0000","0000","0000","1111","1111","0000","0000","0000"],
            ["000000","000000","011110","110011","110011","110011","110011","110011","011110"],
            ["000000","000000","111110","110011","110011","110011","110011","111110","110000","110000","110000"]
        ];
        var a = new PixelArt(88, 27);
        int start = 2;
        var points = new List<(int X, int Y)>();
        foreach (int i in new[] { 0, 2, 1, 3, 4, 5 })
        {
            for (int y = 0; y < letters[i].Length; y++)
            for (int x = 0; x < letters[i][y].Length; x++)
                if (letters[i][y][x] == '1') points.Add((start + x * 2, 2 + y * 2));
            start += (letters[i][0].Length + 1) * 2;
        }
        foreach (var (x,y) in points) a.Box(x - 1, y - 1, 5, 7, 0x11111b);
        foreach (var (x,y) in points) a.Box(x, y + 2, 2, 2, 0x63616b);
        foreach (var (x,y) in points) a.Box(x, y, 2, 2, y < 9 ? 0xfffae9u : y < 15 ? 0xe7e1d5u : 0xcdc8beu);
        return a.Finish();
    }
}
