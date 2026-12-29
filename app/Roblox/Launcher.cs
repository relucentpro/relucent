using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Relucent
{
    static class Launcher
    {
        const int StartInterval = 150;
        const int StartAttempts = 100;
        const int JoinInterval = 500;
        const int JoinAttempts = 90;

        static readonly Random random = new Random();
        static readonly Queue<Job> queue = new Queue<Job>();
        static CancellationTokenSource cancellation;

        public static event Action Changed;
        public static event Action<Account, RobloxError> Failed;
        public static Func<Task<bool>> ConfirmCloseRoblox = () => Task.FromResult(false);

        public static bool Busy { get; private set; }
        public static int Done { get; private set; }
        public static int Total { get; private set; }

        public static Task Launch(IEnumerable<Account> accounts, Game game, bool sameServer)
        {
            var batch = new Batch { Game = game, SameServer = sameServer };
            return Enqueue(accounts.Select(a => new Job { Account = a, Batch = batch }));
        }

        public static Task OpenLink(Account account, string link)
        {
            if (!Regex.IsMatch(link, "^roblox-player:[^\\s\"]+$")) return Task.FromResult(false);
            Match tracker = Regex.Match(link, @"browsertrackerid:(\d{1,18})", RegexOptions.IgnoreCase);
            var job = new Job
            {
                Account = account,
                Batch = new Batch(),
                Link = link,
                TrackerId = tracker.Success ? long.Parse(tracker.Groups[1].Value) : 0
            };
            return Enqueue(new[] { job });
        }

        public static void Stop()
        {
            foreach (Job job in queue) job.Account.Step = "";
            queue.Clear();
            if (cancellation != null) cancellation.Cancel();
        }

        public static void CleanUp()
        {
            if (Busy || Clients.Open.Count > 0) return;
            RobloxSettings.Reset();
            MultiInstance.Release();
        }

        static async Task Enqueue(IEnumerable<Job> jobs)
        {
            foreach (Job job in jobs.Where(j => queue.All(queued => queued.Account != j.Account)).ToList())
            {
                queue.Enqueue(job);
                job.Account.Error = "";
                job.Account.Step = "Waiting";
            }
            Total = Done + queue.Count;
            RaiseChanged();
            if (!Busy) await ProcessQueue();
        }

        static async Task ProcessQueue()
        {
            Busy = true;
            cancellation = new CancellationTokenSource();
            RaiseChanged();
            try
            {
                if (!await Prepare())
                {
                    Stop();
                    return;
                }
                while (queue.Count > 0)
                {
                    bool started = await Start(queue.Dequeue());
                    Done++;
                    Total = Done + queue.Count;
                    RaiseChanged();
                    if (started && queue.Count > 0) await Wait(Preferences.LaunchDelay);
                }
            }
            finally
            {
                Busy = false;
                Done = 0;
                Total = 0;
                RaiseChanged();
                CleanUp();
            }
        }

        static async Task<bool> Prepare()
        {
            if (!await Task.Run(() => Install.Find()))
            {
                Fail(null, Install.MissingMessage);
                return false;
            }
            if (MultiInstance.Acquire()) return true;
            if (!await ConfirmCloseRoblox()) return false;
            await Clients.CloseOthers();
            for (int attempt = 0; attempt < 10; attempt++)
            {
                if (MultiInstance.Acquire()) return true;
                await Task.Delay(300);
            }
            Fail(null, "Roblox is still open. Close it and try again.");
            return false;
        }

        static async Task<bool> Start(Job job)
        {
            Account account = job.Account;
            Batch batch = job.Batch;
            try
            {
                if (account.Client != null) await Clients.Close(account.Client);

                long trackerId = job.TrackerId != 0 ? job.TrackerId : CreateTrackerId();
                string link = job.Link;
                if (link == null)
                {
                    account.Step = "Signing in";
                    link = Target.BuildPlayerLink(await Api.GetTicket(account), batch.GetTarget(), trackerId);
                }
                if (cancellation.IsCancellationRequested) return false;

                account.Step = "Starting Roblox";
                Client client = await StartClient(account, batch.Game, link, trackerId);
                await WaitUntilReady(client);
                await Task.Run(() => RobloxSettings.Revert());
                account.Step = "";
                if (client.Stage == Stage.Refused)
                {
                    await Clients.Close(client);
                    throw new RobloxError(ErrorKind.NeedsBrowser, "Roblox didn't accept the sign-in. Open the account in the browser and press Play there.");
                }

                bool othersWaiting = queue.Any(j => j.Batch == batch);
                if (batch.SameServer && batch.ServerId == null && othersWaiting) await FindServer(batch, client);
                return true;
            }
            catch (RobloxError error)
            {
                account.Error = error.Kind == ErrorKind.SignedOut ? "" : GetShortMessage(error.Kind);
                if (Failed != null) Failed(account, error);
                if (error.Kind == ErrorKind.Offline) Stop();
            }
            catch (Win32Exception error)
            {
                Fail(account, "Windows couldn't start Roblox: " + error.Message);
            }
            finally
            {
                account.Step = "";
            }
            return false;
        }

        static async Task<Client> StartClient(Account account, Game game, string link, long trackerId)
        {
            bool usesSaver = Clients.UsesSaver(account);
            int slot = usesSaver ? Clients.GetFreeSlot() : -1;
            Native.Rect? bounds = usesSaver ? Clients.GetWindowBounds(slot) : null;
            await Task.Run(() =>
            {
                if (!Install.Find()) throw new RobloxError(ErrorKind.Refused, Install.MissingMessage);
                RobloxSettings.Backup();
                if (usesSaver) RobloxSettings.Apply(Preferences.FrameRate, Preferences.LowGraphics, bounds, Install.Folder);
            });

            var client = new Client(account, game, trackerId, DateTime.UtcNow)
            {
                UsesSaver = usesSaver,
                Slot = slot,
                WindowMoved = bounds != null
            };
            var startInfo = new ProcessStartInfo(Path.Combine(Install.Folder, Install.PlayerExe), link)
            {
                UseShellExecute = false,
                WorkingDirectory = Install.Folder
            };
            using (Process process = Process.Start(startInfo))
            {
                client.ProcessId = process.Id;
                client.ProcessStartTime = process.StartTime.ToFileTimeUtc();
            }
            account.LastUsed = client.Started;
            Clients.Add(client);
            AccountStore.Save();
            return client;
        }

        static async Task WaitUntilReady(Client client)
        {
            for (int attempt = 0; attempt < StartAttempts && !client.Ready.IsCompleted && Clients.Open.Contains(client); attempt++)
            {
                await Task.Delay(StartInterval);
                client.ReadLog();
            }
            await Task.Delay(StartInterval);
        }

        static async Task FindServer(Batch batch, Client first)
        {
            if (batch.Game == null || !batch.Game.Target.IsPublicGame) return;
            for (int attempt = 0; attempt < JoinAttempts; attempt++)
            {
                if (first.Joined.IsCompleted || !Clients.Open.Contains(first) || cancellation.IsCancellationRequested) break;
                await Task.Delay(JoinInterval);
                first.ReadLog();
            }
            batch.ServerId = first.ServerId;
            batch.PlaceId = first.PlaceId;
        }

        static async Task Wait(int seconds)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), cancellation.Token);
            }
            catch (TaskCanceledException)
            {
            }
        }

        static long CreateTrackerId()
        {
            return (long)(1e15 + random.NextDouble() * 8e15);
        }

        static string GetShortMessage(ErrorKind kind)
        {
            switch (kind)
            {
                case ErrorKind.Offline: return "No connection";
                case ErrorKind.NeedsBrowser: return "Needs a check in the browser";
                case ErrorKind.RateLimited: return "Try again in a moment";
                default: return "Couldn't launch";
            }
        }

        static void Fail(Account account, string message)
        {
            Files.Log(message);
            if (Failed != null) Failed(account, new RobloxError(ErrorKind.Refused, message));
        }

        static void RaiseChanged()
        {
            if (Changed != null) Changed();
        }

        sealed class Batch
        {
            public Game Game;
            public bool SameServer;
            public string ServerId;
            public long PlaceId;

            public Target GetTarget()
            {
                if (Game == null) return null;
                return ServerId == null ? Game.Target : Game.Target.WithServer(ServerId, PlaceId);
            }
        }

        sealed class Job
        {
            public Account Account;
            public Batch Batch;
            public string Link;
            public long TrackerId;
        }
    }
}
