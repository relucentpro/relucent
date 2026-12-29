using System.Windows;
using System.Windows.Controls;

namespace Relucent
{
    public partial class RunningPage : UserControl
    {
        public RunningPage()
        {
            InitializeComponent();
            Cards.ItemsSource = Clients.Open;
            Clients.Updated += UpdateHeader;
            Clients.Open.CollectionChanged += (s, e) => UpdateHeader();
            UpdateHeader();
        }

        void UpdateHeader()
        {
            int open = Clients.Open.Count;
            Filled.Visibility = open > 0 ? Visibility.Visible : Visibility.Collapsed;
            Empty.Visibility = open > 0 ? Visibility.Collapsed : Visibility.Visible;
            Summary.Text = Ui.Pluralize(open, "window", "windows") + ", " + ByteSize.Format(Clients.Memory) + " of RAM";
            bool tiled = Preferences.WindowSize == WindowSize.Small || Preferences.WindowSize == WindowSize.Tiny;
            ArrangeButton.Visibility = tiled ? Visibility.Visible : Visibility.Collapsed;
        }

        static Client GetClient(object sender)
        {
            return (Client)((FrameworkElement)sender).DataContext;
        }

        void ShowClicked(object sender, RoutedEventArgs e)
        {
            Native.BringToFront(GetClient(sender).Window);
        }

        async void CloseClicked(object sender, RoutedEventArgs e)
        {
            await Clients.Close(GetClient(sender));
        }

        void ArrangeClicked(object sender, RoutedEventArgs e)
        {
            Clients.Rearrange();
        }

        void FreeClicked(object sender, RoutedEventArgs e)
        {
            Shell.FreeMemory();
        }

        async void CloseAllClicked(object sender, RoutedEventArgs e)
        {
            int open = Clients.Open.Count;
            if (open > 1 && !await Shell.Confirm("Close all " + open + " windows?", "Everyone leaves the game they're in.", "Close all", true)) return;
            Launcher.Stop();
            await Clients.CloseAll();
        }

        void AccountsClicked(object sender, RoutedEventArgs e)
        {
            Shell.Window.ShowAccounts();
        }
    }
}
