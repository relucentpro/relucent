using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Relucent
{
    public partial class GamePicker : UserControl
    {
        int searchId;

        public GamePicker()
        {
            InitializeComponent();
        }

        public event Action<Game> GameSelected;
        public event Action Dismissed;

        public void Open()
        {
            Query.Text = "";
            ShowRecent();
            Ui.FadeIn(this, 14);
            UpdateLayout();
            Query.Focus();
        }

        async void QueryChanged(object sender, TextChangedEventArgs e)
        {
            int id = ++searchId;
            string text = Query.Text.Trim();
            if (text == "")
            {
                ShowRecent();
                return;
            }
            await Task.Delay(280);
            if (id != searchId) return;
            ShowNote("Looking it up...");
            try
            {
                Target target = Target.Parse(text);
                List<Game> games = target == null
                    ? await Game.Search(text)
                    : new List<Game> { await Game.Load(target, AccountStore.Accounts.FirstOrDefault(a => !a.SignedOut)) };
                if (id != searchId) return;
                ShowNote(games.Count == 0 ? "Nothing found. Try another name, or paste the game's link." : "");
                ShowGames(games);
            }
            catch (RobloxError error)
            {
                if (id != searchId) return;
                ShowNote(error.Message);
                Results.ItemsSource = null;
            }
        }

        void ShowRecent()
        {
            searchId++;
            ShowNote("");
            ShowGames(new[] { Game.Home }.Concat(Preferences.Recent).ToList());
        }

        async void ShowGames(List<Game> games)
        {
            Results.ItemsSource = games;
            Results.SelectedIndex = -1;
            await Thumbnails.LoadIcons(games);
        }

        void ShowNote(string text)
        {
            Note.Text = text;
            Note.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        void Select(Game game)
        {
            if (game == null) return;
            if (game != Game.Home) Preferences.AddRecent(game);
            GameSelected(game == Game.Home ? null : game);
        }

        void ResultClicked(object sender, MouseButtonEventArgs e)
        {
            var row = Ui.FindParent<ListBoxItem>(e.OriginalSource);
            if (row != null) Select((Game)row.DataContext);
        }

        void KeyPressed(object sender, KeyEventArgs e)
        {
            int count = Results.Items.Count;
            if (e.Key == Key.Enter) Select((Results.SelectedItem ?? Results.Items.Cast<object>().FirstOrDefault()) as Game);
            else if (e.Key == Key.Escape) Dismissed();
            else if (e.Key == Key.Down && count > 0) Results.SelectedIndex = Math.Min(count - 1, Results.SelectedIndex + 1);
            else if (e.Key == Key.Up && count > 0) Results.SelectedIndex = Math.Max(0, Results.SelectedIndex - 1);
            else return;
            if (Results.SelectedItem != null) Results.ScrollIntoView(Results.SelectedItem);
            e.Handled = true;
        }
    }
}
