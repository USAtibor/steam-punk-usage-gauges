using System;
using System.IO;
using System.Media;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Clockwork
{
    // A separate surface lets the instrument keep its monitor, DPI, data sources and layout.
    internal sealed class PocketWatch : Window
    {
        internal enum PaceLight { Unknown, Emerald, Amber, Red }
        internal PaceLight Light { get; private set; }
        internal readonly Button Lid;
        private readonly Ellipse jewel = new Ellipse();
        private static readonly Lazy<BitmapImage> cover = new Lazy<BitmapImage>(LoadCover);

        private static BitmapImage LoadCover()
        {
            using (var stream = Assets.Open("pocket-watch.png"))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 328;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
        }

        internal PocketWatch(Style buttonStyle, bool interactive)
        {
            Title = "Steam Punk Usage Gauges - Pocket Watch";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Topmost = interactive;
            Width = 92;
            Height = 112;
            if (interactive)
            {
                // Start on the primary screen. Dock once more after WPF has applied per-monitor DPI.
                Left = Top = 0;
                SourceInitialized += delegate { Desktop.DockWatch(this); };
                Loaded += delegate { Desktop.DockWatch(this); };
            }
            else Left = Top = -15000;

            var face = new Canvas { Width = Width, Height = Height };
            var art = new Image {
                Source = cover.Value, Width = 82, Height = 102.46, Stretch = Stretch.Fill,
                Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 2, Direction = 270, Opacity = .66 }
            };
            RenderOptions.SetBitmapScalingMode(art, BitmapScalingMode.HighQuality);
            Canvas.SetLeft(art, 5);
            Canvas.SetTop(art, 4);
            face.Children.Add(art);

            // Match the stone in the engraving, leaving the original gold bezel visible.
            jewel.Width = jewel.Height = 6;
            Canvas.SetLeft(jewel, 42.93);
            Canvas.SetTop(jewel, 75.25);
            face.Children.Add(jewel);
            Lid = new Button { Style = buttonStyle, Content = face, Cursor = Cursors.Hand };
            AutomationProperties.SetName(Lid, "Restore usage gauges");
            AutomationProperties.SetAutomationId(Lid, "Restore");
            ToolTipService.SetInitialShowDelay(Lid, 300);
            ToolTipService.SetShowDuration(Lid, 20000);
            Content = Lid;
            Lid.Click += delegate { Close(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape || e.Key == Key.Return || e.Key == Key.Space ||
                    (e.Key == Key.W && Keyboard.Modifiers == ModifierKeys.Control))
                {
                    e.Handled = true;
                    Close();
                }
            };
        }

        internal void UpdateReadings(GaugeView[] views, DateTimeOffset now)
        {
            var text = new StringBuilder("Click to restore gauges");
            PaceLight worst = PaceLight.Unknown;
            foreach (var view in views)
            {
                text.AppendLine().Append(view.Spec.Name).Append("   ");
                if (view.Quota == null || view.Quota.Expired(now) || view.Source == null || view.Source.Stale(now))
                {
                    text.Append("No current reading");
                    continue;
                }
                text.Append(Display.Percent(view.Quota, now)).Append(" used");
                if (view.Source.Saved) text.Append(" (saved)");
                decimal used = view.Quota.Used;
                if (used >= 100) worst = PaceLight.Red;
                if (view.Pace == null) continue;
                decimal delta = Math.Round(used - view.Pace.Used, 1, MidpointRounding.AwayFromZero);
                var level = delta >= 10 ? PaceLight.Red : delta > 0 ? PaceLight.Amber : PaceLight.Emerald;
                if (level > worst) worst = level;
                text.Append("   ").Append(view.Pace.Difference(used));
            }
            string tip = text.ToString();
            if (!string.Equals(tip, Lid.ToolTip as string))
            {
                Lid.ToolTip = tip;
                AutomationProperties.SetHelpText(Lid, tip);
            }
            if (Light == worst && jewel.Fill != null) return;
            Light = worst;
            Color tint = worst == PaceLight.Red ? Color.FromRgb(255, 57, 29) :
                         worst == PaceLight.Amber ? Color.FromRgb(255, 177, 25) :
                         worst == PaceLight.Emerald ? Color.FromRgb(15, 219, 128) : Color.FromRgb(135, 158, 172);
            var glass = new RadialGradientBrush { GradientOrigin = new Point(.31, .22), RadiusX = .57, RadiusY = .58 };
            glass.GradientStops.Add(new GradientStop(Colors.White, 0));
            glass.GradientStops.Add(new GradientStop(tint, .32));
            glass.GradientStops.Add(new GradientStop(tint, .52));
            glass.GradientStops.Add(new GradientStop(Color.FromRgb(26, 19, 10), 1));
            glass.Freeze();
            jewel.Fill = glass;
            jewel.Effect = new DropShadowEffect { Color = tint, BlurRadius = 4, ShadowDepth = 0, Opacity = .65 };
        }

        // A brief, silent-by-default latch. The whole surface scales uniformly around its clasp.
        internal static void Transition(FrameworkElement surface, Point pivot, bool opening, Action finished)
        {
            var scale = new ScaleTransform();
            surface.RenderTransformOrigin = pivot;
            surface.RenderTransform = scale;
            var motion = new DoubleAnimation(opening ? .78 : 1, opening ? 1 : .78, TimeSpan.FromMilliseconds(145))
            {
                EasingFunction = new QuadraticEase { EasingMode = opening ? EasingMode.EaseOut : EasingMode.EaseIn }
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, motion);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, motion);
            var fade = new DoubleAnimation(opening ? 0 : 1, opening ? 1 : 0, motion.Duration);
            fade.Completed += delegate
            {
                if (surface.RenderTransform != scale) return;
                if (finished != null) finished();
                surface.BeginAnimation(UIElement.OpacityProperty, null);
                surface.RenderTransform = Transform.Identity;
            };
            surface.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        // Two quiet, damped metal taps. No audio file, device settings or network access.
        private static readonly Lazy<SoundPlayer> click = new Lazy<SoundPlayer>(MakeClick);
        private static SoundPlayer MakeClick()
        {
            const int rate = 22050, count = rate / 12;
            var wav = new MemoryStream();
            using (var writer = new BinaryWriter(wav, Encoding.ASCII, true))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + 2 * count);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(rate); writer.Write(2 * rate); writer.Write((short)2); writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(2 * count);
                for (int i = 0; i < count; ++i)
                {
                    double t = i / (double)rate;
                    double tap = Math.Sin(16900 * t) * Math.Exp(-270 * t);
                    if (t > .019) tap += Math.Sin(8900 * (t - .019)) * Math.Exp(-118 * (t - .019));
                    writer.Write((short)(3300 * tap));
                }
            }
            wav.Position = 0;
            return new SoundPlayer(wav);
        }
        internal static void PlayClick()
        {
            try { click.Value.Play(); }
            catch (InvalidOperationException) { }
            catch (TimeoutException) { }
        }
    }
}
