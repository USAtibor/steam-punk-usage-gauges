using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Clockwork
{
    internal sealed class GrokWindow : ServicePanel
    {
        private readonly TextBox used = new TextBox { Width = 88, MaxLength = 8 };
        private readonly DatePicker date = new DatePicker { Width = 155 };
        private readonly TextBox time = new TextBox { Width = 125, MaxLength = 16 };
        private readonly TextBlock error = Label("", 12, "LightMetal");
        internal GrokSnapshot Result { get; private set; }

        internal GrokWindow(Widget owner, Skin skin, GrokSnapshot snapshot)
            : base(owner, skin, "Grok weekly limit", 452)
        {
            var now = DateTimeOffset.Now;
            var saved = snapshot == null ? null : snapshot.ReadingAt(now);
            Body.Children.Add(Label("Weekly Premium Limit", 16, "LightMetal"));
            Body.Children.Add(Note("In Grok, open Settings > Usage. Enter the percentage used and the local reset time, or copy the text of the Weekly Premium Limit section and paste it here."));
            date.DisplayDateStart = now.Date;
            date.DisplayDateEnd = now.Date.AddDays(7);
            if (saved != null) Fill(saved.All.Used, saved.All.Reset.Value.LocalDateTime);
            Field("Weekly used (%)", used);
            Field("Reset date", date);
            Field("Local reset time", time);
            Body.Children.Add(Note("The dial shows SAVED until the CLI reports the same reset and at least this much usage. The saved reading expires at reset."));
            error.TextWrapping = TextWrapping.Wrap;
            Body.Children.Add(error);
            Rule(Body);
            var row = Line();
            row.Children.Add(ActionButton("Paste usage", Paste, 101));
            var clear = ActionButton("Clear", delegate { Result = null; DialogResult = true; }, 70);
            clear.IsEnabled = saved != null;
            row.Children.Add(clear);
            row.Children.Add(ActionButton("Cancel", Close, 80));
            var save = ActionButton("Save reading", Save, 115, true);
            save.IsDefault = true;
            row.Children.Add(save);
            Body.Children.Add(row);
        }

        private void Field(string title, Control control)
        {
            var row = Line();
            row.Margin = new Thickness(0, 3, 0, 3);
            var label = Label(title, 13, "Ink");
            label.Width = 170;
            row.Children.Add(label);
            control.Height = 28;
            control.VerticalContentAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(control, title);
            row.Children.Add(control);
            Body.Children.Add(row);
        }

        private void Fill(decimal value, DateTime reset)
        {
            used.Text = value.ToString("0.####", CultureInfo.CurrentCulture);
            date.SelectedDate = reset.Date;
            time.Text = reset.ToString("t", CultureInfo.CurrentCulture);
            error.Text = "";
        }

        // Read only the text deliberately pasted by the user. Never retain it or use a product breakdown as the total.
        internal static bool TryParseUsage(string text, DateTime now, out decimal value, out DateTime reset)
        {
            value = 0;
            reset = default(DateTime);
            if (string.IsNullOrWhiteSpace(text) || text.Length > 16384) return false;
            string line = Regex.Replace(text, @"\s+", " ").Trim();
            var match = Regex.Match(line, @"(?:^|\bWeekly Premium Limit )(\d{1,3}(?:\.\d{1,4})?) ?% used Resets (.{3}, .{3} \d{1,2}) at (\d{1,2}:\d\d ?[AP]M)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success || !decimal.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value) || value > 100) return false;
            for (int year = now.Year; year <= now.AddDays(7).Year; year++)
            {
                string stamp = match.Groups[2].Value + " " + year + " " + match.Groups[3].Value;
                if (DateTime.TryParseExact(stamp, "ddd, MMM d yyyy h:mm tt", CultureInfo.InvariantCulture,
                    DateTimeStyles.AllowWhiteSpaces, out reset) && reset > now && reset <= now.AddDays(7).AddMinutes(1))
                    return true;
            }
            return false;
        }

        private void Paste()
        {
            decimal value;
            DateTime reset;
            try
            {
                if (TryParseUsage(Clipboard.GetText(), DateTime.Now, out value, out reset)) { Fill(value, reset); return; }
                error.Text = "Copy the text with the percentage used and reset date, or fill in the three fields.";
            }
            catch (System.Runtime.InteropServices.ExternalException) { error.Text = "The clipboard is busy. Try again."; }
        }

        private void Save()
        {
            decimal value;
            DateTime clock;
            if (!decimal.TryParse(used.Text.Trim().TrimEnd('%'), NumberStyles.AllowDecimalPoint,
                CultureInfo.CurrentCulture, out value) || value < 0 || value > 100)
            {
                error.Text = "Enter a percentage from 0 to 100.";
                return;
            }
            if (!date.SelectedDate.HasValue || !DateTime.TryParseExact(time.Text.Trim(),
                new[] { "t", "H:mm", "h:mm tt" }, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out clock))
            {
                error.Text = "Choose the date and enter a local time such as 15:30.";
                return;
            }
            var reset = DateTime.SpecifyKind(date.SelectedDate.Value.Date + clock.TimeOfDay, DateTimeKind.Unspecified);
            if (TimeZoneInfo.Local.IsInvalidTime(reset) || TimeZoneInfo.Local.IsAmbiguousTime(reset))
            {
                error.Text = "Check the local reset time after the daylight saving change.";
                return;
            }
            var now = DateTimeOffset.UtcNow;
            var entry = new GrokSnapshot { Used = value, CheckedUtc = now.ToUnixTimeSeconds(),
                ResetUtc = new DateTimeOffset(reset).ToUnixTimeSeconds() };
            if (entry.ReadingAt(now) == null) { error.Text = "Choose a reset within the next seven days."; return; }
            Result = entry;
            DialogResult = true;
        }
    }
}
