using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Clockwork
{
    internal sealed class Dial : FrameworkElement
    {
        internal static readonly DependencyProperty NeedleProperty = DependencyProperty.Register("Needle", typeof(double), typeof(Dial), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
        internal readonly string Caption;
        private readonly bool animate;
        private Skin skin;
        private DrawingGroup scale;
        private bool manual, saved;
        private bool noWeeklyReset;
        internal bool NoWeeklyReset
        {
            get { return noWeeklyReset; }
            set
            {
                if (noWeeklyReset == value) return;
                noWeeklyReset = value;
                InvalidateVisual();
            }
        }
        private string printed = "—";
        internal decimal? Used { get; private set; }

        internal double Needle
        {
            get
            {
                return (double)GetValue(NeedleProperty);
            }
        }

        private static readonly Typeface Roman = new Typeface(new FontFamily("Georgia"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        private static readonly Typeface Engraved = new Typeface(new FontFamily("Bahnschrift SemiCondensed, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        internal Dial(string caption, bool animate)
        {
            Caption = caption;
            this.animate = animate;
            Focusable = true;
        }

        internal void Apply(Skin next)
        {
            skin = next;
            scale = new DrawingGroup();
            using (var dc = scale.Open())
                Engrave(dc);
            scale.Freeze();
            InvalidateVisual();
        }

        internal static double Angle(double pct)
        {
            return 142 + 256 * Math.Max(0, Math.Min(100, pct)) / 100;
        }

        private static Point At(double deg, double radius)
        {
            double rad = deg * Math.PI / 180;
            return new Point(radius * Math.Cos(rad), radius * Math.Sin(rad));
        }

        internal void SetReading(Allowance allowance, string detail)
        {
            decimal? percent = allowance == null ? (decimal?)null : allowance.Used;
            if (Used != percent)
            {
                double before = Needle;
                bool glide = animate && Used.HasValue && percent.HasValue && SystemParameters.ClientAreaAnimation;
                Used = percent;
                printed = allowance == null ? "—" : allowance.UsedText + "%";
                BeginAnimation(NeedleProperty, null);
                if (percent.HasValue)
                {
                    double end = (double)Math.Min(100m, percent.Value);
                    SetValue(NeedleProperty, end);
                    if (glide)
                        BeginAnimation(NeedleProperty, new DoubleAnimation(before, end, TimeSpan.FromMilliseconds(620)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
                }

                InvalidateVisual();
            }

            ToolTip = detail;
            AutomationProperties.SetName(this, Caption + " · " + (allowance == null ? "unavailable" : printed + " used"));
            AutomationProperties.SetHelpText(this, detail);
        }

        // Never put a placeholder on the numeric scale. Give an empty dial a short
        // state and show the full per-provider explanation on hover.
        internal void ShowStatus(UsageSource source, DateTimeOffset now)
        {
            if (manual != source.Manual || saved != source.Saved)
            {
                manual = source.Manual;
                saved = source.Saved;
                InvalidateVisual();
            }
            if (!Used.HasValue)
            {
                string state = source.Checking ? "WAIT" :
                    source.Problem != null && source.Problem.RetrySoon ? "RETRY" : "-";
                if (printed != state)
                {
                    printed = state;
                    InvalidateVisual();
                }
            }
            if (source.Manual || saved || source.Checking || source.Stale(now))
            {
                string help = source.Detail(now) + "\n" + ToolTip;
                ToolTip = help;
                AutomationProperties.SetHelpText(this, help);
            }
        }

        private static Geometry Polygon(params Point[] points)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(points[0], true, true);
                for (int i = 1; i < points.Length; i++)
                    c.LineTo(points[i], true, false);
            }

            g.Freeze();
            return g;
        }

        private static void Text(DrawingContext dc, string text, Typeface type, double size, Color ink, double y, double x = 0, double maxWidth = double.PositiveInfinity)
        {
            var f = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, type, size, Skin.Brush(ink), 2d);
            if (f.Width > maxWidth) f.SetFontSize(size * maxWidth / f.Width);
            dc.DrawText(f, new Point(x - f.Width / 2, y - f.Height / 2));
        }

        private void Engrave(DrawingContext dc)
        {
            var ink = skin.DialInk;
            var soft = Color.FromArgb(174, ink.R, ink.G, ink.B);
            dc.DrawEllipse(null, new Pen(Skin.Brush(soft), .65), new Point(0, 0), 96.5, 96.5);
            for (int i = 0; i <= 100; i++)
            {
                bool index = i % 25 == 0, major = i % 5 == 0;
                double ang = Angle(i);
                var pen = new Pen(Skin.Brush(major ? ink : soft), index ? 2.55 : major ? 1.8 : .9);
                dc.DrawLine(pen, At(ang, 93), At(ang, index ? 77.5 : major ? 81 : 87));
                if (index)
                {
                    bool endpoint = i == 0 || i == 100;
                    var p = At(ang, endpoint ? 70.5 : 65.2);
                    Text(dc, i.ToString(CultureInfo.InvariantCulture), Roman, 16.1, ink, p.Y - (endpoint ? 3 : 0), p.X);
                }
            }

            Text(dc, Caption.ToUpperInvariant(), Engraved, 18.5, ink, 27.6, maxWidth: 102);
            // The small inset is a direct percentage reading on the dial face.
            var surround = Skin.Gradient(90, skin.DarkMetal, skin.LightMetal, skin.DarkMetal);
            dc.DrawRoundedRectangle(surround, new Pen(Skin.Brush(skin.DarkMetal), .9), new Rect(-39.5, 45, 79, 29), 4, 4);
            dc.DrawRoundedRectangle(Skin.Gradient(90, Color.FromRgb(16, 21, 21), Color.FromRgb(40, 41, 36)), null, new Rect(-37.9, 46.6, 75.8, 25.8), 2.7, 2.7);
        }

        private void DrawNeedle(DrawingContext dc)
        {
            dc.PushTransform(new RotateTransform(Angle(Needle)));
            var points = new[]
            {
                new Point(-13, 0),
                new Point(-10, -3.2),
                new Point(4, -3.4),
                new Point(61, -1.9),
                new Point(85, 0),
                new Point(61, 1.9),
                new Point(4, 3.4),
                new Point(-10, 3.2)
            };
            var shape = Polygon(points);
            dc.PushTransform(new TranslateTransform(1.1, 1.65));
            dc.DrawGeometry(Skin.Brush(Color.FromArgb(85, 12, 12, 12)), null, shape);
            dc.Pop();
            dc.DrawGeometry(Skin.Brush(skin.HandDark), new Pen(Skin.Brush(skin.HandEdge), .7), shape);
            dc.DrawGeometry(Skin.Brush(skin.HandLight), null, Polygon(new Point(-12, -.2), new Point(3, -2.7), new Point(81, 0), new Point(0, .1)));
            dc.DrawEllipse(Skin.Brush(skin.HandDark), new Pen(Skin.Brush(skin.HandEdge), .8), new Point(-12, 0), 4.0, 4.0);
            dc.DrawEllipse(Skin.Brush(skin.Metal), null, new Point(-12, 0), 1.7, 1.7);
            dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (scale == null || ActualWidth < 1 || ActualHeight < 1)
                return;
            dc.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
            dc.PushTransform(new ScaleTransform(ActualWidth / 200, ActualHeight / 200));
            dc.DrawDrawing(scale);
            Text(dc, saved ? "SAVED" : manual ? "MANUAL" : NoWeeklyReset ? "USED" : "THIS WEEK", Engraved, 11.3, skin.DialInk, 83.2);
            Text(dc, printed, Engraved, printed.Length > 5 ? 17.9 : 20.4, skin.Ink, 59.8);
            if (Used.HasValue)
                DrawNeedle(dc);
            dc.DrawEllipse(Skin.Gradient(90, skin.LightMetal, skin.Metal, skin.DarkMetal), new Pen(Skin.Brush(skin.HandEdge), 1.0), new Point(0, 0), 7.7, 7.7);
            dc.DrawEllipse(Skin.Gradient(90, skin.Metal, skin.LightMetal), new Pen(Skin.Brush(skin.DarkMetal), .65), new Point(0, 0), 4.25, 4.25);
            dc.DrawLine(new Pen(Skin.Brush(skin.DarkMetal), 1.1), new Point(-2.4, 1.3), new Point(2.4, -1.3));
            if (IsKeyboardFocused)
                dc.DrawEllipse(null, new Pen(Skin.Brush(skin.Marker), 1.2), new Point(0, 0), 98, 98);
            dc.Pop();
            dc.Pop();
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new DialPeer(this);
        }

        private sealed class DialPeer : FrameworkElementAutomationPeer, IRangeValueProvider
        {
            private Dial Dial
            {
                get
                {
                    return (Dial)Owner;
                }
            }

            internal DialPeer(Dial owner) : base(owner)
            {
            }

            protected override string GetClassNameCore()
            {
                return "AnalogDial";
            }

            protected override string GetLocalizedControlTypeCore()
            {
                return "analog gauge";
            }

            public override object GetPattern(PatternInterface pattern)
            {
                return pattern == PatternInterface.RangeValue && Dial.Used.HasValue ? this : base.GetPattern(pattern);
            }

            public bool IsReadOnly
            {
                get
                {
                    return true;
                }
            }

            public double Maximum
            {
                get
                {
                    return 100;
                }
            }

            public double Minimum
            {
                get
                {
                    return 0;
                }
            }

            public double Value
            {
                get
                {
                    return (double)Math.Min(100m, Dial.Used.GetValueOrDefault());
                }
            }

            public double SmallChange
            {
                get
                {
                    return double.NaN;
                }
            }

            public double LargeChange
            {
                get
                {
                    return double.NaN;
                }
            }

            public void SetValue(double value)
            {
                throw new InvalidOperationException("The gauge reports a read-only allowance.");
            }
        }
    }
}
