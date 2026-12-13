using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Clockwork
{
    internal static class Display
    {
        internal static string Percent(Allowance value, DateTimeOffset now)
        {
            return value != null && !value.Expired(now) ? value.UsedText + "%" : "—";
        }

        internal static string Countdown(DateTimeOffset when, DateTimeOffset now)
        {
            if (when <= now) return "awaiting refresh";
            var remaining = TimeSpan.FromMinutes(Math.Ceiling((when - now).TotalMinutes));
            if (remaining.TotalDays >= 1) return remaining.Days + "d " + remaining.Hours + "h";
            return (remaining.Hours > 0 ? remaining.Hours + "h " : "") + remaining.Minutes + "m";
        }

        internal static string SessionText(Reading reading, DateTimeOffset now)
        {
            return Percent(reading == null ? null : reading.Session, now);
        }

        internal static string ShortDetail(Reading reading, string name, DateTimeOffset now)
        {
            var s = reading == null ? null : reading.Session;
            if (s == null) return name + " · Five-hour usage unavailable";
            if (s.Expired(now)) return name + " · Waiting for a new five-hour window";
            return name + " · " + s.UsedText + "% used in five hours\n" + InstrumentFace.ResetText(s)
                + (s.Reset.HasValue ? " (" + Countdown(s.Reset.Value, now) + ")" : "");
        }

        internal static int? ResetCount(Reading reading, DateTimeOffset now)
        {
            if (reading == null || reading.Cached || now - reading.AsOf > TimeSpan.FromMinutes(12) ||
                reading.NextResetExpiry <= now) return null;
            return reading.ResetCount;
        }

        internal static string ResetDetail(Reading reading, DateTimeOffset now)
        {
            int? count = ResetCount(reading, now);
            if (!count.HasValue)
                return reading != null && reading.ResetCount.HasValue ? "Waiting for an updated Codex reset count."
                    : "Codex has not reported a reset count.";
            string detail = count.Value == 0 ? "No Codex resets available." :
                count.Value + (count.Value == 1 ? " Codex reset available." : " Codex resets available.");
            if (count.Value > 0 && reading.NextResetExpiry.HasValue)
            {
                var local = reading.NextResetExpiry.Value.ToLocalTime();
                detail += (count.Value == 1 ? " Expires " : " Earliest reported expiry ") + local.ToString("MMM d, yyyy") + " at " + local.ToString("t") + ".";
            }
            return detail;
        }
    }

    // Enamel windows and a brass mechanical reset counter.
    internal sealed class Register : FrameworkElement
    {
        private readonly string provider;
        private readonly bool counter;
        private Skin skin;
        private string value = "—";
        private decimal used;
        private bool available, countdown;
        private string suffix;

        private static readonly Typeface Letter = new Typeface(new FontFamily("Bahnschrift SemiCondensed, Segoe UI"),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        internal Register(string name)
        {
            provider = name;
            counter = name == null;
            IsHitTestVisible = false;
        }

        internal void Mount(Skin next, double width, double height)
        {
            skin = next;
            Width = width;
            Height = height;
            InvalidateVisual();
        }

        internal void SetValueText(string text, decimal amount, bool showCountdown = false, string label = null)
        {
            if (text == value && amount == used && showCountdown == countdown && label == suffix) return;
            suffix = label;
            countdown = showCountdown;
            value = text;
            used = amount;
            available = text != "—";
            InvalidateVisual();
        }

        private static Color Rgb(byte r, byte g, byte b) { return Color.FromRgb(r, g, b); }

        private void Print(DrawingContext dc, string text, double size, Color ink, double x, double y, double maxWidth)
        {
            var f = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Letter, size, Skin.Brush(ink), 2.0);
            if (f.Width > maxWidth) f.SetFontSize(size * maxWidth / f.Width);
            dc.DrawText(f, new Point(x - f.Width / 2, y - f.Height / 2));
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (skin == null) return;
            double w = ActualWidth, h = ActualHeight;
            var dark = new Pen(Skin.Brush(skin.DarkMetal), .85);
            var rim = Skin.Gradient(90, skin.LightMetal, skin.Metal, skin.DarkMetal, skin.Metal, skin.LightMetal);
            dc.DrawRoundedRectangle(Skin.Brush(Color.FromArgb(145, 15, 12, 9)), null, new Rect(.4, 1.2, w, h), 4, 4);
            dc.DrawRoundedRectangle(rim, dark, new Rect(0, 0, w, h), 4, 4);
            if (counter)
            {
                dc.DrawRoundedRectangle(Skin.Gradient(90, skin.Metal, skin.LightMetal, skin.Metal), dark, new Rect(2, 2, w-4, h-4), 3, 3);
                double reel = 25, x = w - reel - 5;
                var ink = skin.PlateInk;
                Print(dc, "CODEX", 9.3, ink, x/2 + 1.5, h/2 - 5, x-7);
                Print(dc, "RESETS", 9.5, ink, x/2 + 1.5, h/2 + 5, x-7);
                dc.DrawRoundedRectangle(Skin.Gradient(90, Rgb(13,16,15), Rgb(49,53,47), Rgb(13,17,15)),
                    new Pen(Skin.Brush(skin.DarkMetal), 1), new Rect(x, 4, reel, h-8), 2, 2);
                var glow = available && used > 0 ? Rgb(137,255,201) : available ? skin.Ink : skin.Muted;
                Print(dc, value, 16.2, glow, x + reel/2, h/2, reel-3);
                dc.DrawLine(new Pen(Skin.Brush(Color.FromArgb(65,0,0,0)), .7), new Point(x, h/2), new Point(x+reel, h/2));
            }
            else
            {
                dc.DrawRoundedRectangle(Skin.Gradient(90, Rgb(12,17,17), skin.Enamel, skin.Shade), dark, new Rect(1.7,1.7,w-3.4,h-3.4), 2.3, 2.3);
                if (w < 100)
                {
                    Print(dc, provider, 10.1, skin.LightMetal, w/2, h/2 - 5.6, w - 7);
                    Print(dc, value, 12.1, skin.Ink, w/2, h/2 + 5.7, w - 7);
                    return;
                }
                if (countdown)
                {
                    Print(dc, provider + " WEEK", 10.9, skin.LightMetal, w*.31, h/2, w*.54);
                    Print(dc, value, 13.3, skin.Ink, w*.77, h/2, w*.39);
                    return;
                }
                Print(dc, provider + "  " + (suffix ?? "5H"), 11.4, skin.LightMetal, w*.32, h/2-1.6, w*.57-4);
                Print(dc, value, 14.2, skin.Ink, w*.795 - 1, h/2-1.6, w*.36-2);
                var inactive = Skin.Brush(Color.FromArgb(82, skin.Muted.R, skin.Muted.G, skin.Muted.B));
                var active = Skin.Brush(used >= 90 ? Rgb(249,163,95) : Rgb(122,219,189));
                double pitch = (w-16)/25;
                for (int i=0; i<25; i++)
                    dc.DrawRectangle(available && i*4m < used ? active : inactive, null, new Rect(8+i*pitch,h-6,pitch-1,1.6));
            }
        }
    }
}
