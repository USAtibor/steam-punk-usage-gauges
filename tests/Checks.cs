using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Clockwork
{
    internal static class Checks
    {
        private static int count;
        private static void Check(bool condition, string description)
        {
            if (!condition)
                throw new Exception(description);
            count++;
        }

        private static Reading Parse(string body)
        {
            return UsageReport.Parse(new JavaScriptSerializer().DeserializeObject("{\"rate_limits\":" + body + "}"), DateTimeOffset.UtcNow);
        }

        private static void ParserChecks()
        {
            var r = Parse(@"{'limits':[
                {'kind':'session','percent':99},
                {'kind':'weekly_all','percent':22,'percent_precise':22.3},
                {'kind':'weekly_scoped','percent':99,'scope':{'model':{'display_name':'Opus'}}},
                {'kind':'weekly_scoped','percent':67,'percent_precise':67.4,'is_active':false,'scope':{'model':{'display_name':'Fable'}}}]}".Replace('\'', '"'));
            Check(r.All.Used == 22.3m && r.Fable.Used == 67.4m, "Account and Fable keep Claude's reported usage and precision");
            r = Parse(@"{'seven_day':{'utilization':100},'model_scoped':[{'display_name':'Fable 5.2','utilization':0}]}".Replace('\'', '"'));
            Check(r.All.Used == 100 && r.Fable.Used == 0, "Legacy exhausted and fresh allowances");
            r = Parse(@"{'seven_day':{'utilization':31},'seven_day_opus':{'utilization':21}}".Replace('\'', '"'));
            Check(r.All.Used == 31 && r.Fable == null, "A missing Fable allowance stays unavailable");
            r = Parse(@"{'limits':[{'kind':'weekly_all','percent':null}],'seven_day':{'utilization':0.05},'seven_day_fable':{'utilization':99.98}}".Replace('\'', '"'));
            Check(r.All.UsedText == "<" + 0.1m.ToString(CultureInfo.CurrentCulture) &&
                r.Fable.UsedText == ">" + 99.9m.ToString(CultureInfo.CurrentCulture), "Partial usage stays distinguishable from zero and 100 percent");
            r = Parse(@"{'seven_day':{'utilization':17},'model_scoped':[{'display_name':'Fable 5.1','utilization':10},{'display_name':'Fable 5.2','utilization':45}]}".Replace('\'', '"'));
            Check(r.Fable == null && r.FableDetail.Contains("Fable 5.1") && r.FableDetail.Contains("Fable 5.2"), "Independent model allowances are never averaged");
            Check(r.FableDetail.Contains("10% used") && r.FableDetail.Contains("45% used"), "Separate model details also report consumption");
            r = Parse(@"{'seven_day':{'utilization':10,'resets_at':'2002-02-02T04:00:00Z'},'seven_day_breakdown':{'as_of':'2002-02-01T04:00:00Z'}}".Replace('\'', '"'));
            Check(r.Cached && r.All.Expired(DateTimeOffset.UtcNow), "Old and expired readings are detected");
            r = Parse(@"{'limits':[{'kind':'weekly_all','percent':30},{'kind':'weekly_scoped','percent':45,'scope':{'model':{'display_name':'Fable'}}}],
                'seven_day':{'resets_at':'2027-01-06T15:23:00Z'},'seven_day_fable':{'resets_at':'2027-01-08T15:23:00Z'}}".Replace('\'', '"'));
            Check(r.All.Reset.Value.Day == 6 && r.Fable.Reset.Value.Day == 8, "Legacy reset timestamps supplement modern percentage-only rows independently");
            bool clear = false;
            try
            {
                UsageReport.Parse(new JavaScriptSerializer().DeserializeObject("{\"rate_limits_available\":false}"), DateTimeOffset.UtcNow);
            }
            catch (UsageProblem problem)
            {
                clear = problem.ClearReading;
            }

            Check(clear, "Signing out clears account readings");
            var area = new System.Drawing.Rectangle(-1920, 0, 1920, 1040);
            Check(Desktop.Fit(area, -1850, 700, 420, 236).X == -1850 && Desktop.Fit(area, 600, 1030, 420, 236).Y == 804, "Window is recoverable across multi-monitor coordinate spaces");
            var saved = new Preferences
            {
                Theme = "aether",
                Size = 125,
                Pinned = false,
                X = -590,
                Y = 233
            };
            Check(saved.Save(), "Portable preference save");
            var loaded = Preferences.Load();
            Check(loaded.Theme == "aether" && loaded.Size == 125 && !loaded.Pinned && loaded.X == -590 && loaded.Y == 233, "Theme, size, pin and placement round-trip");
            Check(!loaded.SaturdayGoal, "A new installation follows the account's reset");
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "UsageMeter.settings.json"), "{\"Theme\":\"brass\",\"Size\":100}");
            Check(Preferences.Load().SaturdayGoal, "Older saved settings preserve the Saturday goal");
        }

        private static void PaceChecks()
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById("Mountain Standard Time");
            var saturday = new DateTimeOffset(2026, 12, 5, 19, 0, 0, TimeSpan.FromHours(-7));
            decimal[] used =
            {
                0m,
                14.30m,
                28.60m,
                42.90m,
                57.10m,
                71.40m,
                85.70m
            };
            for (int i = 0; i < 7; i++)
            {
                var p = new WeeklyPace(saturday.AddDays(i), zone);
                Check(p.Used == used[i] && p.NextIndex == i + 1, "Exact 7 PM checkpoint " + i);
            }

            var midpoint = new WeeklyPace(saturday.AddDays(3.5), zone);
            Check(midpoint.Used == 50m, "Rounded Tuesday and Wednesday checkpoints interpolate exactly");
            Check(midpoint.Difference(40m).Contains("under") && midpoint.Difference(60m).Contains("over") && midpoint.Difference(50m) == "On pace", "A lower actual usage means under pace");
            var reset = new WeeklyPace(saturday.AddDays(7), zone);
            Check(reset.Used == 0m && WeeklyPace.UsedAtCheckpoint[7] == 100m, "The pace target rolls back to zero on Saturday at 7 PM");
            Check(new WeeklyPace(saturday.AddDays(7).AddSeconds(-1), zone).Used > 99.999m, "Just before reset is the end of the previous allowance");
            Check(new WeeklyPace(saturday.AddDays(5), zone).NextCaption().Contains(WeeklyPace.Percent(85.7m, "0.00") + " used"), "Next checkpoint is expressed in usage");
            var beforeDst = new DateTimeOffset(2026, 3, 7, 19, 0, 0, TimeSpan.FromHours(-7));
            var afterDst = new DateTimeOffset(2026, 10, 31, 19, 0, 0, TimeSpan.FromHours(-6));
            var spring = new WeeklyPace(beforeDst.AddHours(11.5), zone);
            var fall = new WeeklyPace(afterDst.AddHours(12.5), zone);
            Check(spring.Used == 7.15m && fall.Used == 7.15m && spring.Checkpoints[1].Hour == 19 && fall.Checkpoints[1].Hour == 19, "Local 7 PM stays fixed across both DST transitions");
            var accountEnd = new DateTimeOffset(2026, 3, 11, 15, 23, 0, TimeSpan.Zero);
            var half = new WeeklyPace(accountEnd.AddDays(-3.5), zone, accountEnd);
            Check(half.Used == 50m && half.Checkpoints[7] == accountEnd && half.Checkpoints[0] == accountEnd.AddDays(-7), "An account week uses its exact reset instant");
            Check(half.Checkpoints[0].Hour + 1 == half.Checkpoints[7].Hour && half.Checkpoints[7].Minute == 23, "Account windows keep seven elapsed days across DST");
            Check(new WeeklyPace(accountEnd, zone, accountEnd).Used == 0m &&
                new WeeklyPace(accountEnd.AddDays(14), zone, accountEnd).Used == 0m, "A known weekly window rolls over at its reset");
        }

        private static BitmapSource Render(FrameworkElement element, double scale)
        {
            element.UpdateLayout();
            var image = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * scale), (int)Math.Ceiling(element.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            image.Render(element);
            image.Freeze();
            return image;
        }

        private static void Save(BitmapSource image, string filename)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = File.Create(filename))
                encoder.Save(stream);
        }

        private static FormattedText Label(string text, string font, double size, Color color)
        {
            return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font), size, Skin.Brush(color), 2d);
        }

        private static void Preview(string directory, BitmapSource[] skins)
        {
            Directory.CreateDirectory(directory);
            const int columns = 2, cellWidth = 420, rowHeight = 266, margin = 16, header = 44;
            int w = columns * cellWidth + margin * 2;
            int h = header + ((skins.Length + columns - 1) / columns) * rowHeight + margin * 2 + 17;
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                dc.DrawRectangle(Skin.Brush(Color.FromRgb(25, 30, 31)), null, new Rect(0, 0, w, h));
                dc.DrawText(Label("Steam Punk Usage Gauges", "Georgia", 25, Color.FromRgb(242, 223, 178)), new Point(margin + 10, margin));
                for (int i = 0; i < skins.Length; i++)
                {
                    var skin = Skin.AllSkins[i];
                    int x = margin + (i % columns) * cellWidth + 10;
                    int y = header + margin + (i / columns) * rowHeight;
                    dc.DrawImage(skins[i], new Rect(x, y, 400, 225));
                    dc.DrawText(Label(skin.Name, "Georgia", 16, skin.Ink), new Point(x, y + 232));
                    var model = Label(skin.Model, "Segoe UI", 11, skin.Muted);
                    dc.DrawText(model, new Point(x + 400 - model.Width, y + 236));
                }

                dc.DrawText(Label("Sample weekly usage", "Segoe UI", 10, Color.FromRgb(167, 176, 171)), new Point(16, h - 18));
            }

            var sheet = new RenderTargetBitmap(w * 2, h * 2, 192, 192, PixelFormats.Pbgra32);
            sheet.Render(drawing);
            Save(sheet, Path.Combine(directory, "UsageMeter-Skins.png"));
            Save(skins[0], Path.Combine(directory, "Brassworks.png"));
        }

        private static void DemoFrames(string directory, Widget widget, DateTimeOffset now)
        {
            var demo = new Reading
            {
                All = new Allowance { Name = "All models", Reset = now.AddDays(3.5) },
                Fable = new Allowance { Name = "Fable", Reset = now.AddDays(3.5), Used = 44m },
                AsOf = now
            };
            var frames = Directory.CreateDirectory(Path.Combine(directory, "demo-frames"));
            widget.ChooseSkin(Skin.Find("brass"));
            for (int i = 0; i <= 24; i++)
            {
                demo.All.Used = 32m + 1.5m * i;
                widget.ShowSample(demo, now);
                Save(Render(widget.Face, 1.5), Path.Combine(frames.FullName, i.ToString("00") + ".png"));
            }
        }

        private static bool PegAt(InstrumentFace face, Button peg, DialSeat seat, double percent)
        {
            face.Root.UpdateLayout();
            double radians = Dial.Angle(percent) * Math.PI / 180;
            var expected = new Point(seat.X + .9 * seat.Radius * Math.Cos(radians), seat.Y + .9 * seat.Radius * Math.Sin(radians));
            var center = peg.TranslatePoint(new Point(peg.ActualWidth / 2, peg.ActualHeight / 2), face.Root);
            var hit = face.Root.InputHitTest(expected) as DependencyObject;
            while (hit != null && hit != peg)
                hit = VisualTreeHelper.GetParent(hit);
            return (center - expected).Length < .1 && hit == peg;
        }

        private static void WindowChecks(string directory)
        {
            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };
            var widget = new Widget(new Preferences(), false)
            {
                Left = -15000,
                Top = -15000,
                ShowInTaskbar = false,
                ShowActivated = false
            };
            widget.Show();
            var date = new DateTime(2026, 12, 10, 19, 0, 0, DateTimeKind.Unspecified);
            var now = new DateTimeOffset(date, TimeZoneInfo.Local.GetUtcOffset(date));
            var sample = new Reading
            {
                All = new Allowance
                {
                    Used = 32m,
                    Name = "All models",
                    Reset = now.AddDays(2)
                },
                Fable = new Allowance
                {
                    Used = 81.4m,
                    Name = "Fable",
                    Reset = now.AddDays(2)
                },
                AsOf = now
            };
            widget.ShowSample(sample, now);
            var face = widget.Instrument;
            var frames = new BitmapSource[Skin.AllSkins.Length];
            for (int i = 0; i < frames.Length; i++)
            {
                widget.ChooseSkin(Skin.AllSkins[i]);
                widget.UpdateLayout();
                widget.Dispatcher.Invoke(new Action(delegate
                {
                }), DispatcherPriority.ApplicationIdle);
                Check(face.Skin == Skin.AllSkins[i], "Registered full housing is mounted");
                Check(Math.Abs(face.All.Needle - 32) < .001 && Math.Abs(face.Fable.Needle - 81.4) < .001, "Each analog hand shows the percentage used");
                Check(AutomationProperties.GetName(face.All).Contains("32% used") && face.All.ToolTip.ToString().Contains("under pace") &&
                    face.Fable.ToolTip.ToString().Contains("over pace"), "Accessible values and tooltips match the usage comparison");
                Check(PegAt(face, face.AllPeg, face.Skin.Left, 500.0 / 7) && PegAt(face, face.FablePeg, face.Skin.Right, 500.0 / 7),
                    "Both clickable pegs follow the reported Saturday reset");
                var targetText = WeeklyPace.Percent(500m / 7, "0.00") + " used by now";
                Check(face.AllPeg.ToolTip.ToString().Contains(targetText) && AutomationProperties.GetHelpText(face.FablePeg).Contains(targetText),
                    "The exact target is available on the pegs");
                var baseCenter = new Point((face.Skin.Gear.X + face.Skin.Jewel.X) / 2, (face.Skin.Gear.Y + face.Skin.Jewel.Y) / 2);
                Check(face.Root.InputHitTest(baseCenter) == face.Root.FindName("Housing"), "The bottom plate is bare housing");
                frames[i] = Render(widget.Face, 2);
                byte[] pixel = new byte[4];
                frames[i].CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
                Check(pixel[3] == 0, "The desktop is transparent outside the instrument");
            }

            if (directory != null)
                Preview(directory, frames);
            widget.ShowSample(sample, now.AddHours(12));
            Check(PegAt(face, face.AllPeg, face.Skin.Left, 550.0 / 7) && PegAt(face, face.FablePeg, face.Skin.Right, 550.0 / 7) &&
                face.All.Needle == 32 && face.Fable.Needle == 81.4, "The pegs advance between checkpoints without fresh usage");
            widget.ShowSample(sample, now.AddDays(2));
            Check(PegAt(face, face.AllPeg, face.Skin.Left, 0) && PegAt(face, face.FablePeg, face.Skin.Right, 0) &&
                !face.All.Used.HasValue && !face.Fable.Used.HasValue, "Both known pegs return to zero while the readings expire");
            widget.ShowSample(null, now);
            Check(face.AllPeg.Visibility == Visibility.Hidden && face.FablePeg.Visibility == Visibility.Hidden, "An unknown account schedule does not display a fictitious peg");
            widget.ChooseSchedule(true);
            Check(PegAt(face, face.AllPeg, face.Skin.Left, 71.4) && face.FablePeg.IsVisible, "The optional Saturday schedule works before a reading arrives");
            widget.ChooseSchedule(false);
            sample.Fable.Reset = now.AddDays(5);
            widget.ShowSample(sample, now);
            Check(PegAt(face, face.AllPeg, face.Skin.Left, 500.0 / 7) && PegAt(face, face.FablePeg, face.Skin.Right, 200.0 / 7), "Each peg follows its own account window");
            sample.Fable.Reset = now.AddDays(2);
            widget.ShowSample(sample, now);
            face.AllPeg.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var fromLeft = widget.OwnedWindows.OfType<PaceWindow>().Single();
            face.FablePeg.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(fromLeft.IsVisible && widget.OwnedWindows.OfType<PaceWindow>().Single() == fromLeft, "Either peg opens the weekly schedule");
            fromLeft.Close();
            Check(Dial.Angle(0) == 142 && Dial.Angle(50) == 270 && Dial.Angle(100) == 398, "The needle sweeps a calibrated 256 degree scale");
            var moving = new Dial("Needle check", true);
            moving.Apply(face.Skin);
            moving.SetReading(new Allowance { Used = 0m }, "Fresh allowance");
            Check(moving.Used.HasValue && moving.Needle == 0, "A fresh allowance points to zero used");
            moving.SetReading(new Allowance { Used = 100m }, "Exhausted allowance");
            var settle = new DispatcherFrame();
            var timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(820)
            };
            timer.Tick += delegate
            {
                timer.Stop();
                settle.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(settle);
            Check(Math.Abs(moving.Needle - 100) < .01 && face.Fable.Used == 81.4m, "The updated hand settles independently at 100 percent used");
            var overage = new Dial("Overage", false);
            overage.SetReading(new Allowance { Used = 103m }, "Reported usage");
            Check(overage.Needle == 100 && AutomationProperties.GetName(overage).Contains("103% used"), "The scale stops at 100 while preserving the source value");
            var missing = new Reading
            {
                All = sample.All,
                AsOf = now,
                FableDetail = "No weekly Fable allowance."
            };
            widget.ShowSample(missing, now);
            Check(!face.Fable.Used.HasValue && face.All.Used == 32m && face.FablePeg.Visibility == Visibility.Hidden && face.AllPeg.IsVisible,
                "A missing quota parks only its own needle and peg");
            sample.Fable.Reset = now.AddSeconds(-1);
            widget.ShowSample(sample, now);
            Check(!face.Fable.Used.HasValue, "An expired window never presents an old needle as current");
            sample.Fable.Reset = now.AddDays(2);
            widget.ShowSample(sample, now);
            widget.OptionsForSize(80);
            widget.UpdateLayout();
            Check(widget.Width == 384 && widget.Height == 216, "Compact instrument size");
            var menu = widget.CreateMenu(face.Options);
            menu.ApplyTemplate();
            bool before = widget.Topmost;
            ((MenuItem)menu.Items[3]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(before != widget.Topmost, "Pin menu toggles");
            var gallery = new Gallery(widget, face.Skin, widget.ChooseSkin);
            Check(gallery.Cards.Children.Count == Skin.AllSkins.Length && gallery.Cards.Columns == 3 &&
                Skin.AllSkins.Select(s => s.Id).Distinct().Count() == 8, "All eight skins have distinct IDs and fit a three-column gallery");
            ((Button)gallery.Cards.Children[0]).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(face.Skin.Id == "brass", "Gallery changes the complete instrument");
            var secondGallery = new Gallery(widget, face.Skin, widget.ChooseSkin);
            int deco = Array.FindIndex(Skin.AllSkins, s => s.Id == "deco");
            ((Button)secondGallery.Cards.Children[deco]).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(face.Skin.Id == "deco" && Skin.Find("deco") == face.Skin, "A new appearance can be selected and restored by its saved ID");
            widget.ChooseSkin(Skin.Find("brass"));
            var panel = new PaceWindow(widget, face.Skin);
            panel.Update(new PaceTargets(sample, now, TimeZoneInfo.Local, false), sample, now, "Sample readings", false);
            var layout = (FrameworkElement)panel.Content;
            layout.Measure(new Size(434, 800));
            layout.Arrange(new Rect(0, 0, 434, layout.DesiredSize.Height));
            layout.UpdateLayout();
            Check(layout.ActualHeight > 300 && layout.ActualHeight < 650, "The complete pace schedule fits its panel");
            if (directory != null)
            {
                Save(Render(layout, 2), Path.Combine(directory, "UsageMeter-Weekly-Pace.png"));
                DemoFrames(directory, widget, now);
            }
            panel.Close();
            widget.Close();
            app.Shutdown();
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                ParserChecks();
                PaceChecks();
                if (args.Contains("--live"))
                {
                    var live = ClaudeUsage.Read(CancellationToken.None);
                    Check((live.All != null && live.All.Reset.HasValue) || (live.Fable != null && live.Fable.Reset.HasValue),
                        "The signed-in account reports a weekly allowance and its reset");
                    Console.WriteLine("Live weekly usage and reset verified.");
                }

                int p = Array.IndexOf(args, "--preview");
                WindowChecks(p >= 0 ? args[p + 1] : null);
                Console.WriteLine("{0} checks passed.", count);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                return 1;
            }
        }
    }
}
