using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace Relucent
{
    public partial class AddDialog : Dialog
    {
        const string Warning = "Only use a cookie from your own account. Whoever has it can get in, so never send it to anyone.";

        public AddDialog(bool focusCookie)
        {
            InitializeComponent();
            ShowNote(Warning, false);
            Loaded += (s, e) => { if (focusCookie) CookieBox.Focus(); };
        }

        void ShowNote(string text, bool isError)
        {
            Note.Text = text;
            Note.Foreground = Ui.Resource<Brush>(isError ? "Warn" : "Sub");
        }

        void CookieChanged(object sender, RoutedEventArgs e)
        {
            Ui.SetFilled(CookieBox, CookieBox.SecurePassword.Length > 0);
            Add.IsEnabled = CookieBox.SecurePassword.Length > 0;
            ShowNote(Warning, false);
        }

        void BrowserClicked(object sender, RoutedEventArgs e)
        {
            Close(null);
            BrowserWindow.SignIn(null);
        }

        async void AddClicked(object sender, RoutedEventArgs e)
        {
            string cookie = Api.CleanCookie(CookieBox.Password);
            if (cookie == null)
            {
                ShowNote("That isn't a whole .ROBLOSECURITY cookie. Copy its full value and try again.", true);
                return;
            }
            IsEnabled = false;
            ShowNote("Checking with Roblox...", false);
            try
            {
                Account account = await Relucent.SignIn.WithCookie(cookie);
                ClearClipboard(cookie);
                Shell.Notify(account.Title + " is ready.");
                Close(account);
            }
            catch (RobloxError error)
            {
                bool expired = error.Kind == ErrorKind.SignedOut;
                ShowNote(expired ? "Roblox doesn't accept that cookie anymore. Sign in with the browser instead." : error.Message, true);
            }
            finally
            {
                IsEnabled = true;
            }
        }

        static void ClearClipboard(string cookie)
        {
            try
            {
                if (Clipboard.ContainsText() && Api.CleanCookie(Clipboard.GetText()) == cookie) Clipboard.Clear();
            }
            catch (COMException)
            {
            }
        }

        void CloseClicked(object sender, RoutedEventArgs e)
        {
            Close(null);
        }
    }
}
