using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Relucent
{
    public partial class SettingsPage : UserControl
    {
        readonly bool ready;

        public SettingsPage()
        {
            InitializeComponent();
            Ui.AddSegments(LaunchDelay, new Dictionary<int, string> { { 3, "3 s" }, { 6, "6 s" }, { 12, "12 s" }, { 25, "25 s" }, { 45, "45 s" } }, value =>
            {
                Preferences.LaunchDelay = value;
                Preferences.Save();
            });
            Ui.SelectSegment(LaunchDelay, Preferences.LaunchDelay);
            NameWindows.IsChecked = Preferences.NameWindows;
            Animations.IsChecked = Preferences.Animations;
            About.Text = "Relucent " + typeof(App).Assembly.GetName().Version.ToString(2) + ". Not made or endorsed by Roblox.";
            ready = true;
        }

        public async void Refresh()
        {
            Ui.SetHint(Roblox, "Checking...");
            bool found = await Task.Run(() => Install.Find());
            string note = "";
            if (Install.ModifiedCopies == 1) note = "Another copy on this PC was changed by a different program, so Relucent leaves it alone.";
            if (Install.ModifiedCopies > 1) note = Install.ModifiedCopies + " other copies on this PC were changed by a different program, so Relucent leaves them alone.";
            if (found) Ui.SetHint(Roblox, ("Uses version " + Install.Version + ", untouched and signed by Roblox. " + note).Trim());
            else if (Install.ModifiedCopies > 0) Ui.SetHint(Roblox, "Every copy on this PC was changed by another program. Get a fresh one from roblox.com.");
            else Ui.SetHint(Roblox, "Not installed. Get it from roblox.com.");
        }

        void Switched(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            Preferences.NameWindows = NameWindows.IsChecked == true;
            Preferences.Animations = Animations.IsChecked == true;
            Preferences.Save();
            Shell.Window.Backdrop.UpdateAnimations();
        }

        void CheckClicked(object sender, RoutedEventArgs e)
        {
            Refresh();
        }

        void FolderClicked(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(Files.DataFolder);
            Process.Start("explorer.exe", "\"" + Files.DataFolder + "\"");
        }

        void HelpClicked(object sender, RoutedEventArgs e)
        {
            Shell.OpenDiscord();
        }
    }
}
