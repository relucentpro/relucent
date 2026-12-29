using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Relucent
{
    static class Shell
    {
        const string DiscordUrl = "https://discord.gg/relucent";
        const string CheckGlyph = "\uE73E";
        const string WarningGlyph = "\uE7BA";
        const string MaximizeGlyph = "\uE922";
        const string RestoreGlyph = "\uE923";
        const int BorderColor = 0x00262424;
        const long NoticeableMemory = 20 * ByteSize.Megabyte;

        public static MainWindow Window;

        public static void StyleWindow(Window window)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            Native.SetWindowAttribute(handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, Native.DWMWCP_ROUND);
            Native.SetWindowAttribute(handle, Native.DWMWA_BORDER_COLOR, BorderColor);
        }

        public static void UpdateMaximized(Window window, FrameworkElement root, Button button)
        {
            bool maximized = window.WindowState == WindowState.Maximized;
            Ui.SetGlyph(button, maximized ? RestoreGlyph : MaximizeGlyph);
            button.ToolTip = maximized ? "Restore" : "Maximize";
            root.Margin = maximized
                ? Native.GetMaximizedMargin(new WindowInteropHelper(window).Handle, VisualTreeHelper.GetDpi(window).DpiScaleX)
                : new Thickness();
        }

        public static void Notify(string text)
        {
            Window.ShowToast(text, CheckGlyph, Ui.Resource<Brush>("Good"), null, null);
        }

        public static void Warn(string text)
        {
            Warn(text, null, null);
        }

        public static void ShowError(Account account, RobloxError error)
        {
            string text = account == null ? error.Message : account.Title + ": " + error.Message;
            if (account != null && error.Kind == ErrorKind.NeedsBrowser) Warn(text, "Open browser", () => BrowserWindow.Visit(account));
            else if (account != null && error.Kind == ErrorKind.SignedOut) Warn(text, "Sign in", () => BrowserWindow.SignIn(account));
            else Warn(text);
        }

        public static void ShowCrash()
        {
            Warn("Something went wrong. The details are in relucent.log.", "Get help", OpenDiscord);
        }

        public static void OpenDiscord()
        {
            try
            {
                Process.Start(DiscordUrl);
            }
            catch (Win32Exception)
            {
                Warn("Your browser didn't open. The address is discord.gg/relucent.");
            }
        }

        public static async Task<bool> Confirm(string title, string text, string confirm, bool dangerous)
        {
            return await Window.OpenDialog(new AskDialog(title, text, confirm, "Cancel", dangerous)) != null;
        }

        public static Task Alert(string title, string text)
        {
            return Window.OpenDialog(new AskDialog(title, text, "OK", "", false));
        }

        public static async void FreeMemory()
        {
            long before = Native.GetSystemMemory().Free;
            Clients.FreeMemory();
            await Task.Delay(2500);
            long freed = Native.GetSystemMemory().Free - before;
            Notify(freed > NoticeableMemory ? "Got " + ByteSize.Format(freed) + " of RAM back." : "There wasn't much left to free.");
        }

        static void Warn(string text, string action, Action onAction)
        {
            Window.ShowToast(text, WarningGlyph, Ui.Resource<Brush>("Warn"), action, onAction);
        }
    }
}
