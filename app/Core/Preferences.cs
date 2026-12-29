using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Relucent
{
    public enum WindowSize
    {
        Normal,
        Small,
        Tiny,
        Minimized
    }

    public enum Saver
    {
        Off,
        Balanced,
        Maximum,
        Custom
    }

    public static class Preferences
    {
        const string FileName = "settings.json";
        const int MaxRecent = 12;
        const int MinWidth = 960;
        const int MinHeight = 600;

        static readonly Dictionary<Saver, Preset> Presets = new Dictionary<Saver, Preset>
        {
            { Saver.Off, new Preset { WindowSize = WindowSize.Normal } },
            { Saver.Balanced, new Preset { FrameRate = 30, LowGraphics = true, WindowSize = WindowSize.Small, LowPriority = true, MemoryLimit = 800 } },
            { Saver.Maximum, new Preset { FrameRate = 15, LowGraphics = true, WindowSize = WindowSize.Tiny, LowPriority = true, MemoryLimit = 400 } }
        };

        public static int FrameRate;
        public static bool LowGraphics;
        public static WindowSize WindowSize;
        public static bool LowPriority;
        public static int MemoryLimit;

        public static int LaunchDelay = 6;
        public static bool SameServer;
        public static bool NameWindows = true;
        public static bool Animations = true;

        public static double Width = 1120;
        public static double Height = 720;
        public static readonly List<Game> Recent = new List<Game>();

        static Preferences()
        {
            Apply(Saver.Balanced);
        }

        public static Saver Saver
        {
            get
            {
                foreach (var preset in Presets)
                {
                    if (preset.Value.IsActive()) return preset.Key;
                }
                return Saver.Custom;
            }
        }

        public static void Apply(Saver saver)
        {
            Preset preset = Presets[saver];
            FrameRate = preset.FrameRate;
            LowGraphics = preset.LowGraphics;
            WindowSize = preset.WindowSize;
            LowPriority = preset.LowPriority;
            MemoryLimit = preset.MemoryLimit;
        }

        public static void Load()
        {
            object data = Files.ReadJson(FileName);
            if (data == null) return;
            FrameRate = (int)Json.GetLong(data, "frameRate");
            LowGraphics = Json.GetBool(data, "lowGraphics");
            WindowSize = (WindowSize)Json.GetLong(data, "windows");
            LowPriority = Json.GetBool(data, "quiet");
            MemoryLimit = (int)Json.GetLong(data, "limit");
            LaunchDelay = (int)Math.Min(60, Math.Max(2, Json.GetLong(data, "delay")));
            SameServer = Json.GetBool(data, "together");
            NameWindows = Json.GetBool(data, "nameWindows");
            Animations = Json.GetBool(data, "motion");
            Width = Math.Max(MinWidth, Json.GetLong(data, "width"));
            Height = Math.Max(MinHeight, Json.GetLong(data, "height"));
            Recent.Clear();
            Recent.AddRange(Files.DecryptList(Json.Get(data, "recent")).Select(Game.FromJson));
            Save();
        }

        public static void Save()
        {
            var data = new Dictionary<string, object>
            {
                { "frameRate", FrameRate },
                { "lowGraphics", LowGraphics },
                { "windows", (int)WindowSize },
                { "quiet", LowPriority },
                { "limit", MemoryLimit },
                { "delay", LaunchDelay },
                { "together", SameServer },
                { "nameWindows", NameWindows },
                { "motion", Animations },
                { "width", (long)Width },
                { "height", (long)Height },
                { "recent", Files.EncryptList(Recent.Select(g => g.ToJson())) }
            };
            Files.TryWrite(Files.GetPath(FileName), Encoding.UTF8.GetBytes(Json.Serialize(data)));
        }

        public static void AddRecent(Game game)
        {
            Recent.RemoveAll(g => g.HasSameTarget(game));
            Recent.Insert(0, game);
            if (Recent.Count > MaxRecent) Recent.RemoveRange(MaxRecent, Recent.Count - MaxRecent);
            Save();
        }

        sealed class Preset
        {
            public int FrameRate;
            public bool LowGraphics;
            public WindowSize WindowSize;
            public bool LowPriority;
            public int MemoryLimit;

            public bool IsActive()
            {
                return Preferences.FrameRate == FrameRate
                    && Preferences.LowGraphics == LowGraphics
                    && Preferences.WindowSize == WindowSize
                    && Preferences.LowPriority == LowPriority
                    && Preferences.MemoryLimit == MemoryLimit;
            }
        }
    }
}
