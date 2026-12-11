using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Clockwork
{
    internal class InstrumentPanel : Window
    {
        protected readonly StackPanel Body = new StackPanel();
        internal InstrumentPanel(Widget owner, Skin skin, string title, double width)
        {
            Owner = owner;
            Title = title;
            Width = width;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = owner.Topmost;
            skin.Apply(Resources);
            var frame = new Border
            {
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(2.2),
                Padding = new Thickness(3),
                Background = Skin.Brush(Color.FromRgb(26, 24, 21))
            };
            frame.SetResourceReference(Border.BorderBrushProperty, "Frame");
            var inner = new Border
            {
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(13, 9, 13, 13)
            };
            inner.SetResourceReference(Border.BorderBrushProperty, "DarkMetal");
            inner.SetResourceReference(Border.BackgroundProperty, "Panel");
            frame.Child = inner;
            Content = frame;
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = Math.Max(220, SystemParameters.WorkArea.Height - 65),
                Content = Body
            };
            inner.Child = scroll;
            var header = new DockPanel
            {
                LastChildFill = true,
                Margin = new Thickness(0, 0, 0, 6)
            };
            var close = new Button
            {
                Style = owner.FlatButton,
                Width = 28,
                Height = 26,
                FontSize = 21,
                Content = "×",
                ToolTip = "Close"
            };
            close.SetResourceReference(ForegroundProperty, "LightMetal");
            AutomationProperties.SetName(close, "Close " + title);
            close.Click += delegate
            {
                Close();
            };
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            var heading = Label(title, 21, "Ink");
            heading.FontFamily = new FontFamily("Georgia");
            heading.MouseLeftButtonDown += delegate
            {
                if (Mouse.LeftButton == MouseButtonState.Pressed)
                    DragMove();
            };
            header.Children.Add(heading);
            Body.Children.Add(header);
            Rule(Body);
            Loaded += delegate
            {
                Desktop.Clamp(this);
            };
            PreviewKeyDown += delegate (object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Close();
                }
            };
        }

        internal static TextBlock Label(string text, double size, string brush)
        {
            var label = new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = size,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return label;
        }

        protected static void Rule(Panel panel)
        {
            var rule = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 3, 0, 5)
            };
            rule.SetResourceReference(Border.BackgroundProperty, "DarkMetal");
            panel.Children.Add(rule);
        }
    }
}
