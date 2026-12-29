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
        const int AttemptsWithWindow = 100;
        const int SlowStartInterval = 1000;
        const int JoinInterval = 500;
        const int JoinAttempts = 90;
        const string StartingStep = "Starting Roblox";

        static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(1);
        static readonly TimeSpan UpdateTimeout = TimeSpan.FromMinutes(10);
        static readonly Random random = new Random();
        static readonly Queue<Job> queue = new Queue<Job>();
        static CancellationTokenSource cancellation;
        static Job current;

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
            ClearQueue();
            if (cancellation != null) cancellation.Cancel();
        }

        public static void Remove(ICollection<Account> accounts)
        {
            List<Job> remaining = queue.Where(j => !accounts.Contains(j.Account)).ToList();
            if (remaining.Count == queue.Count) return;
            ClearQueue();
            foreach (Job job in remaining) AddToQueue(job);
            UpdateProgress();
        }

        public static void CleanUp()
        {
            if (Busy || Clients.Open.Count > 0) return;
            RobloxSettings.Reset();
            MultiInstance.Release();
        }

        static async Task Enqueue(IEnumerable<Job> jobs)
        {
            if (cancellation == null || cancellation.IsCancellationRequested) cancellation = new CancellationTokenSource();
            foreach (Job job in jobs.Where(j => !IsWaiting(j.Account) && !IsStarting(j.Account)).ToList())
            {
                job.Cancellation = cancellation.Token;
                job.Account.Error = "";
                AddToQueue(job);
            }
            UpdateProgress();
            if (!Busy) await ProcessQueue();
        }

        static async Task ProcessQueue()
        {
            Busy = true;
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
                    current = queue.Dequeue();
                    CancellationToken token = current.Cancellation;
                    bool started = await Start(current);
                    current = null;
                    Done++;
                    UpdateProgress();
                    if (!started) await Task.Run(() => RobloxSettings.Revert());
                    else if (queue.Count > 0) await Wait(Preferences.LaunchDelay, token);
                }
            }
            finally
            {
                ClearQueue();
                current = null;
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
                Fail(null, new RobloxError(ErrorKind.Refused, Install.MissingMessage));
                return false;
            }
            if (MultiInstance.Acquire()) return true;
            if (!MultiInstance.FilesInUse || Clients.HasOthers)
            {
                if (!await ConfirmCloseRoblox()) return false;
                await Clients.CloseOthers();
            }
            for (int attempt = 0; attempt < 10; attempt++)
            {
                if (MultiInstance.Acquire()) return true;
                await Task.Delay(300);
            }
            Fail(null, new RobloxError(ErrorKind.Refused, MultiInstance.FilesInUse
                ? "Roblox's login files are in use. Close other Roblox windows and account tools, then try again."
                : "Roblox is still open. Close it and try again."));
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
                if (job.Cancellation.IsCancellationRequested || !AccountStore.Accounts.Contains(account)) return false;

                Client client = await StartClient(account, batch.Game, link, trackerId, job.Cancellation);
                if (client == null) return false;
                await WaitUntilReady(client, job.Cancellation);
                await Task.Run(() => RobloxSettings.Revert());
                ClearStep(account);
                if (client.Stage == Stage.Refused)
                {
                    await CloseRefused(client);
                    return false;
                }
                if (!client.Ready.IsCompleted) WatchSlowStart(client);

                bool othersWaiting = queue.Any(j => j.Batch == batch);
                if (batch.SameServer && batch.ServerId == null && othersWaiting) await FindServer(batch, client, job.Cancellation);
                return true;
            }
            catch (RobloxError error)
            {
                Fail(account, error);
                if (error.Kind == ErrorKind.Offline) Stop();
            }
            catch (Win32Exception error)
            {
                Files.Log("Windows couldn't start Roblox", error);
                Fail(account, new RobloxError(ErrorKind.Refused, "Windows couldn't start Roblox: " + error.Message));
            }
            catch (Exception error)
            {
                Files.Log("A launch went wrong", error);
                Fail(account, new RobloxError(ErrorKind.Refused, "Something went wrong. The details are in relucent.log."));
            }
            finally
            {
                ClearStep(account);
            }
            return false;
        }

        static async Task<Client> StartClient(Account account, Game game, string link, long trackerId, CancellationToken token)
        {
            account.Step = StartingStep;
            bool usesSaver = Clients.UsesSaver(account);
            int slot = usesSaver ? Clients.GetFreeSlot() : -1;
            Native.Rect? bounds = usesSaver ? Clients.GetWindowBounds(slot) : null;
            await Task.Run(() =>
            {
                if (!Install.Find()) throw new RobloxError(ErrorKind.Refused, Install.MissingMessage);
                RobloxSettings.Backup();
                if (usesSaver) RobloxSettings.Apply(Preferences.FrameRate, Preferences.LowGraphics, bounds, Install.Folder);
            });
            if (token.IsCancellationRequested || !AccountStore.Accounts.Contains(account)) return null;

            var client = new Client(account, game, trackerId, DateTime.UtcNow)
            {
                UsesSaver = usesSaver,
                Slot = slot,
                WindowMoved = bounds != null
            };
            account.LastUsed = client.Started;
            AccountStore.Save();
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
            Clients.Add(client);
            return client;
        }

        static async Task WaitUntilReady(Client client, CancellationToken token)
        {
            int attempts = 0;
            while (!client.Ready.IsCompleted && Clients.Open.Contains(client) && attempts < AttemptsWithWindow)
            {
                bool updating = client.Stage == Stage.Updating;
                if (DateTime.UtcNow - client.StageSince > (updating ? UpdateTimeout : StartTimeout)) break;
                client.Account.Step = updating ? client.Status : StartingStep;
                if (client.HasLoaded || token.IsCancellationRequested) attempts++;
                await Task.Delay(StartInterval);
                client.ReadLog();
            }
            await Task.Delay(StartInterval);
        }

        static async void WatchSlowStart(Client client)
        {
            while (!client.Ready.IsCompleted && Clients.Open.Contains(client)) await Task.Delay(SlowStartInterval);
            if (client.Stage == Stage.Refused) await CloseRefused(client);
        }

        static async Task CloseRefused(Client client)
        {
            await Clients.Close(client);
            Fail(client.Account, new RobloxError(ErrorKind.NeedsBrowser, "Roblox didn't accept the sign-in. Open the account in the browser and press Play there."));
        }

        static async Task FindServer(Batch batch, Client first, CancellationToken token)
        {
            if (batch.Game == null || !batch.Game.Target.IsPublicGame) return;
            for (int attempt = 0; attempt < JoinAttempts; attempt++)
            {
                if (first.Joined.IsCompleted || !Clients.Open.Contains(first) || token.IsCancellationRequested) break;
                await Task.Delay(JoinInterval);
                first.ReadLog();
            }
            batch.ServerId = first.ServerId;
            batch.PlaceId = first.PlaceId;
        }

        static async Task Wait(int seconds, CancellationToken token)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), token);
            }
            catch (TaskCanceledException)
            {
            }
        }

        static void AddToQueue(Job job)
        {
            queue.Enqueue(job);
            job.Account.Step = "Waiting";
        }

        static void ClearQueue()
        {
            foreach (Job job in queue) job.Account.Step = "";
            queue.Clear();
        }

        static bool IsWaiting(Account account)
        {
            return queue.Any(j => j.Account == account);
        }

        static bool IsStarting(Account account)
        {
            return current != null && current.Account == account && account.Step != "" && !current.Cancellation.IsCancellationRequested;
        }

        static void ClearStep(Account account)
        {
            account.Step = IsWaiting(account) ? "Waiting" : "";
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

        static void Fail(Account account, RobloxError error)
        {
            if (account != null) account.Error = error.Kind == ErrorKind.SignedOut ? "" : GetShortMessage(error.Kind);
            if (Failed != null) Failed(account, error);
        }

        static void UpdateProgress()
        {
            Total = Done + queue.Count + (current == null ? 0 : 1);
            RaiseChanged();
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
            public CancellationToken Cancellation;
        }
    }
}
