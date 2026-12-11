using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace Clockwork
{
    internal sealed class InstrumentFace
    {
        internal readonly Grid Root;
        internal readonly Dial All, Fable;
        internal readonly Button Options, Refresh, AllPeg, FablePeg;
        private readonly Knob optionsCap = new Knob(false), refreshCap = new Knob(true);
        internal Skin Skin { get; private set; }

        internal InstrumentFace(bool animate)
        {
            using (var s = Assets.Open("Widget.xaml"))
                Root = (Grid)XamlReader.Load(s);
            var deck = (Canvas)Root.FindName("Deck");
            All = new Dial("All models", animate);
            Fable = new Dial("Fable", animate);
            deck.Children.Add(All);
            deck.Children.Add(Fable);
            Options = (Button)Root.FindName("Options");
            Refresh = (Button)Root.FindName("Refresh");
            AllPeg = (Button)Root.FindName("AllPeg");
            FablePeg = (Button)Root.FindName("FablePeg");
            AllPeg.RenderTransform = new RotateTransform();
            FablePeg.RenderTransform = new RotateTransform();
            Options.Content = optionsCap;
            Refresh.Content = refreshCap;
            ToolTipService.SetShowDuration(Refresh, 20000);
            ToolTipService.SetShowOnDisabled(Refresh, true);
            ToolTipService.SetShowDuration(All, 20000);
            ToolTipService.SetShowDuration(Fable, 20000);
        }

        private static void Center(FrameworkElement e, double x, double y, double w, double h)
        {
            e.Width = w;
            e.Height = h;
            Canvas.SetLeft(e, x - w / 2);
            Canvas.SetTop(e, y - h / 2);
        }

        private static void PlaceDial(Dial dial, Button peg, DialSeat seat, Skin skin)
        {
            Center(dial, seat.X, seat.Y, 2 * seat.Radius, 2 * seat.Radius);
            dial.Apply(skin);

            // Start the peg at the right rim and rotate its artwork and hit area around the spindle.
            double orbit = .90 * seat.Radius;
            double size = .46 * seat.Radius;
            Center(peg, seat.X + orbit, seat.Y, size, size);
            var rotation = (RotateTransform)peg.RenderTransform;
            rotation.CenterX = size / 2 - orbit;
            rotation.CenterY = size / 2;
        }

        internal void SetSkin(Skin next)
        {
            Skin = next;
            next.Apply(Root.Resources);
            ((Image)Root.FindName("Housing")).Source = next.Art;
            PlaceDial(All, AllPeg, next.Left, next);
            PlaceDial(Fable, FablePeg, next.Right, next);
            Center(Options, next.Gear.X, next.Gear.Y, 26, 26);
            Center(Refresh, next.Jewel.X, next.Jewel.Y, 26, 26);
            optionsCap.Skin = next;
            refreshCap.Skin = next;
            optionsCap.InvalidateVisual();
            refreshCap.InvalidateVisual();
        }

        internal static string ResetText(Allowance a)
        {
            if (a == null || !a.Reset.HasValue)
                return "Reset time unavailable";
            var local = a.Reset.Value.ToLocalTime();
            return "Resets " + local.ToString("ddd, MMM d") + " at " + local.ToString("t");
        }

        private static void SetDial(Dial dial, Button peg, Allowance quota, string missing, WeeklyPace pace, DateTimeOffset now)
        {
            peg.Visibility = pace == null ? Visibility.Hidden : Visibility.Visible;
            string target = "Waiting for this allowance's reset time.";
            string help = target;
            if (pace != null)
            {
                ((RotateTransform)peg.RenderTransform).Angle = Dial.Angle((double)pace.Used);
                target = "Pace peg · " + WeeklyPace.Percent(pace.Used, "0.00") + " used by now";
                help = target + "\nNext checkpoint · " + pace.NextCaption() + "\nOpen weekly schedule";
            }
            peg.ToolTip = help;
            AutomationProperties.SetHelpText(peg, help);

            bool valid = quota != null && !quota.Expired(now);
            string detail = valid
                ? quota.Name + " · " + quota.UsedText + "% of its weekly allowance used" +
                  "\n" + target + (pace == null ? "" : " · " + pace.Difference(quota.Used)) + "\n" + ResetText(quota)
                : (quota == null ? missing : "This weekly window ended. Waiting for the next allowance.") + "\n" + target;
            dial.SetReading(valid ? quota : null, detail);
        }

        internal void SetReading(Reading reading, PaceTargets pace, DateTimeOffset now)
        {
            SetDial(All, AllPeg, reading == null ? null : reading.All, "Waiting for the all-models weekly allowance.", pace.All, now);
            SetDial(Fable, FablePeg, reading == null ? null : reading.Fable, reading == null ? "Waiting for a weekly Fable allowance." : reading.FableDetail, pace.Fable, now);
        }

        internal void SetStatus(string status, string detail, Color color, bool enabled)
        {
            refreshCap.Lamp = color;
            refreshCap.InvalidateVisual();
            Refresh.IsEnabled = enabled;
            Refresh.ToolTip = status + "\n" + detail + "\nRefresh usage (F5)";
            AutomationProperties.SetHelpText(Refresh, status + ". " + detail);
        }

        private sealed class Knob : FrameworkElement
        {
            internal Skin Skin;
            internal Color Lamp = Color.FromRgb(91, 197, 134);
            private readonly bool refresh;
            internal Knob(bool isRefresh)
            {
                refresh = isRefresh;
                Width = 17;
                Height = 17;
            }

            protected override void OnRender(DrawingContext dc)
            {
                if (Skin == null)
                    return;
                var c = new Point(8.5, 8.5);
                dc.DrawEllipse(Skin.Brush(Color.FromArgb(115, 14, 14, 12)), null, new Point(8.7, 9.1), 8.1, 7.8);
                dc.DrawEllipse(Skin.Gradient(90, Skin.LightMetal, Skin.Metal, Skin.DarkMetal), new Pen(Skin.Brush(Skin.DarkMetal), .7), c, 7.6, 7.6);
                if (!refresh)
                {
                    dc.DrawEllipse(Skin.Gradient(90, Skin.DarkMetal, Skin.Metal, Skin.LightMetal), new Pen(Skin.Brush(Skin.DarkMetal), .6), c, 5.9, 5.9);
                    dc.DrawEllipse(Skin.Brush(Skin.PlateInk), null, c, 3.6, 3.6);
                    var tooth = new Pen(Skin.Brush(Skin.PlateInk), 1.45);
                    for (int i = 0; i < 8; i++)
                    {
                        dc.PushTransform(new RotateTransform(i * 45, 8.5, 8.5));
                        dc.DrawLine(tooth, new Point(8.5, 3.7), new Point(8.5, 6.0));
                        dc.Pop();
                    }

                    dc.DrawEllipse(Skin.Brush(Skin.LightMetal), null, c, 1.5, 1.5);
                }
                else
                {
                    var glass = new RadialGradientBrush
                    {
                        GradientOrigin = new Point(.32, .22),
                        Center = new Point(.47, .42),
                        RadiusX = .66,
                        RadiusY = .66
                    };
                    glass.GradientStops.Add(new GradientStop(Color.FromRgb(232, 241, 208), 0));
                    glass.GradientStops.Add(new GradientStop(Lamp, .31));
                    glass.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(Lamp.R * .23), (byte)(Lamp.G * .28), (byte)(Lamp.B * .23)), 1));
                    dc.DrawEllipse(glass, new Pen(Skin.Brush(Skin.DarkMetal), .9), c, 5.65, 5.65);
                }
            }
        }
    }
}
