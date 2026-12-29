using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Relucent
{
    public partial class MainWindow : Window
    {
        const double MemoryBarWidth = 184;

        Dialog dialog;
        Tray tray;
        bool quitting;
        bool trayHintShown;
        int idleChecks;

        public MainWindow()
        {
            InitializeComponent();
            Shell.Window = this;
            Width = Math.Min(Preferences.Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Preferences.Height, SystemParameters.WorkArea.Height);
            GroupList.ItemsSource = AccountStore.Groups;

            AccountStore.Changed += UpdateCounts;
            Clients.Open.CollectionChanged += (s, e) => UpdateCounts();
            Clients.Updated += UpdateMemory;
            Clients.ClientLost += client => Shell.Notify(client.Account.Title + "'s Roblox window closed.");
            Launcher.Failed += (account, error) => Shell.ShowError(account, error);
            Launcher.ConfirmCloseRoblox = () => Shell.Confirm(
                "Roblox is already open",
                "Relucent can only open several accounts if it starts them itself. It has to close the Roblox that's open now, even if it's just sitting in the tray.",
                "Close it and launch", false);
            NavAccounts.IsChecked = true;
            UpdateCounts();
            UpdateMemory();
        }

        public Group Group { get; private set; }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr handle = new WindowInteropHelper(this).Handle;
            Shell.StyleWindow(this);
            tray = new Tray(handle, Reveal, CreateTrayMenu);
            HwndSource.FromHwnd(handle).AddHook(WndProc);
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            Shell.UpdateMaximized(this, Root, SizeButton);
            Clients.SlowPolling = WindowState == WindowState.Minimized;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (WindowState == WindowState.Normal)
            {
                Preferences.Width = ActualWidth;
                Preferences.Height = ActualHeight;
            }
            Preferences.Save();
            if (!quitting && (Clients.Open.Count > 0 || Launcher.Busy))
            {
                e.Cancel = true;
                Hide();
                Clients.SlowPolling = true;
                tray.Show(trayHintShown ? null : "Still running here while your Roblox windows are open.");
                trayHintShown = true;
                Native.TrimMemory(System.Diagnostics.Process.GetCurrentProcess().Id);
                return;
            }
            tray.Dispose();
            base.OnClosing(e);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape && dialog != null)
            {
                dialog.Close(null);
                e.Handled = true;
            }
            base.OnPreviewKeyDown(e);
        }

        public void Reveal()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Clients.SlowPolling = false;
            tray.Hide();
        }

        public async Task<object> OpenDialog(Dialog next)
        {
            if (dialog != null) dialog.Close(null);
            IInputElement previousFocus = Keyboard.FocusedElement;
            dialog = next;
            DialogHost.Content = next;
            DialogLayer.Visibility = Visibility.Visible;
            Ui.FadeIn(DialogBackdrop, 0);
            Ui.FadeIn(DialogHost, 14);
            object result = await next.Result;
            if (dialog == next)
            {
                dialog = null;
                if (previousFocus != null) previousFocus.Focus();
                Ui.FadeOut(DialogBackdrop, () => { });
                Ui.FadeOut(DialogHost, () =>
                {
                    if (dialog != null) return;
                    DialogHost.Content = null;
                    DialogLayer.Visibility = Visibility.Collapsed;
                });
            }
            return result;
        }

        public async void ShowToast(string text, string glyph, Brush color, string action, Action onAction)
        {
            var toast = new Toast(text, glyph, color, action, onAction);
            while (Toasts.Children.Count > 2) Toasts.Children.RemoveAt(0);
            Toasts.Children.Add(toast);
            Ui.FadeIn(toast, 12);
            await Task.Delay(action == null ? 4200 : 9000);
            while (toast.IsMouseOver) await Task.Delay(700);
            Ui.FadeOut(toast, () => Toasts.Children.Remove(toast));
        }

        void ShowPage(FrameworkElement page)
        {
            Toasts.Margin = new Thickness(20, 0, 20, page == Accounts ? 112 : 24);
            foreach (FrameworkElement other in Pages.Children) other.Visibility = other == page ? Visibility.Visible : Visibility.Collapsed;
            Ui.FadeIn(page, 8);
        }

        public void ShowAccounts()
        {
            NavAccounts.IsChecked = true;
        }

        public async void EditGroup(Group group, IEnumerable<Account> members)
        {
            var edited = await OpenDialog(new GroupDialog(group)) as Group;
            if (edited == null) return;
            if (members != null) AccountStore.Move(members, edited);
            foreach (Account account in AccountStore.Accounts) account.NotifyGroupChanged();
            Accounts.Refresh();
        }

        void UpdateCounts()
        {
            Ui.SetCount(NavAccounts, AccountStore.Accounts.Count);
            Ui.SetCount(NavRunning, Clients.Open.Count);
            NoGroups.Visibility = AccountStore.Groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            FreeButton.Visibility = Clients.Open.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        void UpdateMemory()
        {
            Native.SystemMemory memory = Native.GetSystemMemory();
            double used = memory.Total - memory.Free;
            FreeText.Text = ByteSize.Format(memory.Free) + " free";
            RobloxText.Text = Clients.Open.Count == 0 ? "No Roblox open" : "Roblox " + ByteSize.Format(Clients.Memory);
            UsedBar.Width = MemoryBarWidth * used / memory.Total;
            RobloxBar.Width = MemoryBarWidth * Math.Min(used, Clients.Memory) / memory.Total;
            CloseWhenIdle();
        }

        void CloseWhenIdle()
        {
            bool inUse = IsVisible || !trayHintShown || Clients.Open.Count > 0 || Launcher.Busy || Application.Current.Windows.Count > 1;
            idleChecks = inUse ? 0 : idleChecks + 1;
            if (idleChecks < 2) return;
            quitting = true;
            Close();
        }

        IntPtr WndProc(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == App.ShowMessage) Reveal();
            else tray.HandleMessage(message, lParam);
            return IntPtr.Zero;
        }

        ContextMenu CreateTrayMenu()
        {
            var menu = new ContextMenu();
            menu.Items.Add(Ui.CreateMenuItem("Open Relucent", "\uE8A7", Reveal));
            menu.Items.Add(Ui.CreateMenuItem("Free memory now", "\uE9D9", Clients.FreeMemory));
            menu.Items.Add(new Separator());
            menu.Items.Add(Ui.CreateMenuItem("Quit", "\uE711", Quit));
            return menu;
        }

        async void Quit()
        {
            if (Clients.Open.Count > 0)
            {
                Reveal();
                bool confirmed = await Shell.Confirm(
                    "Quit and close Roblox?",
                    "This closes " + Ui.Pluralize(Clients.Open.Count, "Roblox window", "Roblox windows") + ". To keep playing, leave Relucent in the tray instead.",
                    "Close and quit", true);
                if (!confirmed) return;
                Launcher.Stop();
                await Clients.CloseAll();
                await Task.Delay(1400);
            }
            quitting = true;
            Close();
        }

        void AccountsChosen(object sender, RoutedEventArgs e)
        {
            Group = null;
            Accounts.Show(null);
            ShowPage(Accounts);
        }

        void RunningChosen(object sender, RoutedEventArgs e)
        {
            ShowPage(Running);
        }

        void MemoryChosen(object sender, RoutedEventArgs e)
        {
            ShowPage(Memory);
        }

        void SettingsChosen(object sender, RoutedEventArgs e)
        {
            Settings.Refresh();
            ShowPage(Settings);
        }

        void NewGroupClicked(object sender, RoutedEventArgs e)
        {
            EditGroup(null, null);
        }

        void GroupChosen(object sender, RoutedEventArgs e)
        {
            Group = (Group)((FrameworkElement)sender).DataContext;
            Accounts.Show(Group);
            ShowPage(Accounts);
        }

        void GroupMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var item = (FrameworkElement)sender;
            var group = (Group)item.DataContext;
            List<Account> members = AccountStore.Accounts.Where(a => a.GroupId == group.Id).ToList();
            item.ContextMenu.Items.Clear();
            MenuItem launch = Ui.CreateMenuItem("Launch all " + members.Count, "\uE768", () => Accounts.Launch(members));
            launch.IsEnabled = members.Count > 0;
            item.ContextMenu.Items.Add(launch);
            item.ContextMenu.Items.Add(Ui.CreateMenuItem("Edit group", "\uE70F", () => EditGroup(group, null)));
            item.ContextMenu.Items.Add(new Separator());
            MenuItem remove = Ui.CreateMenuItem("Delete group", "\uE74D", () => DeleteGroup(group));
            Ui.SetSerious(remove, true);
            item.ContextMenu.Items.Add(remove);
        }

        async void DeleteGroup(Group group)
        {
            if (!await Shell.Confirm("Delete the group " + group.Name + "?", "Its accounts stay in your list.", "Delete", true)) return;
            AccountStore.RemoveGroup(group);
            if (Group == group) ShowAccounts();
            Shell.Notify("Deleted the group " + group.Name + ".");
        }

        void GroupDragEnter(object sender, DragEventArgs e)
        {
            Ui.SetTarget((DependencyObject)sender, e.Data.GetDataPresent(AccountsPage.DragFormat));
        }

        void GroupDragLeave(object sender, DragEventArgs e)
        {
            Ui.SetTarget((DependencyObject)sender, false);
        }

        void GroupDrop(object sender, DragEventArgs e)
        {
            Ui.SetTarget((DependencyObject)sender, false);
            var accounts = e.Data.GetData(AccountsPage.DragFormat) as List<Account>;
            if (accounts == null) return;
            var group = (Group)((FrameworkElement)sender).DataContext;
            AccountStore.Move(accounts, group);
            Accounts.Refresh();
            Shell.Notify("Moved " + Ui.Pluralize(accounts.Count, "account", "accounts") + " to " + group.Name + ".");
        }

        void FreeClicked(object sender, RoutedEventArgs e)
        {
            Shell.FreeMemory();
        }

        void DialogBackdropClicked(object sender, MouseButtonEventArgs e)
        {
            if (dialog != null) dialog.Close(null);
        }

        void MinimizeClicked(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        void SizeClicked(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        void CloseClicked(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
