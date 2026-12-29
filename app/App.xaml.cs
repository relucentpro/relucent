using System;
using System.Threading;
using System.Windows;

namespace Relucent
{
    public partial class App : Application
    {
        static readonly IntPtr HWND_BROADCAST = (IntPtr)0xFFFF;
        const int ASFW_ANY = -1;

        public static readonly int ShowMessage = Native.RegisterWindowMessage("Relucent.Show");

        Mutex instanceMutex;

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            bool isFirstInstance;
            instanceMutex = new Mutex(true, "Relucent " + Files.DataFolder.Replace('\\', '/').ToLowerInvariant(), out isFirstInstance);
            if (!isFirstInstance)
            {
                Native.AllowSetForegroundWindow(ASFW_ANY);
                Native.PostMessage(HWND_BROADCAST, ShowMessage, IntPtr.Zero, IntPtr.Zero);
                Shutdown();
                return;
            }
            DispatcherUnhandledException += (s, args) =>
            {
                Files.Log(args.Exception.ToString());
                args.Handled = Shell.Window != null && Shell.Window.IsLoaded;
                if (args.Handled) Shell.ShowCrash();
            };

            Preferences.Load();
            bool loaded = AccountStore.Load();
            RobloxSettings.Load();
            Clients.RestorePrevious();
            Launcher.CleanUp();
            BrowserWindow.DeleteOldFolders();

            MainWindow = new MainWindow();
            MainWindow.Show();
            Clients.StartWatching();
            if (!loaded)
            {
                await Shell.Alert(
                    "Your accounts couldn't be loaded",
                    "Windows only unlocks them for the login that saved them. The old file is still in Relucent's folder, but you'll have to sign in again here.");
            }
            await Thumbnails.LoadAvatars(AccountStore.Accounts);
            await SignIn.RefreshAll(AccountStore.Accounts);
        }
    }
}
