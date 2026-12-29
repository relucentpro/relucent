using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Relucent
{
    public enum Stage
    {
        Starting,
        Updating,
        Home,
        Joining,
        Playing,
        Disconnected,
        Refused,
        Stuck,
        Closing
    }

    public sealed class Client : ObservableObject
    {
        const int HistoryLength = 48;
        const int MaxPageFaultsPerSecond = 20000;
        const int MaxSlowUpdates = 4;
        const long MaxMemoryLimit = 4096 * ByteSize.Megabyte;

        static readonly TimeSpan TrimInterval = TimeSpan.FromMinutes(5);
        static readonly TimeSpan HiddenTimeout = TimeSpan.FromSeconds(5);
        static readonly Regex JoinLine = new Regex(@"! Joining game '([0-9a-f\-]+)' place (\d{1,18})", RegexOptions.IgnoreCase);

        readonly GameLog log;
        readonly TaskCompletionSource<bool> ready = new TaskCompletionSource<bool>();
        readonly TaskCompletionSource<bool> joined = new TaskCompletionSource<bool>();
        readonly Queue<double> history = new Queue<double>();
        Stage stage;
        long memory;
        long peakMemory;
        double cpu;

        bool lowPriority;
        long memoryLimit;
        int slowUpdates;
        long lastCpuTime;
        long lastPageFaults;
        DateTime lastUpdate;
        DateTime lastTrim;

        internal int Slot = -1;
        internal bool WindowShown;
        internal bool WindowPlaced;
        internal bool WindowMoved;
        internal int BackgroundChecks;
        internal DateTime HiddenSince;
        internal DateTime MissingSince;
        internal Task Closing;

        public Client(Account account, Game game, long trackerId, DateTime started)
        {
            Account = account;
            Game = game;
            TrackerId = trackerId;
            Started = started;
            StageSince = started;
            log = new GameLog(trackerId, started);
        }

        public Account Account { get; private set; }
        public Game Game { get; private set; }
        public long TrackerId { get; private set; }
        public DateTime Started { get; private set; }
        public DateTime StageSince { get; private set; }
        public string ServerId { get; private set; }
        public long PlaceId { get; private set; }

        public int ProcessId { get; set; }
        public long ProcessStartTime { get; set; }
        public IntPtr Window { get; set; }
        public bool UsesSaver { get; set; }
        public bool HasLoaded { get; set; }

        public bool WindowClosed
        {
            get { return HiddenSince != DateTime.MinValue && DateTime.UtcNow - HiddenSince > HiddenTimeout; }
        }

        public Task Ready
        {
            get { return ready.Task; }
        }

        public Task Joined
        {
            get { return joined.Task; }
        }

        public Stage Stage
        {
            get { return stage; }
            set
            {
                if (!SetProperty(ref stage, value)) return;
                StageSince = DateTime.UtcNow;
                OnPropertyChanged("Status", "HasError");
                Account.NotifyClientChanged();
                if (value == Stage.Home || value == Stage.Joining || value == Stage.Playing) HasLoaded = true;
                if (value == Stage.Refused) HasLoaded = false;
                if (value != Stage.Starting && value != Stage.Updating) ready.TrySetResult(true);
            }
        }

        public string Status
        {
            get
            {
                switch (stage)
                {
                    case Stage.Starting: return "Starting";
                    case Stage.Updating: return "Updating Roblox";
                    case Stage.Home: return "On the home screen";
                    case Stage.Joining: return "Joining";
                    case Stage.Playing: return "In game";
                    case Stage.Disconnected: return "Disconnected";
                    case Stage.Refused: return "Sign-in refused";
                    case Stage.Stuck: return "Showing an error";
                    default: return "Closing";
                }
            }
        }

        public bool HasError
        {
            get { return stage == Stage.Disconnected || stage == Stage.Refused || stage == Stage.Stuck; }
        }

        public string GameName
        {
            get { return Game == null ? "Roblox home" : Game.Name; }
        }

        public long Memory
        {
            get { return memory; }
            private set
            {
                if (SetProperty(ref memory, value)) OnPropertyChanged("MemoryText");
                if (value > peakMemory)
                {
                    peakMemory = value;
                    OnPropertyChanged("PeakText");
                }
                history.Enqueue(value);
                if (history.Count > HistoryLength) history.Dequeue();
                OnPropertyChanged("History", "TimeText");
            }
        }

        public double Cpu
        {
            get { return cpu; }
            private set { if (SetProperty(ref cpu, value)) OnPropertyChanged("CpuText"); }
        }

        public double[] History
        {
            get { return history.ToArray(); }
        }

        public string MemoryText
        {
            get { return ByteSize.Format(memory); }
        }

        public string PeakText
        {
            get { return "peak " + ByteSize.Format(peakMemory); }
        }

        public string CpuText
        {
            get { return Math.Round(cpu) + "% CPU"; }
        }

        public string TimeText
        {
            get
            {
                TimeSpan time = DateTime.UtcNow - Started;
                if (time.TotalMinutes < 1) return "just now";
                if (time.TotalHours < 1) return (int)time.TotalMinutes + " min";
                return (int)time.TotalHours + " h " + time.Minutes + " min";
            }
        }

        public void ReadLog()
        {
            foreach (string line in log.ReadNewLines())
            {
                if (stage == Stage.Closing) return;
                ReadLogLine(line);
            }
        }

        public void UpdateUsage(ProcessInfo process)
        {
            DateTime now = DateTime.UtcNow;
            double seconds = (now - lastUpdate).TotalSeconds;
            if (lastCpuTime > 0 && seconds > 0.2)
            {
                double cpuSeconds = (double)(process.CpuTime - lastCpuTime) / TimeSpan.TicksPerSecond;
                double pageFaultsPerSecond = (process.PageFaults - lastPageFaults) / seconds;
                Cpu = Math.Max(0, cpuSeconds / seconds / Environment.ProcessorCount * 100);
                slowUpdates = memoryLimit > 0 && pageFaultsPerSecond > MaxPageFaultsPerSecond ? slowUpdates + 1 : 0;
            }
            lastCpuTime = process.CpuTime;
            lastPageFaults = process.PageFaults;
            lastUpdate = now;
            Memory = process.Memory;
        }

        public void ApplyLimits()
        {
            if (Preferences.LowPriority && !lowPriority)
            {
                Native.SetLowPriority(ProcessId, true);
                lowPriority = true;
            }
            if (Preferences.MemoryLimit > 0 && memoryLimit == 0)
            {
                memoryLimit = Preferences.MemoryLimit * ByteSize.Megabyte;
                Native.SetMemoryLimit(ProcessId, memoryLimit);
            }
            if (memoryLimit > 0 && DateTime.UtcNow - lastTrim > TrimInterval)
            {
                lastTrim = DateTime.UtcNow;
                Native.TrimMemory(ProcessId);
            }
            if (slowUpdates >= MaxSlowUpdates)
            {
                slowUpdates = 0;
                memoryLimit = Math.Min(memoryLimit * 5 / 4, MaxMemoryLimit);
                Native.SetMemoryLimit(ProcessId, memoryLimit);
            }
        }

        public void RemoveLimits(bool force = false)
        {
            if (lowPriority || force) Native.SetLowPriority(ProcessId, false);
            if (memoryLimit > 0 || force) Native.RemoveMemoryLimit(ProcessId);
            lowPriority = false;
            memoryLimit = 0;
            slowUpdates = 0;
            lastTrim = DateTime.MinValue;
        }

        void ReadLogLine(string line)
        {
            bool starting = stage == Stage.Starting || stage == Stage.Updating || stage == Stage.Stuck;
            Match join = JoinLine.Match(line);
            if (join.Success)
            {
                ServerId = join.Groups[1].Value;
                PlaceId = long.Parse(join.Groups[2].Value);
                Stage = Stage.Joining;
                joined.TrySetResult(true);
            }
            else if (line.Contains("Replicator created")) Stage = Stage.Playing;
            else if (starting && line.Contains("SceneManager: resizing main targets")) Stage = Game == null ? Stage.Home : Stage.Joining;
            else if (starting && line.Contains("WebLogin HTTP error")) Stage = Stage.Refused;
            else if (line.Contains("leaveUGCGameInternal")) Stage = Stage.Home;
            else if (line.Contains("Lost connection with reason") || line.Contains("Connection closed by server for reason")) Stage = Stage.Disconnected;
        }
    }
}
