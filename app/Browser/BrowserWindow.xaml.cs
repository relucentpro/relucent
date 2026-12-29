using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Relucent
{
    public partial class BrowserWindow : Window
    {
        const string Site = "https://www.roblox.com";
        const string CookieName = ".ROBLOSECURITY";
        const int DeleteAttempts = 50;
        const int DeleteAttemptsOnExit = 6;

        static readonly string RootFolder = Files.GetPath("browser");

        static BrowserWindow signIn;

        readonly Account account;
        readonly bool browsing;
        readonly WebView.Popup popup;
        readonly string folder = Path.Combine(RootFolder, Guid.NewGuid().ToString("N"));
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        Task<WebView> opening;
        WebView webView;
        string lastCookie = "";
        bool checking;
        bool closing;
        bool closed;

        BrowserWindow(Account account, bool browsing)
        {
            InitializeComponent();
            this.account = account;
            this.browsing = browsing;
            Owner = Shell.Window.IsVisible ? Shell.Window : null;
            Heading.Text = browsing ? account.Title : account == null ? "Add an account" : "Sign in as " + account.Title;
            Title = Heading.Text + " - Relucent";
            timer.Tick += (s, e) => CheckForCookie();
            SizeChanged += (s, e) => UpdateBounds();
            LocationChanged += (s, e) => { if (webView != null) webView.NotifyMoved(); };
            Activated += (s, e) => { if (webView != null) webView.Focus(); };
        }

        BrowserWindow(BrowserWindow opener, WebView.Popup popup) : this(opener.account, opener.browsing)
        {
            this.popup = popup;
            Owner = opener;
            Heading.Text = "Pop-up";
            Title = "Pop-up - Relucent";
            Width = 620;
            Height = 720;
            Note.Text = "Opening the page...";
            ShowAddress(popup.Url);
        }

        public static void SignIn(Account account)
        {
            if (signIn != null) signIn.Close();
            signIn = new BrowserWindow(account, false);
            signIn.Show();
        }

        public static void Visit(Account account)
        {
            new BrowserWindow(account, true).Show();
        }

        public static void CloseFor(ICollection<Account> accounts)
        {
            foreach (BrowserWindow window in Application.Current.Windows.OfType<BrowserWindow>().Where(w => accounts.Contains(w.account) && w.popup == null).ToList())
            {
                window.closing = true;
                window.Close();
            }
        }

        public static async void DeleteOldFolders()
        {
            if (!Directory.Exists(RootFolder)) return;
            string[] folders = Directory.GetDirectories(RootFolder);
            await Task.Run(() =>
            {
                foreach (string old in folders) DeleteFolder(old, DeleteAttempts);
            });
        }

        public static void DeleteAllFolders()
        {
            DeleteFolder(RootFolder, DeleteAttemptsOnExit);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Shell.StyleWindow(this);
            Start();
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            Shell.UpdateMaximized(this, Root, SizeButton);
            UpdateBounds();
        }

        protected override async void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (!browsing || popup != null || webView == null || closing) return;
            e.Cancel = true;
            closing = true;
            foreach (Window child in OwnedWindows.Cast<Window>().ToList()) child.Close();
            Hide();
            await Task.WhenAny(SaveRenewedCookie(), Task.Delay(4000));
            if (!closed) Close();
        }

        protected override async void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            closed = true;
            timer.Stop();
            if (signIn == this) signIn = null;
            if (popup != null) popup.Dispose();
            if (webView != null) webView.Dispose();
            if (popup != null || opening == null) return;
            await Task.WhenAny(opening);
            await Task.Delay(400);
            await Task.Run(() => DeleteFolder(folder, DeleteAttempts));
        }

        async void Start()
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                opening = popup == null ? WebView.Open(handle, folder) : popup.CreateView(handle);
                WebView created = await opening;
                if (closed)
                {
                    created.Dispose();
                    return;
                }
                webView = created;
            }
            catch (Exception error)
            {
                Files.Log("The browser didn't open", error);
                Note.Text = "The built-in browser didn't open. It needs Microsoft Edge WebView2, which comes with Windows 11.";
                CookieButton.Visibility = browsing || popup != null ? Visibility.Collapsed : Visibility.Visible;
                return;
            }
            webView.AllowPage = url => url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url == "about:blank";
            webView.AllowPopup = url => !IsRoblox(url);
            webView.OpenPopup = OpenPopup;
            webView.OpenLink = OpenLink;
            webView.SourceChanged += url => ShowAddress(url);
            webView.Failed += () => Note.Text = "The page stopped working. Close this window and try again.";
            UpdateBounds();
            if (popup == null) OpenSite();
            else ShowPopup();
            webView.Focus();
        }

        void OpenSite()
        {
            webView.PageLoaded += CheckForCookie;
            if (browsing) webView.SetCookie(CookieName, account.Cookie, ".roblox.com");
            webView.Navigate(Site + (browsing ? "/home" : "/login"));
            if (!browsing) timer.Start();
        }

        void ShowPopup()
        {
            webView.CloseRequested += () => Dispatcher.BeginInvoke(new Action(Close));
            popup.Show(webView);
        }

        void OpenPopup(WebView.Popup requested)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (closing || closed) requested.Dispose();
                else new BrowserWindow(this, requested).Show();
            }));
        }

        void UpdateBounds()
        {
            if (webView == null || !PageArea.IsLoaded) return;
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            UpdateLayout();
            Point corner = PageArea.TransformToAncestor(this).Transform(new Point());
            webView.SetBounds(
                (int)(corner.X * scale), (int)(corner.Y * scale),
                (int)(PageArea.ActualWidth * scale), (int)(PageArea.ActualHeight * scale));
        }

        void ShowAddress(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return;
            bool trusted = IsRoblox(url);
            string host = uri.Host == "" ? url : uri.Host;
            Host.Text = trusted ? host : host + " (not Roblox)";
            Host.Foreground = Lock.Foreground = Ui.Resource<Brush>(trusted ? "Text" : "Warn");
        }

        bool OpenLink(string url)
        {
            if (!url.StartsWith("roblox", StringComparison.OrdinalIgnoreCase)) return false;
            if (browsing && IsRoblox(webView.Source) && url.StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase))
            {
                Dispatcher.BeginInvoke(new Action(() => Launcher.OpenLink(account, url)));
            }
            return true;
        }

        async void CheckForCookie()
        {
            if (browsing || checking || closed || webView == null) return;
            checking = true;
            try
            {
                string cookie = await FindCookie();
                if (cookie == null || cookie == lastCookie || closed) return;
                lastCookie = cookie;
                Account saved = await Relucent.SignIn.WithCookie(cookie);
                Close();
                Shell.Window.Reveal();
                if (account == null || account == saved) Shell.Notify(saved.Title + " is ready.");
                else Shell.Notify("That was " + saved.Title + ", not " + account.Title + ". Both are in your list.");
            }
            catch (RobloxError error)
            {
                if (error.Kind != ErrorKind.SignedOut) lastCookie = "";
            }
            finally
            {
                checking = false;
            }
        }

        async Task<string> FindCookie()
        {
            List<WebCookie> cookies = await webView.GetCookies(Site);
            WebCookie found = cookies.FirstOrDefault(c => c.Name == CookieName);
            return found == null ? null : Api.CleanCookie(found.Value);
        }

        async Task SaveRenewedCookie()
        {
            string cookie = await FindCookie();
            if (cookie == null || cookie == account.Cookie) return;
            var renewed = new Account { Id = account.Id, Cookie = cookie };
            try
            {
                await Api.LoadProfile(renewed);
                account.EncryptedCookie = renewed.EncryptedCookie;
                account.SignedOut = false;
                AccountStore.Save();
            }
            catch (RobloxError)
            {
            }
        }

        static bool IsRoblox(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
            return uri.Scheme == "https" && (uri.Host == "roblox.com" || uri.Host.EndsWith(".roblox.com", StringComparison.OrdinalIgnoreCase));
        }

        static void DeleteFolder(string folder, int attempts)
        {
            for (int attempt = 0; attempt < attempts && Directory.Exists(folder); attempt++)
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException)
                {
                    Thread.Sleep(400);
                }
                catch (UnauthorizedAccessException)
                {
                    Thread.Sleep(400);
                }
            }
        }

        void BackClicked(object sender, RoutedEventArgs e)
        {
            if (webView != null) webView.Back();
        }

        void ReloadClicked(object sender, RoutedEventArgs e)
        {
            if (webView != null) webView.Reload();
        }

        async void CookieClicked(object sender, RoutedEventArgs e)
        {
            Close();
            Shell.Window.Reveal();
            await Shell.Window.OpenDialog(new AddDialog(true));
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
