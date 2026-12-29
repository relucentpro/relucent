using System.Windows;

namespace Relucent
{
    public partial class NameDialog : Dialog
    {
        public NameDialog(Account account)
        {
            InitializeComponent();
            Ui.SetHint(Nickname, account.DisplayName != "" ? account.DisplayName : account.Name);
            Nickname.Text = account.Nickname;
            Nickname.SelectAll();
        }

        void SaveClicked(object sender, RoutedEventArgs e)
        {
            Close(Nickname.Text.Trim());
        }

        void CancelClicked(object sender, RoutedEventArgs e)
        {
            Close(null);
        }
    }
}
