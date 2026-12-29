using System.Windows.Media;

namespace Relucent
{
    public sealed class Group : ObservableObject
    {
        public static readonly string[] Palette = { "#E8E8EA", "#7FB2FF", "#8BD8A8", "#F0C66B", "#F2958A", "#B9A3FF", "#79D4D6", "#F19CC8" };

        string name = "";
        int colorIndex;
        int count;

        public string Id { get; set; }

        public string Name
        {
            get { return name; }
            set { SetProperty(ref name, value); }
        }

        public int ColorIndex
        {
            get { return colorIndex; }
            set
            {
                int index = value >= 0 && value < Palette.Length ? value : 0;
                if (SetProperty(ref colorIndex, index)) OnPropertyChanged("Brush");
            }
        }

        public int Count
        {
            get { return count; }
            set { SetProperty(ref count, value); }
        }

        public Brush Brush
        {
            get
            {
                var brush = (Brush)new BrushConverter().ConvertFromInvariantString(Palette[colorIndex]);
                brush.Freeze();
                return brush;
            }
        }
    }
}
