using System.Windows;

namespace Relucent
{
    public partial class AskDialog : Dialog
    {
        public AskDialog(string title, string text, string yes, string no, bool dangerous)
        {
            InitializeComponent();
            Heading.Text = title;
            Body.Text = text;
            Yes.Content = yes;
            Yes.Style = Ui.Resource<Style>(dangerous ? "Serious" : "Primary");
            No.Content = no;
            No.Visibility = no == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        void YesClicked(object sender, RoutedEventArgs e)
        {
            Close(true);
        }

        void NoClicked(object sender, RoutedEventArgs e)
        {
            Close(null);
        }
    }
}
