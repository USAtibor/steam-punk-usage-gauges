using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace Clockwork
{
    internal abstract class ServicePanel : InstrumentPanel
    {
        protected readonly Widget Meter;
        protected readonly Skin Finish;
        protected ServicePanel(Widget owner, Skin skin, string title, double width)
            : base(owner, skin, title, width) { Meter = owner; Finish = skin; }

        protected Button ActionButton(string caption, Action action, double width, bool primary = false, string hint = null)
        {
            var label = Label(caption, 12.5, primary ? "Shade" : "Ink");
            label.FontWeight = FontWeights.SemiBold;
            if (primary) label.Foreground = Skin.Brush(Finish.PlateInk);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var box = new Border { CornerRadius = new CornerRadius(4), Child = label, Width = width - 3, Height = 29,
                BorderThickness = new Thickness(1), BorderBrush = Skin.Brush(primary ? Finish.LightMetal : Finish.DarkMetal),
                Background = primary ? (Brush)Skin.Gradient(90, Finish.LightMetal, Finish.Metal) : Skin.Brush(Finish.Shade) };
            var button = new Button { Width = width, Height = 33, Content = box, Style = Meter.FlatButton, ToolTip = hint };
            button.Click += delegate { action(); };
            button.MouseEnter += delegate { box.BorderBrush = Skin.Brush(Finish.LightMetal); };
            button.MouseLeave += delegate { box.BorderBrush = Skin.Brush(primary ? Finish.LightMetal : Finish.DarkMetal); };
            AutomationProperties.SetName(button, hint ?? caption);
            return button;
        }

        protected static StackPanel Line()
        {
            return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        }

        protected static TextBlock Note(string text)
        {
            var label = Label(text, 12, "Muted");
            label.TextWrapping = TextWrapping.Wrap;
            label.Margin = new Thickness(2, 5, 2, 7);
            return label;
        }
    }

    internal sealed class ServicesWindow : ServicePanel
    {
        internal GaugePlan Plan { get; private set; }
        internal bool Compact { get; private set; }
        private readonly bool googleAuto;
        private readonly StackPanel tabs = Line(), items = new StackPanel();
        private readonly Border preview = new Border { CornerRadius = new CornerRadius(5), Height = 135,
            Padding = new Thickness(8), Margin = new Thickness(0, 6, 0, 4) };
        private readonly TextBlock status = Label("", 12, "Muted");
        private readonly ComboBox columns = new ComboBox { Width = 48, Height = 26, VerticalContentAlignment = VerticalAlignment.Center };
        private bool syncing;

        internal ServicesWindow(Widget owner, Skin skin, GaugePlan plan, bool compact, bool automatic)
            : base(owner, skin, "Manage services", 554)
        {
            Plan = plan.Copy();
            Compact = compact;
            googleAuto = automatic;
            var top = new DockPanel();
            var limit = Line();
            limit.Children.Add(Label("Dials per row   ", 12, "Muted"));
            for (int i = 1; i <= 6; i++) columns.Items.Add(i);
            AutomationProperties.SetName(columns, "Maximum dials per row");
            columns.SelectionChanged += delegate {
                if (syncing || columns.SelectedIndex < 0) return;
                if (Compact) Plan.CompactColumns = columns.SelectedIndex + 1;
                else Plan.MainColumns = columns.SelectedIndex + 1;
                DrawPreview();
            };
            limit.Children.Add(columns);
            DockPanel.SetDock(limit, Dock.Right);
            top.Children.Add(limit);
            top.Children.Add(tabs);
            Body.Children.Add(top);
            preview.SetResourceReference(BackgroundProperty, "Shade");
            Body.Children.Add(preview);
            status.Margin = new Thickness(2, 4, 2, 6);
            status.TextWrapping = TextWrapping.Wrap;
            Body.Children.Add(status);
            Body.Children.Add(items);
            Body.Children.Add(Note("Only the active layout checks usage. Order is shared across layouts. Press Ctrl+D on the widget to switch."));
            Rule(Body);
            var actions = new DockPanel();
            var right = Line();
            right.Children.Add(ActionButton("Cancel", Close, 72));
            var apply = ActionButton("Apply layout", delegate { DialogResult = true; }, 108, true);
            right.Children.Add(apply);
            DockPanel.SetDock(right, Dock.Right);
            actions.Children.Add(right);
            var left = Line();
            left.Children.Add(ActionButton("+  Add service", delegate { Edit(null); }, 118));
            left.Children.Add(ActionButton("Show all", delegate {
                foreach (var row in Plan.Items) row.Enable(Compact, true);
                Draw();
            }, 80));
            actions.Children.Add(left);
            Body.Children.Add(actions);
            Draw();
        }

        private void DrawPreview()
        {
            var face = Meter.Preview(Finish, Plan, Compact);
            preview.Child = new Viewbox { Child = face.Root, IsHitTestVisible = false, Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly, Focusable = false };
            KeyboardNavigation.SetTabNavigation(preview, KeyboardNavigationMode.None);
            int n = face.Count;
            status.Text = (Compact ? "Compact" : "Main") + "  \u00b7  " + n + (n == 1 ? " dial" : " dials") +
                "  \u00b7  " + (int)Math.Round(face.Root.Width) + " \u00d7 " + (int)face.Root.Height + " at 100%";
        }

        private void Draw()
        {
            syncing = true;
            columns.SelectedIndex = Plan.Columns(Compact) - 1;
            syncing = false;
            tabs.Children.Clear();
            tabs.Children.Add(ActionButton("Main   " + Plan.Visible(false).Length, delegate { Compact = false; Draw(); }, 92, !Compact, "Edit main layout"));
            tabs.Children.Add(ActionButton("Compact   " + Plan.Visible(true).Length, delegate { Compact = true; Draw(); }, 111, Compact, "Edit compact layout"));
            items.Children.Clear();
            foreach (var row in Plan.Items) items.Children.Add(ServiceRow(row));
            DrawPreview();
        }

        private FrameworkElement ServiceRow(GaugeSpec row)
        {
            bool on = row.Enabled(Compact);
            var card = new Border { Margin = new Thickness(0, 1, 0, 2), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 4, 5, 4), Background = Skin.Brush(on ? Color.FromArgb(24, 234, 209, 158) : Color.FromArgb(50, 0, 0, 0)) };
            var dock = new DockPanel();
            var actions = Line();
            if (row.Custom) actions.Children.Add(ActionButton("Edit", delegate { Edit(row); }, 52, false, "Edit " + row.Name));
            actions.Children.Add(ActionButton("Solo", delegate {
                foreach (var g in Plan.Items) g.Enable(Compact, g == row);
                Draw();
            }, 52, false, "Show only " + row.Name));
            var up = ActionButton("\u2191", delegate { Move(row, -1); }, 32, false, "Move " + row.Name + " up");
            var down = ActionButton("\u2193", delegate { Move(row, 1); }, 32, false, "Move " + row.Name + " down");
            up.IsEnabled = row != Plan.Items.First();
            down.IsEnabled = row != Plan.Items.Last();
            if (!up.IsEnabled) up.Opacity = .32;
            if (!down.IsEnabled) down.Opacity = .32;
            actions.Children.Add(up);
            actions.Children.Add(down);
            DockPanel.SetDock(actions, Dock.Right);
            dock.Children.Add(actions);
            var name = Label(row.Name, 14, on ? "Ink" : "Muted");
            name.FontWeight = FontWeights.SemiBold;
            var text = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            text.Children.Add(name);
            text.Children.Add(Label(row.Description(googleAuto), 11, "Muted"));
            var toggle = new CheckBox { IsChecked = on, Content = text, VerticalAlignment = VerticalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            AutomationProperties.SetName(toggle, "Show " + row.Name);
            toggle.Click += delegate {
                if (on && Plan.Visible(Compact).Length == 1)
                {
                    toggle.IsChecked = true;
                    status.Text = "Keep one dial visible. Use Solo on another service to switch.";
                    return;
                }
                row.Enable(Compact, !on);
                Draw();
            };
            dock.Children.Add(toggle);
            card.Child = dock;
            return card;
        }

        private void Move(GaugeSpec row, int delta)
        {
            int old = Plan.Items.IndexOf(row);
            if (old + delta < 0 || old + delta >= Plan.Items.Count) return;
            Plan.Items.RemoveAt(old);
            Plan.Items.Insert(old + delta, row);
            Draw();
        }

        private void Edit(GaugeSpec row)
        {
            var form = new ServiceEditor(Meter, Finish, Plan, row) { Owner = this };
            if (form.ShowDialog() != true) return;
            if (form.Result == null)
            {
                Plan.Items.Remove(row);
                foreach (bool small in new[] { false, true })
                    if (Plan.Visible(small).Length == 0) Plan.Items.First().Enable(small, true);
            }
            else if (row != null) Plan.Items[Plan.Items.IndexOf(row)] = form.Result;
            else
            {
                form.Result.Enable(Compact, true);
                Plan.Items.Add(form.Result);
            }
            Draw();
        }
    }
}
