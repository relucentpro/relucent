using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Relucent
{
    public static class Ui
    {
        public static readonly DependencyProperty GlyphProperty = Register("Glyph", "");
        public static readonly DependencyProperty GlyphSizeProperty = Register("GlyphSize", 14.0);
        public static readonly DependencyProperty HintProperty = Register("Hint", "");
        public static readonly DependencyProperty CountProperty = Register("Count", 0);
        public static readonly DependencyProperty FilledProperty = Register("Filled", false);
        public static readonly DependencyProperty TargetProperty = Register("Target", false);
        public static readonly DependencyProperty SeriousProperty = Register("Serious", false);
        public static readonly DependencyProperty RadiusProperty = Register("Radius", new CornerRadius(10));
        public static readonly DependencyProperty GlowProperty = Register<Brush>("Glow", new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)));
        public static readonly DependencyProperty TintProperty = Register<Brush>("Tint", new SolidColorBrush(Color.FromRgb(154, 154, 162)));
        public static readonly DependencyProperty RoundProperty = DependencyProperty.RegisterAttached(
            "Round", typeof(double), typeof(Ui), new PropertyMetadata(0.0, OnRoundChanged));

        public static string GetGlyph(DependencyObject element) { return (string)element.GetValue(GlyphProperty); }
        public static void SetGlyph(DependencyObject element, string value) { element.SetValue(GlyphProperty, value); }
        public static double GetGlyphSize(DependencyObject element) { return (double)element.GetValue(GlyphSizeProperty); }
        public static void SetGlyphSize(DependencyObject element, double value) { element.SetValue(GlyphSizeProperty, value); }
        public static string GetHint(DependencyObject element) { return (string)element.GetValue(HintProperty); }
        public static void SetHint(DependencyObject element, string value) { element.SetValue(HintProperty, value); }
        public static int GetCount(DependencyObject element) { return (int)element.GetValue(CountProperty); }
        public static void SetCount(DependencyObject element, int value) { element.SetValue(CountProperty, value); }
        public static bool GetFilled(DependencyObject element) { return (bool)element.GetValue(FilledProperty); }
        public static void SetFilled(DependencyObject element, bool value) { element.SetValue(FilledProperty, value); }
        public static bool GetTarget(DependencyObject element) { return (bool)element.GetValue(TargetProperty); }
        public static void SetTarget(DependencyObject element, bool value) { element.SetValue(TargetProperty, value); }
        public static bool GetSerious(DependencyObject element) { return (bool)element.GetValue(SeriousProperty); }
        public static void SetSerious(DependencyObject element, bool value) { element.SetValue(SeriousProperty, value); }
        public static CornerRadius GetRadius(DependencyObject element) { return (CornerRadius)element.GetValue(RadiusProperty); }
        public static void SetRadius(DependencyObject element, CornerRadius value) { element.SetValue(RadiusProperty, value); }
        public static Brush GetGlow(DependencyObject element) { return (Brush)element.GetValue(GlowProperty); }
        public static void SetGlow(DependencyObject element, Brush value) { element.SetValue(GlowProperty, value); }
        public static Brush GetTint(DependencyObject element) { return (Brush)element.GetValue(TintProperty); }
        public static void SetTint(DependencyObject element, Brush value) { element.SetValue(TintProperty, value); }
        public static double GetRound(DependencyObject element) { return (double)element.GetValue(RoundProperty); }
        public static void SetRound(DependencyObject element, double value) { element.SetValue(RoundProperty, value); }

        public static T Resource<T>(string key)
        {
            return (T)Application.Current.FindResource(key);
        }

        public static T FindParent<T>(object source) where T : DependencyObject
        {
            var current = source as DependencyObject;
            while (current != null && !(current is T))
            {
                current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
            }
            return current as T;
        }

        public static void FadeIn(FrameworkElement element, double offset)
        {
            var translate = new TranslateTransform();
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170));
            var slide = new DoubleAnimation(offset, 0, TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
            };
            element.RenderTransform = translate;
            element.BeginAnimation(UIElement.OpacityProperty, fade);
            translate.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        public static void FadeOut(FrameworkElement element, Action completed)
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130));
            fade.Completed += (s, e) => completed();
            element.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        public static MenuItem CreateMenuItem(string text, string glyph, Action onClick)
        {
            var item = new MenuItem { Header = text };
            SetGlyph(item, glyph);
            if (onClick != null) item.Click += (s, e) => onClick();
            return item;
        }

        public static string Pluralize(int count, string singular, string plural)
        {
            return count + " " + (count == 1 ? singular : plural);
        }

        public static void SelectSegment(Panel segments, int value)
        {
            foreach (RadioButton segment in segments.Children.OfType<RadioButton>())
            {
                segment.IsChecked = Convert.ToInt32(segment.Tag) == value;
            }
        }

        public static void AddSegments(Panel segments, IEnumerable<KeyValuePair<int, string>> choices, Action<int> onSelected)
        {
            string groupName = Guid.NewGuid().ToString();
            foreach (var choice in choices)
            {
                int value = choice.Key;
                var segment = new RadioButton
                {
                    Content = choice.Value,
                    Tag = value,
                    GroupName = groupName,
                    Style = Resource<Style>("Segment")
                };
                segment.Checked += (s, e) => onSelected(value);
                segments.Children.Add(segment);
            }
        }

        static DependencyProperty Register<T>(string name, T defaultValue)
        {
            return DependencyProperty.RegisterAttached(name, typeof(T), typeof(Ui), new PropertyMetadata(defaultValue));
        }

        static void OnRoundChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            var element = (FrameworkElement)sender;
            double radius = (double)e.NewValue;
            element.SizeChanged += (s, args) => element.Clip = new RectangleGeometry(new Rect(args.NewSize), radius, radius);
        }
    }
}
