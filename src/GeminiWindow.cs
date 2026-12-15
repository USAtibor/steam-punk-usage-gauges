using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Clockwork
{
    internal sealed class GeminiWindow : InstrumentPanel
    {
        private readonly TextBox remaining = new TextBox { Width = 78, MaxLength = 8 };
        private readonly TextBox time = new TextBox { Width = 124, MaxLength = 16 };
        private readonly DatePicker date = new DatePicker { Width = 145 };
        private readonly TextBlock error = Label("", 12, "LightMetal");
        internal GeminiSnapshot Result { get; private set; }
        internal bool Automatic { get; private set; }

        internal GeminiWindow(Widget owner, Skin skin, GeminiSnapshot snapshot, bool automatic)
            : base(owner, skin, "Gemini in Antigravity", 455)
        {
            var now = DateTimeOffset.Now;
            var previous = snapshot == null ? null : snapshot.ReadingAt(now);
            if (previous != null)
            {
                remaining.Text = snapshot.Remaining.Value.ToString("0.####", CultureInfo.CurrentCulture);
                var local = previous.All.Reset.Value.ToLocalTime();
                date.SelectedDate = local.Date;
                time.Text = local.ToString("HH:mm:ss");
            }
            var auto = Label("Automatic checks require " + GeminiUsage.SupportedCli + ". " +
                "The meter checks your shared Gemini allowance, including Neon, every five minutes. " +
                "Checks stop if the separate profile has any MCP servers or plugins.", 12.5, "Ink");
            auto.TextWrapping = TextWrapping.Wrap;
            auto.Margin = new Thickness(0, 3, 0, 8);
            Body.Children.Add(auto);
            var enable = new Button { Style = owner.FlatButton,
                Content = Label(automatic ? "Turn off automatic checks" : "Turn on automatic checks", 13.5, "LightMetal"),
                Height = 30, Margin = new Thickness(0, 0, 0, 7) };
            enable.Click += delegate { Automatic = !automatic; DialogResult = true; };
            Body.Children.Add(enable);
            Rule(Body);
            Body.Children.Add(Label("Local reading", 16, "LightMetal"));
            var help = Label("In Antigravity, open Settings > Models > Gemini Models. Enter the weekly percentage remaining and the local reset time. Saving switches to manual mode until you re-enable automatic checks. The reading clears at reset.", 13, "Ink");
            help.TextWrapping = TextWrapping.Wrap;
            help.Margin = new Thickness(0, 3, 0, 10);
            Body.Children.Add(help);
            AddField("Weekly remaining (%)", remaining);
            AddField("Reset date", date);
            AddField("Local time (HH:mm:ss)", time);
            date.DisplayDateStart = now.Date;
            date.DisplayDateEnd = now.Date.AddDays(7);
            error.TextWrapping = TextWrapping.Wrap;
            error.Margin = new Thickness(0, 5, 0, 3);
            Body.Children.Add(error);
            Rule(Body);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var clear = new Button { Content = automatic ? "Cancel" : "Clear reading", Style = owner.FlatButton, Width = 118, Height = 32 };
            clear.Click += delegate { Result = null; DialogResult = !automatic; };
            var save = new Button { Style = owner.FlatButton, Content = Label("Save reading", 14, "LightMetal"), Width = 119, Height = 30, IsDefault = true };
            save.Click += Save;
            row.Children.Add(clear);
            row.Children.Add(save);
            Body.Children.Add(row);
        }

        private void AddField(string title, Control field)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
            var label = Label(title, 13, "LightMetal");
            label.Width = 173;
            row.Children.Add(label);
            field.Height = 28;
            field.VerticalContentAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(field, title);
            row.Children.Add(field);
            Body.Children.Add(row);
        }

        private void Save(object sender, RoutedEventArgs e)
        {
            decimal left;
            DateTime localTime;
            if (!decimal.TryParse(remaining.Text.Trim().TrimEnd('%'), NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture,
                out left) || left < 0 || left > 100)
            {
                error.Text = "Enter the percentage remaining, from 0 to 100.";
                return;
            }
            if (!date.SelectedDate.HasValue || !DateTime.TryParseExact(time.Text.Trim(),
                new[] { "H:mm", "H:mm:ss", "h:mm tt", "h:mm:ss tt" }, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out localTime))
            {
                error.Text = "Choose the date and enter a local time such as 19:45.";
                return;
            }
            var reset = DateTime.SpecifyKind(date.SelectedDate.Value.Date + localTime.TimeOfDay, DateTimeKind.Unspecified);
            if (TimeZoneInfo.Local.IsInvalidTime(reset) || TimeZoneInfo.Local.IsAmbiguousTime(reset))
            {
                error.Text = "This time falls in a daylight saving change. Check the time after the change.";
                return;
            }
            var now = DateTimeOffset.UtcNow;
            var entry = new GeminiSnapshot { Remaining = left, ResetUtc = new DateTimeOffset(reset).ToUnixTimeSeconds(),
                CheckedUtc = now.ToUnixTimeSeconds() };
            if (entry.ReadingAt(now) == null)
            {
                error.Text = "Choose a reset within the next seven days.";
                return;
            }
            Result = entry;
            DialogResult = true;
        }
    }
}
