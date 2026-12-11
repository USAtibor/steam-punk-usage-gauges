using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clockwork
{
    internal struct DialSeat
    {
        internal readonly double X, Y, Radius;
        internal DialSeat(double x, double y, double radius)
        {
            X = x;
            Y = y;
            Radius = radius;
        }
    }

    internal sealed class Skin
    {
        internal readonly string Id, Name, Model;
        internal readonly Color Metal, LightMetal, DarkMetal, Enamel, Shade, Ink, Muted;
        internal readonly Color DialInk, HandDark, HandLight, HandEdge, Marker, MarkerEdge, PlateInk;
        internal readonly DialSeat Left, Right;
        internal readonly Point Gear, Jewel;
        private readonly Lazy<BitmapImage> artwork;
        internal BitmapImage Art { get { return artwork.Value; } }
        private static Color Hex(string s)
        {
            return (Color)ColorConverter.ConvertFromString("#" + s);
        }

        private Skin(string id, string name, string model, DialSeat left, DialSeat right, Point gear, Point jewel, string metal, string light, string dark, string enamel, string shade, string ink, string muted, string print, string hand, string handLight, string edge, string marker, string markerEdge, string plate)
        {
            Id = id;
            Name = name;
            Model = model;
            Left = left;
            Right = right;
            Gear = gear;
            Jewel = jewel;
            Metal = Hex(metal);
            LightMetal = Hex(light);
            DarkMetal = Hex(dark);
            Enamel = Hex(enamel);
            Shade = Hex(shade);
            Ink = Hex(ink);
            Muted = Hex(muted);
            DialInk = Hex(print);
            HandDark = Hex(hand);
            HandLight = Hex(handLight);
            HandEdge = Hex(edge);
            Marker = Hex(marker);
            MarkerEdge = Hex(markerEdge);
            PlateInk = Hex(plate);
            artwork = new Lazy<BitmapImage>(() => LoadArt(id));
        }

        private static BitmapImage LoadArt(string id)
        {
            using (var stream = Assets.Open(id + ".png"))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        // Coordinates are measured on the registered, transparent 480 x 270 faceplates.
        internal static readonly Skin[] AllSkins =
        {
            new Skin("brass", "Brassworks", "Nano Banana 3", new DialSeat(116.1, 111.4, 71.0), new DialSeat(363.8, 111.5, 71.1), new Point(157.2, 235.4), new Point(322.8, 235.4), "A88348", "F6DCA4", "594529", "233934", "14211E", "FCF2DD", "C7D0C2", "272B24", "46221E", "B34D34", "372521", "168575", "073C32", "271907"),
            new Skin("copper", "Copper Boiler", "GPT Image 2.6 Sunburst Max", new DialSeat(129.7, 118.5, 71.8), new DialSeat(349.3, 118.2, 72.1), new Point(144.4, 245.4), new Point(332.1, 245.4), "A8704E", "F4C79B", "60412D", "3C2A24", "261C19", "FFF0DC", "DDC5B4", "35251C", "50221C", "C74223", "38201B", "287A77", "103E3B", "2C170E"),
            new Skin("aether", "Aether Coil", "Seedream 5.5", new DialSeat(136.5, 108.1, 53.3), new DialSeat(340.0, 107.7, 52.8), new Point(167.7, 221.6), new Point(311.4, 221.6), "8798A5", "E1EEF2", "4E5968", "243044", "161F2D", "F4F6FA", "CAD2DC", "E8E9D8", "8BAEC3", "EFF8FC", "47555F", "E5AE57", "422912", "151B23"),
            new Skin("escapement", "Open Escapement", "Nano Banana 3",
                new DialSeat(115.4, 109.9, 71.4), new DialSeat(364.2, 109.9, 71.5), new Point(156.6, 235.0), new Point(322.5, 234.7),
                "AB8753", "F5DDA9", "4C4030", "30322D", "191D1C", "FFF2D8", "CBC9BA",
                "292A26", "50252C", "B54D51", "37252A", "268777", "0B403A", "2A210F"),
            new Skin("deco", "Deco Dynamo", "Nano Banana 3",
                new DialSeat(116.5, 111.3, 70.8), new DialSeat(363.4, 111.4, 70.9), new Point(157.5, 235.0), new Point(322.2, 235.0),
                "B89A60", "FFE4A9", "51452E", "20352E", "111B19", "FFF4DD", "CCDBC9",
                "242923", "532A24", "B54E37", "3E2922", "137E67", "063D31", "251E0D"),
            new Skin("bathysphere", "Bathysphere", "Nano Banana 3",
                new DialSeat(116.5, 111.0, 70.8), new DialSeat(363.4, 111.1, 70.9), new Point(168.8, 230.3), new Point(311.3, 230.0),
                "A48758", "EAD7A8", "554631", "25433D", "122822", "FFF6DF", "C6D9CC",
                "29322A", "603025", "C05B3E", "382923", "207F76", "073F37", "302211"),
            new Skin("express", "Night Express", "Nano Banana 3",
                new DialSeat(116.5, 110.6, 70.8), new DialSeat(363.4, 110.7, 70.9), new Point(157.7, 235.3), new Point(322.2, 235.3),
                "AA8757", "EFDAAC", "58442D", "432729", "23191B", "FFF2DC", "DECBC1",
                "302A24", "4E2522", "BD5140", "37231E", "238477", "0C4439", "2A1B11"),
            new Skin("orrery", "Celestial Orrery", "Nano Banana 3",
                new DialSeat(116.9, 110.3, 70.3), new DialSeat(363.5, 110.5, 70.2), new Point(158.1, 233.8), new Point(321.9, 234.1),
                "AB9265", "F5E1B2", "514A3C", "263046", "151B2C", "FFF5E5", "CBD2E3",
                "F0ECD9", "B1BDCA", "FFF2D7", "495461", "F1B45E", "4F3315", "25211B")
        };
        internal static Skin Find(string id)
        {
            return Array.Find(AllSkins, s => s.Id == id) ?? AllSkins[0];
        }

        internal static SolidColorBrush Brush(Color color)
        {
            var b = new SolidColorBrush(color);
            b.Freeze();
            return b;
        }

        internal static LinearGradientBrush Gradient(double angle, params Color[] colors)
        {
            var b = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = angle == 90 ? new Point(0, 1) : new Point(1, .35)
            };
            for (int i = 0; i < colors.Length; i++)
                b.GradientStops.Add(new GradientStop(colors[i], (double)i / (colors.Length - 1)));
            b.Freeze();
            return b;
        }

        internal void Apply(ResourceDictionary resources)
        {
            resources["Frame"] = Gradient(0, LightMetal, DarkMetal, Metal, DarkMetal, LightMetal);
            resources["Panel"] = Gradient(90, Enamel, Shade);
            resources["Metal"] = Brush(Metal);
            resources["LightMetal"] = Brush(LightMetal);
            resources["DarkMetal"] = Brush(DarkMetal);
            resources["Ink"] = Brush(Ink);
            resources["Muted"] = Brush(Muted);
            resources["Shade"] = Brush(Shade);
            resources["Enamel"] = Brush(Enamel);
            resources["Marker"] = Brush(Marker);
            resources["MarkerEdge"] = Brush(MarkerEdge);
        }
    }

    internal static class Assets
    {
        internal static Stream Open(string name)
        {
            var stream = typeof(Assets).Assembly.GetManifestResourceStream("Clockwork." + name);
            if (stream == null)
                throw new FileNotFoundException("Embedded widget resource missing", name);
            return stream;
        }
    }
}
