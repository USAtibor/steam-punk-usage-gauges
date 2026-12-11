using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clockwork
{
    internal sealed class PaceWindow : InstrumentPanel
    {
        private readonly TextBlock target = Label("", 20, "Ink"), zone = Label("", 11, "Muted");
        private readonly TextBlock reset = Label("", 11, "Muted"), freshness = Label("", 11, "Muted");
        private readonly TextBlock[,] current = new TextBlock[2, 3];
        private readonly TextBlock[,] checkpoints = new TextBlock[8, 3];
        private readonly Border[] rows = new Border[8];
        internal PaceWindow(Widget owner, Skin skin) : base(owner, skin, "Weekly pace", 434)
        {
            zone.Margin = new Thickness(0, 0, 0, 5);
            Body.Children.Add(zone);
            target.FontFamily = new FontFamily("Bahnschrift SemiCondensed, Segoe UI");
            target.Margin = new Thickness(0, 0, 0, 6);
            Body.Children.Add(target);
            double[] usageWidths = { 1.35, .85, 1.55 };
            Body.Children.Add(TableRow(new[] { "Weekly allowance", "Actual used", "Against target" }, usageWidths, true, null));
            for (int i = 0; i < 2; i++)
            {
                var cells = new TextBlock[3];
                Body.Children.Add(TableRow(new[] { i == 0 ? "All models" : "Fable", "", "" }, usageWidths, false, cells));
                for (int j = 0; j < cells.Length; j++)
                    current[i, j] = cells[j];
            }

            Rule(Body);
            double[] scheduleWidths = { 2.0, .75, 1.05 };
            Body.Children.Add(TableRow(new[] { "Local checkpoint", "Daily goal", "Cumulative used" }, scheduleWidths, true, null));
            for (int i = 0; i < 8; i++)
            {
                var cells = new TextBlock[3];
                var row = TableRow(new[] { "", "", "" }, scheduleWidths, false, cells);
                rows[i] = new Border
                {
                    CornerRadius = new CornerRadius(2),
                    Child = row
                };
                for (int j = 0; j < cells.Length; j++) checkpoints[i, j] = cells[j];
                Body.Children.Add(rows[i]);
            }

            Rule(Body);
            reset.TextWrapping = TextWrapping.Wrap;
            Body.Children.Add(reset);
            freshness.Margin = new Thickness(0, 3, 0, 0);
            Body.Children.Add(freshness);
        }

        private static Grid TableRow(string[] labels, double[] widths, bool header, TextBlock[] cells)
        {
            var grid = new Grid
            {
                MinHeight = header ? 22 : 23,
                Margin = new Thickness(4, 0, 4, 0)
            };
            for (int i = 0; i < widths.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i], GridUnitType.Star) });
                var label = Label(labels[i], header ? 10.5 : 12.2, header ? "LightMetal" : "Ink");
                label.HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                if (header)
                    label.FontWeight = FontWeights.SemiBold;
                Grid.SetColumn(label, i);
                grid.Children.Add(label);
                if (cells != null)
                    cells[i] = label;
            }

            return grid;
        }

        internal void Update(PaceTargets targets, Reading reading, DateTimeOffset now, string status, bool fable)
        {
            var pace = fable ? targets.Fable : targets.All;
            string scheduleName = targets.SaturdayGoal ? "Saturday goal" : (fable ? "Fable" : "All models") + " account schedule";
            zone.Text = scheduleName;
            if (pace != null)
                zone.Text += " · " + (pace.Zone.IsDaylightSavingTime(now) ? pace.Zone.DaylightName : pace.Zone.StandardName);
            target.Text = pace == null ? "Waiting for a weekly reset time" : "Target now   " + WeeklyPace.Percent(pace.Used, "0.00") + " used";
            var list = new[]
            {
                reading == null ? null : reading.All,
                reading == null ? null : reading.Fable
            };
            for (int i = 0; i < 2; i++)
            {
                var a = list[i];
                var rowPace = i == 0 ? targets.All : targets.Fable;
                bool valid = a != null && !a.Expired(now);
                current[i, 1].Text = valid ? a.UsedText + "%" : "—";
                current[i, 2].Text = !valid ? "Awaiting reading" : rowPace == null ? "Awaiting reset" : rowPace.Difference(a.Used);
                current[i, 2].ToolTip = valid ? "Under pace means you have used less of this allowance than scheduled." : null;
            }

            for (int i = 0; i < 8; i++)
            {
                rows[i].Visibility = pace == null ? Visibility.Collapsed : Visibility.Visible;
                if (pace == null) continue;
                var time = pace.Checkpoints[i];
                checkpoints[i, 0].Text = (i == pace.NextIndex ? "▸ " : "") + time.ToString("ddd, MMM d") + "  " + time.ToString("t");
                checkpoints[i, 1].Text = i == 0 ? "-" : WeeklyPace.Percent(pace.TargetAt(i) - pace.TargetAt(i - 1), "0.00");
                checkpoints[i, 2].Text = WeeklyPace.Percent(pace.TargetAt(i), "0.00");
                rows[i].Background = i == pace.NextIndex ? Skin.Brush(Color.FromArgb(27, 250, 226, 178)) : Brushes.Transparent;
            }

            var dates = list.Where(a => a != null && a.Reset.HasValue).ToArray();
            if (dates.Length == 2 && Math.Abs((dates[0].Reset.Value - dates[1].Reset.Value).TotalMinutes) < 1)
                reset.Text = "Claude Code · " + InstrumentFace.ResetText(dates[0]);
            else
                reset.Text = string.Join("\n", dates.Select(a => a.Name + " · " + InstrumentFace.ResetText(a)));
            freshness.Text = status;
        }
    }
}
