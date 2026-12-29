using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Relucent
{
    static class Clients
    {
        const string CrashHandlerExe = "RobloxCrashHandler.exe";
        const string InstallerExe = "RobloxPlayerInstaller.exe";
        const string LauncherExe = "RobloxPlayerLauncher.exe";
        const string SessionFile = "open.json";

        const int PollInterval = 2000;
        const int SlowPollInterval = 5000;
        const int CloseInterval = 200;
        const int CloseAttempts = 40;
        const int PoliteAttempts = 16;
        const int ChecksBeforeLimits = 3;
        const int CascadeOffset = 28;

        static readonly TimeSpan RestartTimeout = TimeSpan.FromSeconds(6);
        static Task update = Task.FromResult(0);

        public static readonly ObservableCollection<Client> Open = new ObservableCollection<Client>();

        public static event Action Updated;
        public static event Action<Client> ClientLost;

        public static bool SlowPolling { get; set; }

        public static bool HasOthers
        {
            get { return GetUntracked(Native.GetProcesses(Install.PlayerExe)).Count > 0; }
        }

        public static long Memory
        {
            get { return Open.Sum(c => c.Memory); }
        }

        public static async void StartWatching()
        {
            while (true)
            {
                try
                {
                    await Update();
                    if (Open.Count > 0) MultiInstance.Acquire();
                    foreach (Client client in Open.Where(c => c.WindowClosed).ToList()) await Close(client);
                }
                catch (Exception error)
                {
                    Files.Log("Watching failed", error);
                }
                await Task.Delay(SlowPolling ? SlowPollInterval : PollInterval);
            }
        }

        public static void Add(Client client)
        {
            client.Account.Client = client;
            Open.Add(client);
            SaveSession();
        }

        public static Task Close(Client client)
        {
            if (client.Closing == null || client.Closing.IsCompleted) client.Closing = CloseAsync(client);
            return client.Closing;
        }

        public static Task CloseAll()
        {
            return Task.WhenAll(Open.ToList().Select(Close));
        }

        public static async Task CloseOthers()
        {
            var asked = new HashSet<int>();
            for (int attempt = 0; attempt < CloseAttempts; attempt++)
            {
                List<ProcessInfo> others = GetUntracked(Native.GetProcesses(Install.PlayerExe));
                if (others.Count == 0) return;
                foreach (ProcessInfo process in others)
                {
                    if (attempt % 2 == 0 && RequestClose(process.Id)) asked.Add(process.Id);
                    if (attempt > PoliteAttempts || !asked.Contains(process.Id)) Native.Kill(process.Id);
                }
                await Task.Delay(CloseInterval);
            }
        }

        public static void FreeMemory()
        {
            int foreground = Native.GetForegroundProcess();
            foreach (Client client in Open.Where(c => c.ProcessId != foreground)) Native.TrimMemory(client.ProcessId);
        }

        public static void Rearrange()
        {
            int slot = 0;
            foreach (Client client in Open)
            {
                client.Slot = client.UsesSaver ? slot++ : -1;
                client.WindowPlaced = false;
            }
        }

        public static int GetFreeSlot()
        {
            int slot = 0;
            while (Open.Any(c => c.Slot == slot)) slot++;
            return slot;
        }

        public static Native.Rect? GetWindowBounds(int slot)
        {
            if (Preferences.WindowSize == WindowSize.Normal) return null;
            bool tiny = Preferences.WindowSize == WindowSize.Tiny;
            int width = tiny ? 480 : 816;
            int height = tiny ? 320 : 638;
            Native.Rect area = Native.GetWorkArea();
            int columns = Math.Max(1, area.Width / width);
            int rows = Math.Max(1, area.Height / height);
            int cell = slot % (columns * rows);
            int offset = slot / (columns * rows) * CascadeOffset;
            return new Native.Rect(area.Left + cell % columns * width + offset, area.Top + cell / columns * height + offset, width, height);
        }

        public static void ApplyPreferences()
        {
            foreach (Client client in Open)
            {
                client.UsesSaver = UsesSaver(client.Account);
                client.BackgroundChecks = 0;
                client.RemoveLimits();
            }
            Rearrange();
        }

        public static bool UsesSaver(Account account)
        {
            return !account.Main && Preferences.Saver != Saver.Off;
        }

        public static void RestorePrevious()
        {
            List<object> saved = Files.DecryptList(Json.Get(Files.ReadJson(SessionFile), "open"));
            List<ProcessInfo> players = Native.GetProcesses(Install.PlayerExe);
            foreach (object item in saved)
            {
                ProcessInfo process = players.FirstOrDefault(p => p.Id == Json.GetLong(item, "pid") && p.StartTime == Json.GetLong(item, "born"));
                Account account = AccountStore.Find(Json.GetLong(item, "account"));
                if (process.Id == 0 || account == null) continue;
                object game = Json.Get(item, "game");
                bool usesSaver = UsesSaver(account);
                var client = new Client(account, game == null ? null : Game.FromJson(game), Json.GetLong(item, "tracker"), DateTime.FromFileTimeUtc(process.StartTime))
                {
                    ProcessId = process.Id,
                    ProcessStartTime = process.StartTime,
                    UsesSaver = usesSaver,
                    Slot = usesSaver ? GetFreeSlot() : -1,
                    HasLoaded = true,
                    WindowShown = true,
                    WindowPlaced = true,
                    WindowMoved = usesSaver && Preferences.WindowSize != WindowSize.Normal
                };
                client.RemoveLimits(true);
                Add(client);
            }
            SaveSession();
            if (Open.Count > 0) MultiInstance.Acquire();
        }

        static void SaveSession()
        {
            var open = Open.Select(c => new Dictionary<string, object>
            {
                { "pid", c.ProcessId },
                { "born", c.ProcessStartTime },
                { "account", c.Account.Id },
                { "tracker", c.TrackerId },
                { "game", c.Game == null ? null : c.Game.ToJson() }
            });
            var data = new Dictionary<string, object> { { "open", Files.EncryptList(open) } };
            Files.TryWrite(Files.GetPath(SessionFile), Encoding.UTF8.GetBytes(Json.Serialize(data)));
        }

        static async Task CloseAsync(Client client)
        {
            client.Stage = Stage.Closing;
            client.RemoveLimits();
            bool polite = client.HasLoaded && RequestClose(client.ProcessId);
            for (int attempt = 1; attempt < CloseAttempts && Open.Contains(client); attempt++)
            {
                if (!polite || attempt > PoliteAttempts) Native.Kill(client.ProcessId);
                else if (attempt % 2 == 0) RequestClose(client.ProcessId);
                await Task.Delay(CloseInterval);
                await Update();
            }
        }

        static bool RequestClose(int processId)
        {
            bool isMessageBox;
            IntPtr window = Native.FindMainWindow(processId, out isMessageBox);
            if (window == IntPtr.Zero || isMessageBox) return false;
            Native.CloseWindow(window);
            return true;
        }

        static Task Update()
        {
            if (update.IsCompleted) update = UpdateAsync();
            return update;
        }

        static async Task UpdateAsync()
        {
            List<ProcessInfo> processes = await Task.Run(() => Native.GetProcesses(Install.PlayerExe, CrashHandlerExe));
            List<ProcessInfo> players = processes.Where(p => p.Name.Equals(Install.PlayerExe, StringComparison.OrdinalIgnoreCase)).ToList();
            int foreground = Native.GetForegroundProcess();

            foreach (Client client in Open.ToList())
            {
                ProcessInfo process = players.FirstOrDefault(p => p.Id == client.ProcessId && p.StartTime == client.ProcessStartTime);
                if (process.Id != 0)
                {
                    client.ReadLog();
                    client.UpdateUsage(process);
                    UpdateWindow(client, client.ProcessId == foreground);
                }
                else if (!IsRestarting(client, players))
                {
                    Remove(client, processes);
                }
            }
            if (Updated != null) Updated();
        }

        static List<ProcessInfo> GetUntracked(List<ProcessInfo> players)
        {
            return players.Where(p => !Open.Any(c => c.ProcessId == p.Id)).ToList();
        }

        static bool IsRestarting(Client client, List<ProcessInfo> players)
        {
            if (client.Stage == Stage.Closing) return false;
            ProcessInfo successor = GetUntracked(players).FirstOrDefault(p =>
                p.StartTime > client.ProcessStartTime && Native.GetCommandLine(p.Id).Contains(client.TrackerId.ToString()));
            if (successor.Id != 0)
            {
                client.ProcessId = successor.Id;
                client.ProcessStartTime = successor.StartTime;
                client.MissingSince = DateTime.MinValue;
                client.HiddenSince = DateTime.MinValue;
                client.WindowShown = false;
                if (client.Stage == Stage.Updating) client.Stage = Stage.Starting;
                SaveSession();
                return true;
            }
            if (client.Stage != Stage.Starting && client.Stage != Stage.Updating) return false;
            if (client.MissingSince == DateTime.MinValue) client.MissingSince = DateTime.UtcNow;
            bool updating = Native.GetProcesses(InstallerExe, LauncherExe).Count > 0;
            if (updating)
            {
                client.Stage = Stage.Updating;
                client.MissingSince = DateTime.UtcNow;
            }
            return updating || DateTime.UtcNow - client.MissingSince < RestartTimeout;
        }

        static async void Remove(Client client, List<ProcessInfo> processes)
        {
            if (!Open.Contains(client)) return;
            if (client.Account.Client == client) client.Account.Client = null;
            Open.Remove(client);
            SaveSession();
            foreach (ProcessInfo child in GetChildren(client.ProcessId, client.ProcessStartTime, processes)) Native.Kill(child.Id);
            if (client.Stage != Stage.Closing && ClientLost != null) ClientLost(client);
            await Task.Run(() =>
            {
                if (!client.HasLoaded) RobloxSettings.Restore();
                RobloxSettings.Revert(client.WindowMoved);
            });
            await Task.Delay(1200);
            Launcher.CleanUp();
        }

        static IEnumerable<ProcessInfo> GetChildren(int parentId, long parentStartTime, List<ProcessInfo> processes)
        {
            return processes
                .Where(p => p.ParentId == parentId && p.StartTime > parentStartTime)
                .SelectMany(p => GetChildren(p.Id, p.StartTime, processes).Concat(new[] { p }));
        }

        static void UpdateWindow(Client client, bool isForeground)
        {
            if (client.Stage == Stage.Closing) return;
            bool isMessageBox;
            client.Window = Native.FindMainWindow(client.ProcessId, out isMessageBox);
            if (client.Window == IntPtr.Zero)
            {
                if (client.WindowShown && client.HiddenSince == DateTime.MinValue) client.HiddenSince = DateTime.UtcNow;
                return;
            }
            client.WindowShown = true;
            client.HiddenSince = DateTime.MinValue;
            if (client.Stage == Stage.Refused) return;
            if (isMessageBox)
            {
                client.Stage = Stage.Stuck;
                return;
            }
            client.HasLoaded = true;

            if (Preferences.NameWindows) Native.SetTitle(client.Window, "Roblox - " + client.Account.Title);
            if (client.UsesSaver) UpdateSaver(client, isForeground);
        }

        static void UpdateSaver(Client client, bool isForeground)
        {
            bool settled = DateTime.UtcNow - client.StageSince > GetLoadingTime(client.Stage);
            if (!client.WindowPlaced && (settled || Preferences.WindowSize != WindowSize.Minimized)) PlaceWindow(client);

            if (isForeground)
            {
                client.BackgroundChecks = 0;
                client.RemoveLimits();
                return;
            }
            client.BackgroundChecks++;
            if (settled && client.BackgroundChecks >= ChecksBeforeLimits) client.ApplyLimits();
        }

        static TimeSpan GetLoadingTime(Stage stage)
        {
            switch (stage)
            {
                case Stage.Playing: return TimeSpan.FromSeconds(20);
                case Stage.Home: return TimeSpan.FromSeconds(8);
                case Stage.Disconnected: return TimeSpan.Zero;
                default: return TimeSpan.FromMinutes(3);
            }
        }

        static async void PlaceWindow(Client client)
        {
            client.WindowPlaced = true;
            Native.Rect? bounds = GetWindowBounds(client.Slot);
            if (bounds == null) return;
            client.WindowMoved = true;
            if (Preferences.WindowSize == WindowSize.Minimized)
            {
                Native.MinimizeInBackground(client.Window);
                return;
            }
            Native.RestoreInBackground(client.Window);
            await Task.Delay(600);
            Native.MoveWindow(client.Window, bounds.Value);
        }
    }
}
