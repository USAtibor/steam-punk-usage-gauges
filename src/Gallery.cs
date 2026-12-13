using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Clockwork
{
    internal sealed class Gallery : InstrumentPanel
    {
        internal readonly UniformGrid Cards = new UniformGrid { Columns = 3 };
        internal Gallery(Widget owner, Skin current, Action<Skin> choose) : base(owner, current, "Choose appearance", 636)
        {
            Body.Children.Add(Cards);
            for (int i = 0; i < Skin.AllSkins.Length; i++)
            {
                var skin = Skin.AllSkins[i];
                var card = new Button
                {
                    Style = owner.FlatButton,
                    Margin = new Thickness(2, 4, 2, 0),
                    ToolTip = "Use " + skin.Name + " (Ctrl+" + (i + 1) + ")"
                };
                AutomationProperties.SetName(card, skin.Name + ", " + skin.Model + (skin == current ? ", selected" : ""));
                var border = new Border
                {
                    Padding = new Thickness(4),
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1),
                    BorderBrush = Skin.Brush(skin == current ? current.LightMetal : skin.DarkMetal),
                    Background = Skin.Brush(skin.Shade)
                };
                var column = new StackPanel
                {
                    Width = 180
                };
                var preview = owner.Preview(skin);
                var image = new Viewbox
                {
                    Width = 180,
                    Height = Math.Min(115, Math.Max(58, 180 * preview.Root.Height / preview.Root.Width)),
                    Stretch = Stretch.Uniform,
                    IsHitTestVisible = false,
                    Child = preview.Root
                };
                KeyboardNavigation.SetTabNavigation(image, KeyboardNavigationMode.None);
                column.Children.Add(image);
                var name = Label(skin.Name + (skin == current ? "  ✓" : ""), 15, "Ink");
                name.FontFamily = new FontFamily("Georgia");
                name.Margin = new Thickness(4, 3, 4, 0);
                var model = Label(skin.Model, 10.5, "Muted");
                model.Margin = new Thickness(4, 1, 4, 4);
                column.Children.Add(name);
                column.Children.Add(model);
                border.Child = column;
                card.Content = border;
                card.Click += delegate
                {
                    choose(skin);
                    Close();
                };
                Cards.Children.Add(card);
            }
        }
    }
}
