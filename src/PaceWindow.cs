using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clockwork
{
    internal sealed class PaceWindow : InstrumentPanel
    {
        private readonly TextBlock target = Label("", 17, "Ink"), zone = Label("", 11, "Muted");
        private readonly TextBlock reserve = Label("", 14, "LightMetal"), freshness = Label("", 11, "Muted");
        private readonly TextBlock[,] weekly, shortTerm, checkpoints = new TextBlock[8, 3];
        private readonly Border[] rows = new Border[8];
        private readonly Button[] selectors;
        private readonly string[] sessionIds;
        private readonly Grid schedule;
        internal PaceWindow(Widget owner, Skin skin) : base(owner, skin, "Usage and resets", 510)
        {
            var specs = owner.Active;
            var titles = specs.Select(g => g.Name).ToArray();
            weekly = new TextBlock[titles.Length, 5];
            selectors = new Button[titles.Length];
            sessionIds = specs.Where(g => g.Id == "claude" || g.Id == "codex" || g.Id == "gemini").Select(g => g.Id).ToArray();
            shortTerm = new TextBlock[sessionIds.Length, 4];
            reserve.TextWrapping = TextWrapping.Wrap;
            reserve.Margin = new Thickness(4, 2, 4, 2);
            if (sessionIds.Contains("codex")) Body.Children.Add(reserve);
            var resetInfo = new DockPanel { Margin = new Thickness(4, 0, 0, 6) };
            var account = new Button {
                Style = owner.FlatButton, Width = 132, Height = 22,
                Content = Label("ChatGPT usage \u2197", 12, "LightMetal"),
                ToolTip = "Open the ChatGPT usage page in your browser"
            };
            AutomationProperties.SetName(account, "Open ChatGPT usage in the browser");
            account.Click += delegate { owner.OpenCodexUsage(); };
            DockPanel.SetDock(account, Dock.Right);
            resetInfo.Children.Add(account);
            resetInfo.Children.Add(Label("Scheduled resets below happen automatically.", 11.5, "Muted"));
            if (sessionIds.Contains("codex")) Body.Children.Add(resetInfo);
            double[] widths = { 1.15, .75, .8, 1.45, 1.7 };
            Body.Children.Add(Row(new[] { "SERVICE", "USED", "PACE", "DIFFERENCE", "RESETS" }, widths));
            for (int i = 0; i < titles.Length; i++)
            {
                string key = specs[i].Id;
                var button = new Button {
                    Content = Row(new[] { titles[i], "", "", "", "" }, widths, weekly, i),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(0), BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = "View the " + titles[i] + " weekly checkpoints"
                };
                var border = new FrameworkElementFactory(typeof(Border));
                border.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
                border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
                border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
                button.Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
                button.Click += delegate { owner.ShowPace(key); };
                selectors[i] = button;
                Body.Children.Add(button);
            }
            Rule(Body);
            if (sessionIds.Length != 0)
            {
                double[] sessionWidths = { 1.15, .75, 2.25, 1.7 };
                Body.Children.Add(Row(new[] { "5 HOURS", "USED", "TIME LEFT", "RESETS" }, sessionWidths));
                for (int i = 0; i < sessionIds.Length; i++)
                    Body.Children.Add(Row(new[] { specs.First(s => s.Id == sessionIds[i]).Name, "", "", "" }, sessionWidths, shortTerm, i));
                Rule(Body);
            }
            target.FontFamily = new FontFamily("Bahnschrift SemiCondensed, Segoe UI");
            target.Margin = new Thickness(4, 4, 0, 2);
            Body.Children.Add(target);
            zone.TextWrapping = TextWrapping.Wrap;
            zone.Margin = new Thickness(4, 0, 0, 4);
            Body.Children.Add(zone);
            double[] scheduleWidths = { 2, .75, 1.05 };
            schedule = Row(new[] { "LOCAL CHECKPOINT", "DAILY GOAL", "TOTAL USED" }, scheduleWidths);
            Body.Children.Add(schedule);
            for (int i = 0; i < 8; i++)
            {
                rows[i] = new Border { CornerRadius = new CornerRadius(2), Child = Row(new[] { "", "", "" }, scheduleWidths, checkpoints, i) };
                Body.Children.Add(rows[i]);
            }
            Rule(Body);
            freshness.Margin = new Thickness(4, 3, 4, 0);
            freshness.TextWrapping = TextWrapping.Wrap;
            Body.Children.Add(freshness);
        }

        private static Grid Row(string[] labels, double[] widths, TextBlock[,] cells = null, int row = 0)
        {
            var g = new Grid { MinHeight = cells == null ? 21 : 23, Margin = new Thickness(5, 0, 5, 0) };
            for (int i = 0; i < widths.Length; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i], GridUnitType.Star) });
                var text = Label(labels[i], cells == null ? 10.5 : 12.3, cells == null ? "LightMetal" : "Ink");
                text.HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                if (cells == null || i == 0) text.FontWeight = FontWeights.SemiBold;
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                Grid.SetColumn(text, i);
                g.Children.Add(text);
                if (cells != null) cells[row, i] = text;
            }
            return g;
        }

        internal static string Reset(Allowance a, DateTimeOffset now)
        {
            if (a == null || !a.Reset.HasValue) return "—";
            return a.Expired(now) ? "Refreshing" : a.Reset.Value.ToLocalTime().ToString("ddd") + "  " + a.Reset.Value.ToLocalTime().ToString("t");
        }

        internal void Update(GaugeView[] views, DateTimeOffset now, string status, string detail, string selectedId)
        {
            int selected = Math.Max(0, Array.FindIndex(views, v => v.Spec.Id == selectedId));
            var cx = views.FirstOrDefault(v => v.Spec.Id == "codex");
            reserve.Text = cx == null ? "" : Display.ResetDetail(cx.Data, now);
            var highlight = Skin.Brush(Color.FromArgb(33, 250, 226, 178));
            for (int i = 0; i < views.Length; i++)
            {
                var a = views[i].Quota;
                var p = views[i].Pace;
                weekly[i, 0].Text = (i == selected ? "▸ " : "") + views[i].Spec.Name;
                weekly[i, 1].Text = Display.Percent(a, now);
                weekly[i, 2].Text = p == null ? "—" : WeeklyPace.Percent(p.Used, "0.#");
                weekly[i, 3].Text = a == null || a.Expired(now) || p == null ? "—" : p.Difference(a.Used).Replace(" pace", "");
                weekly[i, 4].Text = Reset(a, now);
                selectors[i].Background = i == selected ? highlight : Brushes.Transparent;
                AutomationProperties.SetName(selectors[i], views[i].Spec.Name + " · " + weekly[i, 1].Text + " used · " + InstrumentFace.ResetText(a));
            }

            for (int i = 0; i < shortTerm.GetLength(0); i++)
            {
                var item = views.First(v => v.Spec.Id == sessionIds[i]);
                var a = item.Data == null ? null : item.Data.Session;
                bool paused = item.Spec.Id == "gemini" && item.Quota != null && !item.Quota.Expired(now) && item.Quota.Used == 100m;
                shortTerm[i, 1].Text = paused ? "-" : Display.Percent(a, now);
                shortTerm[i, 2].Text = paused ? "Weekly limit reached" : a == null || !a.Reset.HasValue ? "-" : Display.Countdown(a.Reset.Value, now);
                shortTerm[i, 3].Text = paused ? "-" : Reset(a, now);
            }
            var choice = views[selected];
            var pace = choice.Pace;
            schedule.Visibility = pace == null ? Visibility.Collapsed : Visibility.Visible;
            target.Text = choice.Spec.Name + (pace == null ?
                (choice.Spec.Custom && choice.Quota != null && !choice.Quota.Reset.HasValue ? " \u00b7 No weekly reset" : " \u00b7 Waiting for a weekly reset") :
                " \u00b7 Target now " + WeeklyPace.Percent(pace.Used, "0.00") + " used");
            zone.Text = (choice.Spec.Id == "gemini" ? "Antigravity shared week (includes Neon)" :
                choice.Spec.Id == "grok" ? GrokUsage.Title + (choice.Source.Saved ? " (saved)" : "") :
                choice.Saturday ? "Saturday goal" : choice.Spec.Custom ? "Custom service" : "Account schedule") + " \u00b7 " +
                (TimeZoneInfo.Local.IsDaylightSavingTime(now) ? TimeZoneInfo.Local.DaylightName : TimeZoneInfo.Local.StandardName);
            for (int i = 0; i < 8; i++)
            {
                rows[i].Visibility = pace == null ? Visibility.Collapsed : Visibility.Visible;
                if (pace == null) continue;
                var time = pace.Checkpoints[i];
                checkpoints[i, 0].Text = (i == pace.NextIndex ? "▸ " : "") + time.ToString("ddd, MMM d") + "  " + time.ToString("t");
                checkpoints[i, 1].Text = i == 0 ? "—" : WeeklyPace.Percent(pace.TargetAt(i) - pace.TargetAt(i - 1), "0.00");
                checkpoints[i, 2].Text = WeeklyPace.Percent(pace.TargetAt(i), "0.00");
                rows[i].Background = i == pace.NextIndex ? highlight : Brushes.Transparent;
            }
            freshness.Text = status;
            freshness.ToolTip = detail;
        }
    }
}
