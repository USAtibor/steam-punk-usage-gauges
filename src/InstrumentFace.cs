using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace Clockwork
{
    internal sealed class InstrumentFace
    {
        internal sealed class Slot
        {
            internal readonly Dial Dial;
            internal readonly Button Peg, Plate;
            internal readonly Register Readout;
            internal readonly GaugeSpec Spec;
            internal DialSeat Seat;
            internal Slot(GaugeSpec spec, bool animate, InstrumentFace face)
            {
                Spec = spec;
                Dial = new Dial(spec.Name, animate);
                Peg = face.MakeButton("PacePegButton", spec.Id + "Peg", spec.Id);
                Peg.RenderTransform = new RotateTransform();
                AutomationProperties.SetName(Peg, spec.Name + " pace peg. Open weekly schedule");
                Readout = new Register(spec.Name.ToUpperInvariant());
                Plate = face.MakeButton("HardwareButton", spec.Id + "Plate", spec.Id);
                Plate.Content = Readout;
                Plate.Visibility = Visibility.Collapsed;
                face.deck.Children.Add(Dial);
                ToolTipService.SetShowDuration(Dial, 20000);
            }
        }

        internal readonly Grid Root;
        internal readonly Button Options, Refresh, Resets, Fold;
        private readonly Canvas deck;
        private readonly bool animate;
        private readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>();
        internal Slot this[string id] { get { return slots[id]; } }
        internal bool Contains(string id) { return slots.ContainsKey(id); }
        internal int Count { get { return slots.Count; } }
        private readonly Knob optionsCap = new Knob(false), refreshCap = new Knob(true);
        private readonly Register counter = new Register(null);
        internal Skin Skin { get; private set; }
        internal event Action<string> Selected;
        internal InstrumentFace(bool animate)
        {
            this.animate = animate;
            using (var s = Assets.Open("Widget.xaml")) Root = (Grid)XamlReader.Load(s);
            deck = (Canvas)Root.FindName("Deck");
            Options = (Button)Root.FindName("Options");
            Refresh = (Button)Root.FindName("Refresh");
            Fold = (Button)Root.FindName("Fold");
            Options.Content = optionsCap;
            Refresh.Content = refreshCap;
            Resets = MakeButton("HardwareButton", "Resets", "codex");
            Resets.Content = counter;
            ToolTipService.SetShowDuration(Refresh, 20000);
            ToolTipService.SetShowOnDisabled(Refresh, true);
        }

        private Button MakeButton(string style, string id, string key)
        {
            var button = new Button { Style = (Style)Root.FindResource(style) };
            Panel.SetZIndex(button, 3);
            AutomationProperties.SetAutomationId(button, id);
            ToolTipService.SetShowDuration(button, 20000);
            button.Click += delegate { if (Selected != null) Selected(key); };
            deck.Children.Add(button);
            return button;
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

        internal void SetSkin(Skin next, GaugeSpec[] gauges, int columns)
        {
            Skin = next;
            next.Apply(Root.Resources);
            slots.Clear();
            deck.Children.Clear();
            deck.Children.Add(Options);
            deck.Children.Add(Refresh);
            deck.Children.Add(Resets);
            deck.Children.Add(Fold);
            Resets.Visibility = Visibility.Collapsed;
            int rows = (gauges.Length + columns - 1) / columns;
            int wide = (gauges.Length + rows - 1) / rows;
            Root.Width = RowWidth(wide);
            Root.Height = rows * 270;
            int at = 0;
            for (int row = 0; row < rows; row++)
            {
                int n = (gauges.Length - at + rows - row - 1) / (rows - row);
                double x = (Root.Width - RowWidth(n)) / 2, y = row * 270;
                Housing(n, x, y);
                var items = new List<Slot>();
                for (int i = 0; i < n; i++)
                {
                    var spec = gauges[at++];
                    var slot = new Slot(spec, animate, this);
                    var seat = i % 2 == 0 ? next.Left : next.Right;
                    slot.Seat = new DialSeat(x + next.Left.X + i * Pitch, y + seat.Y, seat.Radius);
                    PlaceDial(slot.Dial, slot.Peg, slot.Seat, next);
                    slots.Add(spec.Id, slot);
                    items.Add(slot);
                }
                Plates(items, x, y, row == 0);
            }
            optionsCap.Skin = refreshCap.Skin = next;
            optionsCap.InvalidateVisual();
            refreshCap.InvalidateVisual();
        }

        private double Pitch { get { return Skin.Right.X - Skin.Left.X; } }
        private double RowWidth(int n)
        {
            return (n % 2 == 0 ? 480 + (n - 2) * Pitch : 2 * Skin.Left.X + (n - 1) * Pitch);
        }

        private void Piece(double x, double y, double from, double to, double mirror)
        {
            var art = new Image { Width = 480, Height = 270, Source = Skin.Art, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(art, BitmapScalingMode.HighQuality);
            art.Clip = new RectangleGeometry(new Rect(from, 0, to - from, 270));
            if (mirror > 0) art.RenderTransform = new ScaleTransform(-1, 1, mirror, 0);
            Canvas.SetLeft(art, x);
            Canvas.SetTop(art, y);
            Panel.SetZIndex(art, -3);
            deck.Children.Add(art);
        }

        private void Housing(int count, double x, double y)
        {
            // Every join runs along a spindle hidden under the vector dial.
            double l = Skin.Left.X, r = Skin.Right.X;
            if (count == 1)
            {
                Piece(x, y, 0, l + .5, 0);
                Piece(x, y, 0, l + .5, l);
                return;
            }
            for (int i = 0; i < count - 1; i++)
            {
                bool flip = i % 2 == 1, last = i == count - 2;
                Piece(x + (flip ? i - 1 : i) * Pitch, y, i == 0 || (last && flip) ? 0 : l - .6,
                    last && !flip ? 480 : r + .6, flip ? r : 0);
            }
        }

        private void Plates(List<Slot> items, double x, double top, bool controls)
        {
            int n = items.Count;
            double left = x + Skin.Gear.X;
            double right = x + RowWidth(n) - (n % 2 == 0 ? 480 - Skin.Jewel.X : Skin.Gear.X);
            double y = top + (Skin.Gear.Y + Skin.Jewel.Y) / 2;
            if (n == 1)
            {
                left = x + 31;
                right = x + RowWidth(1) - 31;
                var basePlate = new Pedestal(Skin);
                Center(basePlate, (left + right) / 2, y, right - left + 30, 46);
                Panel.SetZIndex(basePlate, -2);
                deck.Children.Add(basePlate);
            }
            if (controls)
            {
                // The clasp replaces a stud on the middle bridge, or sits on the single dial's foot.
                double claspX = x + Skin.Left.X + (n == 1 ? 0 : (n / 2 - .5) * Pitch);
                double claspY = Skin.Id == "deco" ? 79 : Skin.Left.Y;
                if (Skin.Id == "copper") claspY = 144;
                if (Skin.Id == "aether") claspY = 67;
                Center(Fold, claspX, n == 1 ? y - 31 : top + claspY, 30, 30);
                Center(Options, left, y, 26, 26);
                Center(Refresh, right, y, 26, 26);
            }
            else
            {
                foreach (double position in new[] { left, right })
                {
                    var stud = new Knob(false) { Skin = Skin };
                    Center(stud, position, y, 17, 17);
                    deck.Children.Add(stud);
                }
            }

            bool codex = items.Any(i => i.Spec.Id == "codex");
            bool claude = items.Any(i => i.Spec.Id == "claude");
            var plates = new List<Slot>();
            foreach (var item in items)
            {
                if (item.Spec.Id == "fable" && claude) continue;
                if (item.Spec.Id == "codex")
                {
                    if (n >= 4) plates.Add(item);
                    plates.Add(null); // brass reset register
                }
                else if (n > 2 || !codex) plates.Add(item);
            }
            const double gap = 5;
            double available = right - left - 28 - gap * (plates.Count - 1);
            double brass = plates.Count == 1 ? Math.Min(112, available) : 82;
            double width = (available - (codex ? brass : 0)) / Math.Max(1, plates.Count - (codex ? 1 : 0));
            double edge = left + 14;
            foreach (var slot in plates)
            {
                if (slot == null)
                {
                    Center(Resets, plates.Count == 1 ? (left + right) / 2 : edge + brass / 2, y, brass + 2, 34);
                    counter.Mount(Skin, brass, 30);
                    Resets.Visibility = Visibility.Visible;
                    edge += brass + gap;
                    continue;
                }
                slot.Plate.Visibility = Visibility.Visible;
                Center(slot.Plate, edge + width / 2, y, width + 2, 30);
                slot.Readout.Mount(Skin, width, width < 100 ? 29 : 24);
                edge += width + gap;
            }
        }

        private sealed class Pedestal : FrameworkElement
        {
            private readonly Skin skin;
            internal Pedestal(Skin s) { skin = s; }
            protected override void OnRender(DrawingContext dc)
            {
                double width = ActualWidth;
                var trim = Skin.Gradient(90, skin.DarkMetal, skin.LightMetal, skin.Metal, skin.DarkMetal, skin.LightMetal, skin.DarkMetal);
                var edge = new Pen(Skin.Brush(skin.DarkMetal), 1.1);
                dc.DrawRoundedRectangle(trim, edge, new Rect(width * .31, -12, width * .38, 35), 9, 9);
                dc.DrawRoundedRectangle(trim, edge, new Rect(0, 4, width, 38), 18, 18);
                dc.DrawRoundedRectangle(Skin.Gradient(90, skin.Shade, skin.Enamel, skin.Shade), edge, new Rect(3, 8, width - 6, 30), 14, 14);
                dc.DrawRoundedRectangle(trim, edge, new Rect(15, 41, width - 30, 3.5), 1.5, 1.5);
            }
        }

        internal static string ResetText(Allowance a)
        {
            if (a == null || !a.Reset.HasValue)
                return "Reset time unavailable";
            var local = a.Reset.Value.ToLocalTime();
            return "Resets " + local.ToString("ddd, MMM d") + " at " + local.ToString("t");
        }

        private static void SetDial(Dial dial, Button peg, Allowance quota, string missing, WeeklyPace pace, DateTimeOffset now, bool unbounded)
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
            if (unbounded && valid) detail = quota.Name + " " + quota.UsedText + "% used. No reset scheduled.";
            dial.SetReading(valid ? quota : null, detail);
        }

        internal void SetReading(GaugeView[] views, DateTimeOffset now, bool interactive)
        {
            foreach (var view in views)
            {
                var slot = slots[view.Spec.Id];
                var a = view.Quota;
                bool unbounded = view.Spec.Custom && (a == null || !a.Reset.HasValue);
                slot.Dial.NoWeeklyReset = unbounded;
                SetDial(slot.Dial, slot.Peg, a, view.Missing, view.Pace, now, unbounded);
                if (interactive && view.Source != null) slot.Dial.ShowStatus(view.Source, now);
                if (view.Spec.Id == "codex")
                {
                    int? resets = Display.ResetCount(view.Data, now);
                    counter.SetValueText(resets.HasValue ? resets.Value.ToString("00") : "-", resets ?? 0);
                    string explanation = Display.ResetDetail(view.Data, now) + "\nOpen usage and resets. This does not spend a reset.";
                    Resets.ToolTip = explanation;
                    AutomationProperties.SetName(Resets, explanation);
                }

                if (view.Spec.Id == "claude" || view.Spec.Id == "codex")
                {
                    SetPlate(slot.Plate, slot.Readout, view.Data, view.Spec.Name, now);
                    continue;
                }
                bool timed = a != null && a.Reset.HasValue && !a.Expired(now);
                string note = view.Spec.Id == "gemini" ? "Antigravity \u00b7 Shared Gemini week, including Neon" :
                    view.Spec.Id == "grok" ? GrokUsage.Title : view.Spec.Name;
                if (view.Spec.Custom && unbounded)
                {
                    slot.Readout.SetValueText(Display.Percent(a, now), a == null ? 0 : a.Used, false, "USED");
                    note += " \u00b7 " + Display.Percent(a, now) + " used";
                }
                else
                {
                    slot.Readout.SetValueText(timed ? Display.Countdown(a.Reset.Value, now) : "-", 0, true);
                    note += "\n" + (timed ? ResetText(a) : "Waiting for a weekly reset time.");
                }
                note += "\nOpen " + view.Spec.Name + " usage and resets";
                slot.Plate.ToolTip = note;
                AutomationProperties.SetName(slot.Plate, note);
            }
        }

        private static void SetPlate(Button button, Register plate, Reading source, string name, DateTimeOffset now)
        {
            var session = source == null ? null : source.Session;
            var weekly = source == null ? null : source.All;
            string note;
            if (session == null && weekly != null && weekly.Reset.HasValue && !weekly.Expired(now))
            {
                plate.SetValueText(Display.Countdown(weekly.Reset.Value, now), 0, true);
                note = name + " weekly allowance · " + ResetText(weekly);
            }
            else
            {
                plate.SetValueText(Display.SessionText(source, now), session == null ? 0 : session.Used);
                note = Display.ShortDetail(source, name, now);
            }
            note += "\nOpen usage and resets";
            button.ToolTip = note;
            AutomationProperties.SetName(button, note);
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
