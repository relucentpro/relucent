using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace Relucent
{
    public partial class AccountsPage : UserControl
    {
        public const string DragFormat = "RelucentAccounts";

        readonly ListCollectionView view;
        Group group;
        Game game;
        Account dragged;
        bool wasSelected;
        Point dragStart;

        public AccountsPage()
        {
            InitializeComponent();
            view = new ListCollectionView(AccountStore.Accounts) { Filter = MatchesFilter, IsLiveFiltering = true, IsLiveSorting = true };
            view.LiveFilteringProperties.Add("GroupId");
            view.LiveSortingProperties.Add("Main");
            view.SortDescriptions.Add(new SortDescription("Main", ListSortDirection.Descending));
            view.SortDescriptions.Add(new SortDescription("Added", ListSortDirection.Ascending));
            List.ItemsSource = view;

            SameServerSwitch.IsChecked = Preferences.SameServer;
            Picker.Dismissed += ClosePicker;
            Picker.GameSelected += chosen =>
            {
                SelectGame(chosen);
                ClosePicker();
            };
            AccountStore.Changed += UpdateHeader;
            Launcher.Changed += UpdateHeader;
            Clients.Open.CollectionChanged += (s, e) => UpdateHeader();
            SelectGame(Preferences.Recent.FirstOrDefault());
            UpdateHeader();
        }

        List<Account> Selected
        {
            get { return view.Cast<Account>().Where(a => List.SelectedItems.Contains(a)).ToList(); }
        }

        public void Show(Group chosen)
        {
            if (group != chosen) List.UnselectAll();
            group = chosen;
            Refresh();
        }

        public void Refresh()
        {
            view.Refresh();
            UpdateHeader();
        }

        public async void Launch(IEnumerable<Account> accounts)
        {
            List<Account> chosen = accounts.ToList();
            if (chosen.Count == 0) return;
            List.UnselectAll();
            await Launcher.Launch(chosen, game, Preferences.SameServer && chosen.Count > 1);
        }

        bool MatchesFilter(object item)
        {
            var account = (Account)item;
            if (group != null && account.GroupId != group.Id) return false;
            string text = Search.Text.Trim();
            var names = new[] { account.Name, account.DisplayName, account.Nickname };
            return text == "" || names.Any(n => n.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0);
        }

        void UpdateHeader()
        {
            bool any = AccountStore.Accounts.Count > 0;
            Filled.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            Empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;

            List<Account> shown = AccountStore.Accounts.Where(a => group == null || a.GroupId == group.Id).ToList();
            int open = shown.Count(a => a.Client != null);
            Heading.Text = group == null ? "Accounts" : group.Name;
            Summary.Text = Ui.Pluralize(shown.Count, "account", "accounts") + (open > 0 ? ", " + open + " open" : "");
            NoResults.Visibility = view.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
            NoResults.Text = Search.Text.Trim() != "" ? "No account matches that." : "This group is empty. Drag accounts onto it, or right-click one and pick Move to group.";

            int selected = List.SelectedItems.Count;
            AllButton.Content = selected > 0 ? "Clear" : "Select all";
            AllButton.IsEnabled = !view.IsEmpty;
            LaunchButton.IsEnabled = selected > 0 || Launcher.Busy;
            if (selected > 0) LaunchButton.Content = "Launch " + selected;
            else if (Launcher.Busy) LaunchButton.Content = "Stop (" + Math.Min(Launcher.Done + 1, Launcher.Total) + " of " + Launcher.Total + ")";
            else LaunchButton.Content = "Launch";
            Ui.SetGlyph(LaunchButton, selected == 0 && Launcher.Busy ? "\uE71A" : "\uE768");
        }

        void SelectGame(Game chosen)
        {
            game = chosen;
            GameGlyph.Text = chosen == null ? "\uE80F" : "\uE7FC";
            GameName.Text = chosen == null ? Game.Home.Name : chosen.Name;
            GameDetail.Text = chosen == null ? Game.Home.Detail : chosen.Detail;
            GameIcon.ImageSource = null;
            if (chosen != null) LoadIcon(chosen);
        }

        async void LoadIcon(Game chosen)
        {
            await Thumbnails.LoadIcons(new[] { chosen });
            if (game == chosen) GameIcon.ImageSource = chosen.Icon;
        }

        void OpenMenu(Account account, UIElement button)
        {
            List<Account> targets = List.SelectedItems.Contains(account) ? Selected : new List<Account> { account };
            bool single = targets.Count == 1;
            string suffix = single ? "" : " " + targets.Count + " accounts";
            var menu = new ContextMenu { PlacementTarget = button, Placement = button == null ? PlacementMode.MousePoint : PlacementMode.Bottom };

            menu.Items.Add(Ui.CreateMenuItem(single && account.Client != null ? "Launch again" : "Launch" + suffix, "\uE768", () => Launch(targets)));
            if (single) menu.Items.Add(Ui.CreateMenuItem("Open roblox.com as this account", "\uE774", () => BrowserWindow.Visit(account)));
            if (targets.Any(a => a.Client != null))
            {
                menu.Items.Add(Ui.CreateMenuItem("Close Roblox", "\uE711", () => CloseAll(targets)));
            }
            menu.Items.Add(new Separator());

            MenuItem move = Ui.CreateMenuItem("Move" + suffix + " to group", "\uE8DE", null);
            foreach (Group item in AccountStore.Groups)
            {
                Group target = item;
                MenuItem choice = Ui.CreateMenuItem(target.Name, "\uE91F", () => AccountStore.Move(targets, target));
                choice.IsChecked = targets.All(a => a.GroupId == target.Id);
                Ui.SetGlyphSize(choice, 10);
                Ui.SetTint(choice, target.Brush);
                move.Items.Add(choice);
            }
            if (targets.Any(a => a.GroupId != "")) move.Items.Add(Ui.CreateMenuItem("No group", "\uE711", () => AccountStore.Move(targets, null)));
            if (move.Items.Count > 0) move.Items.Add(new Separator());
            move.Items.Add(Ui.CreateMenuItem("New group", "\uE710", () => Shell.Window.EditGroup(null, targets)));
            menu.Items.Add(move);

            if (single)
            {
                menu.Items.Add(Ui.CreateMenuItem("Nickname", "\uE8AC", () => Rename(account)));
                MenuItem main = Ui.CreateMenuItem("Main account", "\uE734", () => ToggleMain(account));
                main.IsChecked = account.Main;
                main.ToolTip = "The memory saver leaves main accounts alone.";
                menu.Items.Add(main);
                menu.Items.Add(Ui.CreateMenuItem("Sign in again", "\uE72C", () => BrowserWindow.SignIn(account)));
            }
            menu.Items.Add(new Separator());
            MenuItem remove = Ui.CreateMenuItem("Remove" + suffix, "\uE74D", () => Remove(targets));
            Ui.SetSerious(remove, true);
            menu.Items.Add(remove);
            menu.IsOpen = true;
        }

        async void Rename(Account account)
        {
            var name = await Shell.Window.OpenDialog(new NameDialog(account)) as string;
            if (name == null) return;
            account.Nickname = name;
            AccountStore.Save();
        }

        void ToggleMain(Account account)
        {
            account.Main = !account.Main;
            AccountStore.Save();
            Clients.ApplyPreferences();
        }

        async void Remove(List<Account> accounts)
        {
            string name = accounts.Count == 1 ? accounts[0].Title : accounts.Count + " accounts";
            string untouched = accounts.Count == 1 ? "account itself isn't" : "accounts themselves aren't";
            if (!await Shell.Confirm("Remove " + name + "?", "This deletes the saved sign-in from this PC. The Roblox " + untouched + " touched.", "Remove", true)) return;
            Launcher.Remove(accounts);
            BrowserWindow.CloseFor(accounts);
            CloseAll(accounts);
            AccountStore.Remove(accounts);
        }

        async void CloseAll(List<Account> accounts)
        {
            await Task.WhenAll(accounts.Where(a => a.Client != null).Select(a => Clients.Close(a.Client)));
        }

        void ClosePicker()
        {
            PickerLayer.Visibility = Visibility.Collapsed;
            GameButton.Focus();
        }

        static Account GetAccount(object sender)
        {
            return (Account)((FrameworkElement)sender).DataContext;
        }

        static Account FindAccount(object source)
        {
            var row = Ui.FindParent<ListBoxItem>(source);
            return row == null || Ui.FindParent<Button>(source) != null ? null : row.DataContext as Account;
        }

        void SearchChanged(object sender, TextChangedEventArgs e)
        {
            if (view != null) Refresh();
        }

        void SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateHeader();
        }

        void RowPressed(object sender, MouseButtonEventArgs e)
        {
            dragged = FindAccount(e.OriginalSource);
            wasSelected = dragged != null && List.SelectedItems.Contains(dragged);
            dragStart = e.GetPosition(this);
        }

        void RowMoved(object sender, MouseEventArgs e)
        {
            if (dragged == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - dragStart).Length < 12) return;
            Account account = dragged;
            dragged = null;
            if (wasSelected) List.SelectedItems.Add(account);
            else List.SelectedItems.Remove(account);
            DragDrop.DoDragDrop(List, new DataObject(DragFormat, wasSelected ? Selected : new List<Account> { account }), DragDropEffects.Move);
        }

        void RowDoubleClicked(object sender, MouseButtonEventArgs e)
        {
            Account account = FindAccount(e.OriginalSource);
            if (account != null && e.ChangedButton == MouseButton.Left) Launch(new[] { account });
        }

        void RowRightPressed(object sender, MouseButtonEventArgs e)
        {
            var row = Ui.FindParent<ListBoxItem>(e.OriginalSource);
            if (row == null) return;
            e.Handled = true;
            OpenMenu((Account)row.DataContext, null);
        }

        void ListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) Launch(Selected);
            else if (e.Key == Key.Delete && List.SelectedItems.Count > 0) Remove(Selected);
            else if (e.Key == Key.Escape) List.UnselectAll();
        }

        async void AddClicked(object sender, RoutedEventArgs e)
        {
            await Shell.Window.OpenDialog(new AddDialog(false));
        }

        void BrowserClicked(object sender, RoutedEventArgs e)
        {
            BrowserWindow.SignIn(null);
        }

        async void CookieClicked(object sender, RoutedEventArgs e)
        {
            await Shell.Window.OpenDialog(new AddDialog(true));
        }

        void PlayClicked(object sender, RoutedEventArgs e)
        {
            Launch(new[] { GetAccount(sender) });
        }

        void ShowClicked(object sender, RoutedEventArgs e)
        {
            Client client = GetAccount(sender).Client;
            if (client != null) Native.BringToFront(client.Window);
        }

        async void CloseClicked(object sender, RoutedEventArgs e)
        {
            Client client = GetAccount(sender).Client;
            if (client != null) await Clients.Close(client);
        }

        void SignInClicked(object sender, RoutedEventArgs e)
        {
            BrowserWindow.SignIn(GetAccount(sender));
        }

        void MoreClicked(object sender, RoutedEventArgs e)
        {
            OpenMenu(GetAccount(sender), (UIElement)sender);
        }

        void GameClicked(object sender, RoutedEventArgs e)
        {
            PickerLayer.Visibility = Visibility.Visible;
            Picker.Open();
        }

        void PickerBackdropClicked(object sender, MouseButtonEventArgs e)
        {
            ClosePicker();
        }

        void SameServerSwitched(object sender, RoutedEventArgs e)
        {
            Preferences.SameServer = SameServerSwitch.IsChecked == true;
            Preferences.Save();
        }

        void AllClicked(object sender, RoutedEventArgs e)
        {
            if (List.SelectedItems.Count > 0) List.UnselectAll();
            else List.SelectAll();
        }

        void LaunchClicked(object sender, RoutedEventArgs e)
        {
            if (List.SelectedItems.Count > 0) Launch(Selected);
            else Launcher.Stop();
        }
    }
}
