using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Relucent
{
    public sealed class TileGrid : Panel
    {
        public double MinTileWidth { get; set; }
        public double Gap { get; set; }

        protected override Size MeasureOverride(Size availableSize)
        {
            double width = GetTileWidth(availableSize.Width);
            double height = 0;
            foreach (UIElement[] row in GetRows(availableSize.Width))
            {
                foreach (UIElement tile in row) tile.Measure(new Size(width, double.PositiveInfinity));
                height += row.Max(t => t.DesiredSize.Height) + Gap;
            }
            return new Size(availableSize.Width, Math.Max(0, height - Gap));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double width = GetTileWidth(finalSize.Width);
            double top = 0;
            foreach (UIElement[] row in GetRows(finalSize.Width))
            {
                double height = row.Max(t => t.DesiredSize.Height);
                for (int i = 0; i < row.Length; i++) row[i].Arrange(new Rect(i * (width + Gap), top, width, height));
                top += height + Gap;
            }
            return finalSize;
        }

        int GetColumnCount(double width)
        {
            return Math.Max(1, (int)((width + Gap) / (MinTileWidth + Gap)));
        }

        double GetTileWidth(double width)
        {
            int columns = GetColumnCount(width);
            return (width - Gap * (columns - 1)) / columns;
        }

        IEnumerable<UIElement[]> GetRows(double width)
        {
            int columns = GetColumnCount(width);
            for (int i = 0; i < InternalChildren.Count; i += columns)
            {
                yield return InternalChildren.Cast<UIElement>().Skip(i).Take(columns).ToArray();
            }
        }
    }
}
