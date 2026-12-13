using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Clockwork
{
    internal sealed class ServiceEditor : ServicePanel
    {
        private readonly GaugePlan plan;
        private readonly GaugeSpec original;
        private readonly TextBox name = Box(188), amount = Box(112), total = Box(112), time = Box(86), file = Box(314);
        private readonly ComboBox kind = new ComboBox { Width = 188, Height = 29, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly ComboBox units = new ComboBox { Width = 120, Height = 29, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly StackPanel manual = new StackPanel(), linked = new StackPanel();
        private readonly DatePicker date = new DatePicker { Width = 143, Height = 29 };
        private readonly CheckBox scheduled = new CheckBox { VerticalContentAlignment = VerticalAlignment.Center };
        private readonly TextBlock warning = Label("", 12, "LightMetal");
        internal GaugeSpec Result { get; private set; }

        private static TextBox Box(double width)
        {
            return new TextBox { Width = width, Height = 29, Padding = new Thickness(5, 0, 5, 0), VerticalContentAlignment = VerticalAlignment.Center };
        }

        private static void Field(Panel parent, string text, FrameworkElement field)
        {
            var row = Line();
            var label = Label(text, 13, "Ink");
            label.Width = 142;
            row.Children.Add(label);
            row.Children.Add(field);
            row.Margin = new Thickness(3, 3, 0, 3);
            AutomationProperties.SetName(field, text);
            parent.Children.Add(row);
        }

        internal ServiceEditor(Widget owner, Skin skin, GaugePlan layout, GaugeSpec entry)
            : base(owner, skin, entry == null ? "Add service" : "Edit service", 475)
        {
            plan = layout;
            original = entry;
            name.MaxLength = 14;
            Field(Body, "Name on dial", name);
            kind.Items.Add("Manual reading");
            kind.Items.Add("Local JSON file");
            Field(Body, "Usage source", kind);
            Rule(Body);
            units.Items.Add("Used");
            units.Items.Add("Remaining");
            var values = Line();
            values.Children.Add(units);
            amount.Margin = new Thickness(8, 0, 0, 0);
            values.Children.Add(amount);
            AutomationProperties.SetName(units, "Reading type");
            AutomationProperties.SetName(amount, "Amount");
            Field(manual, "Current reading", values);
            Field(manual, "Total allowance", total);
            manual.Children.Add(Note("For a percentage, leave the total at 100. For credits, use the number of credits in your plan."));
            scheduled.Content = Label("Track a weekly reset and pace peg", 13, "Ink");
            scheduled.Margin = new Thickness(4, 3, 0, 6);
            manual.Children.Add(scheduled);
            var when = Line();
            when.Children.Add(date);
            time.Margin = new Thickness(10, 0, 0, 0);
            when.Children.Add(time);
            AutomationProperties.SetName(date, "Reset date");
            AutomationProperties.SetName(time, "Reset time");
            Field(manual, "Local reset time", when);
            manual.Children.Add(Note("Use local time such as 19:00. A weekly reading expires at reset. Without a reset, it stays until you edit it."));
            scheduled.Checked += delegate { when.IsEnabled = true; };
            scheduled.Unchecked += delegate { when.IsEnabled = false; };
            Body.Children.Add(manual);
            linked.Children.Add(Note("Choose a small local JSON file that your service or an exporter updates. The gauge reads it every minute. It never runs the file."));
            var browse = Line();
            file.IsReadOnly = true;
            AutomationProperties.SetName(file, "Usage JSON path");
            browse.Children.Add(file);
            browse.Children.Add(ActionButton("Browse...", delegate {
                var select = new OpenFileDialog { Filter = "JSON report (*.json)|*.json", CheckFileExists = true, Multiselect = false };
                if (select.ShowDialog(this) == true) file.Text = select.FileName;
            }, 88));
            linked.Children.Add(browse);
            linked.Children.Add(Note("Example with 25% used"));
            var example = new TextBox { Text = "{\"used\": 25, \"limit\": 100}", IsReadOnly = true,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"), Margin = new Thickness(2,0,2,0), Padding = new Thickness(6) };
            linked.Children.Add(example);
            linked.Children.Add(Note("Use either used or remaining. Add resetsAt with the next weekly reset in ISO 8601 format to enable pacing. Use a report that contains only usage data. Keep API keys out of this file."));
            Body.Children.Add(linked);
            kind.SelectionChanged += delegate {
                manual.Visibility = kind.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
                linked.Visibility = kind.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
                warning.Text = "";
            };
            var now = DateTimeOffset.Now;
            date.DisplayDateStart = now.Date;
            date.DisplayDateEnd = now.Date.AddDays(7);
            name.Text = entry == null ? "" : entry.Name;
            kind.SelectedIndex = entry != null && entry.FileBased ? 1 : 0;
            units.SelectedIndex = entry != null && entry.Remaining ? 1 : 0;
            file.Text = entry == null ? "" : entry.FileName;
            amount.Text = entry == null || !entry.Amount.HasValue ? "" : entry.Amount.Value.ToString(CultureInfo.CurrentCulture);
            total.Text = entry == null || entry.Limit <= 0 ? "100" : entry.Limit.ToString(CultureInfo.CurrentCulture);
            var old = entry == null ? null : LocalUsage.Manual(entry);
            var previous = old != null && old.All.Reset.HasValue ? old.All.Reset : null;
            var reset = previous.HasValue && previous.Value > now && previous.Value <= now.AddDays(7) ?
                previous.Value.ToLocalTime() : now.AddDays(1);
            when.IsEnabled = previous.HasValue;
            scheduled.IsChecked = when.IsEnabled;
            date.SelectedDate = reset.Date;
            time.Text = reset.ToString("HH:mm", CultureInfo.InvariantCulture);
            warning.TextWrapping = TextWrapping.Wrap;
            warning.Margin = new Thickness(2, 2, 2, 6);
            Body.Children.Add(warning);
            Rule(Body);
            var buttons = new DockPanel();
            var right = Line();
            right.Children.Add(ActionButton("Cancel", Close, 77));
            right.Children.Add(ActionButton(entry == null ? "Add dial" : "Save changes", Save, 110, true));
            DockPanel.SetDock(right, Dock.Right);
            buttons.Children.Add(right);
            if (entry != null)
            {
                var remove = ActionButton("Remove service", delegate {
                    if (MessageBox.Show(this, "Remove " + entry.Name + " from both layouts? The source file stays untouched.",
                        "Remove service", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
                        DialogResult = true;
                }, 124);
                remove.HorizontalAlignment = HorizontalAlignment.Left;
                buttons.Children.Add(remove);
            }
            else buttons.Children.Add(new Border());
            Body.Children.Add(buttons);
            Loaded += delegate { name.Focus(); };
        }

        private void Save()
        {
            var updated = original == null ? new GaugeSpec { Id = "local-" + Guid.NewGuid().ToString("N") } : original.Copy();
            updated.Name = name.Text.Trim();
            if (!GaugePlan.ValidName(updated.Name) || plan.Items.Any(i => i != original && i.Name.Equals(updated.Name, StringComparison.OrdinalIgnoreCase)))
            {
                warning.Text = "Choose a unique name, up to 14 letters, digits, spaces or simple punctuation.";
                return;
            }
            var now = DateTimeOffset.UtcNow;
            updated.ResetUtc = null;
            updated.FileName = null;
            updated.Amount = null;
            updated.UpdatedUtc = now.ToUnixTimeSeconds();
            if (kind.SelectedIndex == 1)
            {
                updated.FileName = file.Text;
                try { LocalUsage.Read(updated, CancellationToken.None); }
                catch (UsageProblem problem) { warning.Text = problem.Detail; return; }
            }
            else
            {
                decimal reading, limit;
                if (!decimal.TryParse(amount.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out reading) ||
                    !decimal.TryParse(total.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out limit) ||
                    limit <= 0 || reading < 0 || reading > limit)
                {
                    warning.Text = "Enter a positive total and a reading from zero to the total.";
                    return;
                }
                updated.Amount = reading;
                updated.Limit = limit;
                updated.Remaining = units.SelectedIndex == 1;
                if (scheduled.IsChecked == true)
                {
                    DateTime chosen;
                    if (!date.SelectedDate.HasValue || !DateTime.TryParseExact(time.Text.Trim(), new[] { "H:mm", "h:mm tt" },
                        CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out chosen))
                    {
                        warning.Text = "Choose a date and enter the reset time, for example 19:00.";
                        return;
                    }
                    var local = DateTime.SpecifyKind(date.SelectedDate.Value.Date + chosen.TimeOfDay, DateTimeKind.Unspecified);
                    var next = new DateTimeOffset(local);
                    if (next <= now || next > now.AddDays(7) || TimeZoneInfo.Local.IsInvalidTime(local) || TimeZoneInfo.Local.IsAmbiguousTime(local))
                    {
                        warning.Text = "Choose an unambiguous local reset time within the next seven days.";
                        return;
                    }
                    updated.ResetUtc = next.ToUnixTimeSeconds();
                }
            }
            Result = updated;
            DialogResult = true;
        }
    }
}
