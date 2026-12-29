using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Relucent
{
    public sealed class Blobs : Canvas
    {
        const int FrameRate = 30;

        public static readonly DependencyProperty SpotsProperty = DependencyProperty.Register(
            "Spots", typeof(string), typeof(Blobs), new PropertyMetadata("", (sender, e) => ((Blobs)sender).CreateBlobs()));

        readonly List<AnimationClock> clocks = new List<AnimationClock>();

        public Blobs()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            IsVisibleChanged += (s, e) => UpdateAnimations();
            Loaded += (s, e) =>
            {
                Window window = Window.GetWindow(this);
                window.Activated += (sender, args) => UpdateAnimations();
                window.Deactivated += (sender, args) => UpdateAnimations();
                UpdateAnimations();
            };
        }

        public string Spots
        {
            get { return (string)GetValue(SpotsProperty); }
            set { SetValue(SpotsProperty, value); }
        }

        public void UpdateAnimations()
        {
            Window window = Window.GetWindow(this);
            bool animate = window != null && window.IsActive && IsVisible && Preferences.Animations;
            foreach (AnimationClock clock in clocks)
            {
                if (animate) clock.Controller.Resume();
                else clock.Controller.Pause();
            }
        }

        void CreateBlobs()
        {
            Children.Clear();
            clocks.Clear();
            foreach (string spot in Spots.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                double[] values = spot.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                AddBlob(values[0], values[1], values[2], values[3], values[4], values[5]);
            }
            UpdateAnimations();
        }

        void AddBlob(double x, double y, double size, double glow, double driftX, double driftY)
        {
            var scale = new ScaleTransform();
            var translate = new TranslateTransform();
            var blob = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = Logo.CreateSphereBrush(glow),
                RenderTransformOrigin = new Point(.5, .5),
                RenderTransform = new TransformGroup { Children = { scale, translate } }
            };
            if (x < 0) SetRight(blob, -x - size);
            else SetLeft(blob, x);
            SetTop(blob, y);
            Children.Add(blob);

            double seconds = 11 + Children.Count * 3;
            Animate(translate, TranslateTransform.XProperty, 0, driftX, seconds);
            Animate(translate, TranslateTransform.YProperty, 0, driftY, seconds * 1.3);
            Animate(scale, ScaleTransform.ScaleXProperty, 1, 1.05, seconds * .9);
            Animate(scale, ScaleTransform.ScaleYProperty, 1, .96, seconds * 1.1);
        }

        void Animate(Animatable target, DependencyProperty property, double from, double to, double seconds)
        {
            var animation = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Timeline.SetDesiredFrameRate(animation, FrameRate);
            AnimationClock clock = animation.CreateClock();
            target.ApplyAnimationClock(property, clock);
            clocks.Add(clock);
        }
    }
}
