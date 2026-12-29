using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Relucent
{
    public sealed class Sparkline : FrameworkElement
    {
        const int MaxValues = 48;

        public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
            "Values", typeof(IReadOnlyList<double>), typeof(Sparkline), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        static readonly Brush AreaBrush = new LinearGradientBrush(Color.FromArgb(46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
        static readonly Pen LinePen = new Pen(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), 1.5)
        {
            LineJoin = PenLineJoin.Round,
            EndLineCap = PenLineCap.Round
        };

        public IReadOnlyList<double> Values
        {
            get { return (IReadOnlyList<double>)GetValue(ValuesProperty); }
            set { SetValue(ValuesProperty, value); }
        }

        protected override void OnRender(DrawingContext context)
        {
            IReadOnlyList<double> values = Values;
            if (values == null || values.Count < 2) return;
            double max = values.Max() * 1.08;
            double step = ActualWidth / (MaxValues - 1);
            double left = ActualWidth - step * (values.Count - 1);
            Point[] points = values.Select((value, i) => new Point(left + i * step, ActualHeight - 1 - value / max * (ActualHeight - 3))).ToArray();

            var line = new StreamGeometry();
            using (StreamGeometryContext path = line.Open())
            {
                path.BeginFigure(points[0], false, false);
                path.PolyLineTo(points, true, true);
            }
            var area = new StreamGeometry();
            using (StreamGeometryContext path = area.Open())
            {
                path.BeginFigure(new Point(left, ActualHeight), true, true);
                path.PolyLineTo(points, false, false);
                path.LineTo(new Point(ActualWidth, ActualHeight), false, false);
            }
            context.DrawGeometry(AreaBrush, null, area);
            context.DrawGeometry(null, LinePen, line);
        }
    }
}
