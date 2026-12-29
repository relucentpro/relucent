using System;
using System.IO;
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
                Files.Log("Something went wrong", args.Exception);
                args.Handled = Shell.Window != null && Shell.Window.IsLoaded;
                if (args.Handled) Shell.ShowCrash();
            };

            bool hasAccounts;
            if (!TryLoad(out hasAccounts))
            {
                Shutdown();
                return;
            }
            Launcher.CleanUp();
            BrowserWindow.DeleteOldFolders();

            MainWindow = new MainWindow();
            MainWindow.Show();
            Clients.StartWatching();
            if (!hasAccounts)
            {
                await Shell.Alert(
                    "Your accounts couldn't be loaded",
                    "Windows only unlocks them for the login that saved them. The old file is still in Relucent's folder, but you'll have to sign in again here.");
            }
            await Thumbnails.LoadAvatars(AccountStore.Accounts);
            await SignIn.RefreshAll(AccountStore.Accounts);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (Shell.Window != null) BrowserWindow.DeleteAllFolders();
            base.OnExit(e);
        }

        static bool TryLoad(out bool hasAccounts)
        {
            while (true)
            {
                try
                {
                    Preferences.Load();
                    hasAccounts = AccountStore.Load();
                    RobloxSettings.Load();
                    Clients.RestorePrevious();
                    return true;
                }
                catch (IOException error)
                {
                    Files.Log("The saved files are in use", error);
                }
                catch (UnauthorizedAccessException error)
                {
                    Files.Log("The saved files can't be read", error);
                }
                MessageBoxResult answer = MessageBox.Show(
                    "Another program is using Relucent's files, or Windows won't let Relucent read them. Nothing was changed.\n\nTry again?",
                    "Relucent can't open your accounts", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (answer == MessageBoxResult.Yes) continue;
                hasAccounts = false;
                return false;
            }
        }
    }
}
