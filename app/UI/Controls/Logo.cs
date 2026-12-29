using System;
using System.Windows;
using System.Windows.Media;

namespace Relucent
{
    public sealed class Logo : FrameworkElement
    {
        static readonly Brush Tile = new SolidColorBrush(Color.FromRgb(24, 24, 26));
        static readonly Brush Sphere = CreateSphereBrush(1);

        public static Brush CreateSphereBrush(double glow)
        {
            byte middle = (byte)(94 * Math.Abs(glow));
            byte edge = (byte)(255 * Math.Abs(glow));
            Point center = glow < 0 ? new Point(.66, .3) : new Point(.34, .7);
            var brush = new RadialGradientBrush
            {
                Center = center,
                GradientOrigin = center,
                RadiusX = .78,
                RadiusY = .78
            };
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(13, 13, 14), .42));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(middle, middle, middle), .72));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(edge, edge, edge), 1));
            brush.Freeze();
            return brush;
        }

        protected override void OnRender(DrawingContext context)
        {
            double scale = ActualWidth / 64;
            context.DrawRoundedRectangle(Tile, null, new Rect(0, 0, ActualWidth, ActualHeight), 15 * scale, 15 * scale);
            context.DrawEllipse(Sphere, null, new Point(32 * scale, 32 * scale), 23 * scale, 23 * scale);
        }
    }
}
