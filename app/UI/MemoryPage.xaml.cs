using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Relucent
{
    public partial class MemoryPage : UserControl
    {
        static readonly Dictionary<int, string> MemoryLimits = new Dictionary<int, string>
        {
            { 0, "None" }, { 1500, "1.5 GB" }, { 800, "800 MB" }, { 600, "600 MB" }, { 400, "400 MB" }
        };
        static readonly Dictionary<int, string> Sizes = new Dictionary<int, string>
        {
            { 0, "Normal" }, { 1, "Small" }, { 2, "Tiny" }, { 3, "Minimized" }
        };
        static readonly Dictionary<int, string> FrameRates = new Dictionary<int, string>
        {
            { 0, "Yours" }, { 60, "60" }, { 30, "30" }, { 15, "15" }, { 5, "5" }
        };

        bool refreshing;

        public MemoryPage()
        {
            InitializeComponent();
            Ui.AddSegments(MemoryLimit, MemoryLimits, value =>
            {
                Preferences.MemoryLimit = value;
                SaveChanges();
            });
            Ui.AddSegments(WindowSizes, Sizes, value =>
            {
                Preferences.WindowSize = (WindowSize)value;
                SaveChanges();
            });
            Ui.AddSegments(FrameRate, FrameRates, value =>
            {
                Preferences.FrameRate = value;
                SaveChanges();
            });
            Refresh();
        }

        void Refresh()
        {
            refreshing = true;
            Saver saver = Preferences.Saver;
            Off.IsChecked = saver == Saver.Off;
            Balanced.IsChecked = saver == Saver.Balanced;
            Maximum.IsChecked = saver == Saver.Maximum;
            Ui.SelectSegment(MemoryLimit, Preferences.MemoryLimit);
            Ui.SelectSegment(WindowSizes, (int)Preferences.WindowSize);
            Ui.SelectSegment(FrameRate, Preferences.FrameRate);
            LowGraphics.IsChecked = Preferences.LowGraphics;
            LowPriority.IsChecked = Preferences.LowPriority;
            refreshing = false;
        }

        void SaveChanges()
        {
            if (refreshing) return;
            Preferences.Save();
            Clients.ApplyPreferences();
            Refresh();
        }

        void SelectSaver(Saver saver)
        {
            if (refreshing) return;
            Preferences.Apply(saver);
            SaveChanges();
        }

        void OffChosen(object sender, RoutedEventArgs e)
        {
            SelectSaver(Saver.Off);
        }

        void BalancedChosen(object sender, RoutedEventArgs e)
        {
            SelectSaver(Saver.Balanced);
        }

        void MaximumChosen(object sender, RoutedEventArgs e)
        {
            SelectSaver(Saver.Maximum);
        }

        void Switched(object sender, RoutedEventArgs e)
        {
            if (refreshing) return;
            Preferences.LowGraphics = LowGraphics.IsChecked == true;
            Preferences.LowPriority = LowPriority.IsChecked == true;
            SaveChanges();
        }
    }
}
