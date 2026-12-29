using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Relucent
{
    public sealed class Toast : Border
    {
        public Toast(string text, string glyph, Brush color, string action, Action onAction)
        {
            Background = Ui.Resource<Brush>("Raised");
            BorderBrush = Ui.Resource<Brush>("Edge");
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(13);
            Margin = new Thickness(0, 8, 0, 0);
            Padding = new Thickness(14, 10, 14, 11);
            MaxWidth = 620;
            HorizontalAlignment = HorizontalAlignment.Center;

            var row = new DockPanel();
            row.Children.Add(new TextBlock
            {
                Text = glyph,
                Style = Ui.Resource<Style>("Icon"),
                Foreground = color,
                Margin = new Thickness(0, 1, 11, 0)
            });
            if (action != null) row.Children.Add(CreateButton(action, onAction));
            row.Children.Add(new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            });
            Child = row;
        }

        Button CreateButton(string text, Action onClick)
        {
            var button = new Button
            {
                Content = text,
                Style = Ui.Resource<Style>("Primary"),
                Height = 28,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 12.5,
                Margin = new Thickness(16, -3, -5, -4)
            };
            button.Click += (s, e) =>
            {
                Visibility = Visibility.Collapsed;
                onClick();
            };
            DockPanel.SetDock(button, Dock.Right);
            return button;
        }
    }
}
