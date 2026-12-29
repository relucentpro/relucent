using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Relucent
{
    static class RobloxSettings
    {
        const string UndoFile = "undo.json";
        const int WriteAttempts = 8;

        static readonly Setting FrameRateCap = new Setting("FramerateCap");
        static readonly Setting GraphicsQuality = new Setting("GraphicsQualityLevel");
        static readonly Setting SavedQuality = new Setting("SavedQualityLevel");
        static readonly Setting Fullscreen = new Setting("Fullscreen");
        static readonly Setting StartMaximized = new Setting("StartMaximized", true);
        static readonly Setting StartPosition = new Setting("StartScreenPosition", true);
        static readonly Setting StartSize = new Setting("StartScreenSize", true);
        static readonly Setting[] Settings = { FrameRateCap, GraphicsQuality, SavedQuality, Fullscreen, StartMaximized, StartPosition, StartSize };

        static readonly Dictionary<string, string> LowGraphicsFlags = new Dictionary<string, string>
        {
            { "DFFlagTextureQualityOverrideEnabled", "True" },
            { "DFIntTextureQualityOverride", "0" },
            { "DFIntDebugFRMQualityLevelOverride", "1" },
            { "DFFlagDebugPauseVoxelizer", "True" },
            { "FIntDebugForceMSAASamples", "1" },
            { "FFlagDebugSkyGray", "True" },
            { "FIntFRMMinGrassDistance", "0" },
            { "FIntFRMMaxGrassDistance", "0" },
            { "DFIntCSGLevelOfDetailSwitchingDistance", "0" },
            { "DFIntCSGLevelOfDetailSwitchingDistanceL12", "0" },
            { "DFIntCSGLevelOfDetailSwitchingDistanceL23", "0" },
            { "DFIntCSGLevelOfDetailSwitchingDistanceL34", "0" }
        };

        static readonly Encoding Latin1 = Encoding.GetEncoding(28591);
        static readonly object fileLock = new object();

        static byte[] backup;
        static string flagsFile;
        static string originalFlags;
        static string appliedFlags;
        static bool reverted = true;

        public static void Load()
        {
            object data = Files.ReadJson(UndoFile);
            if (data == null) return;
            List<object> originals = Json.GetList(data, "own");
            List<object> applied = Json.GetList(data, "used");
            for (int i = 0; i < Settings.Length; i++)
            {
                if (i < originals.Count) Settings[i].Original = originals[i] as string;
                if (i < applied.Count) Settings[i].Applied.AddRange(((List<object>)applied[i]).OfType<string>());
            }
            flagsFile = Json.Get(data, "flagsFile") as string;
            originalFlags = Json.Get(data, "flagsBefore") as string;
            appliedFlags = Json.Get(data, "flagsNow") as string;
            reverted = false;
        }

        public static void Backup()
        {
            lock (fileLock)
            {
                Revert();
                backup = null;
                string file = FindSettingsFile();
                if (file != null) Retry(() => backup = File.ReadAllBytes(file));
            }
        }

        public static void Restore()
        {
            lock (fileLock)
            {
                string file = FindSettingsFile();
                if (file != null && backup != null) Retry(() => File.WriteAllBytes(file, backup));
            }
        }

        public static void Apply(int frameRate, bool lowGraphics, Native.Rect? bounds, string robloxFolder)
        {
            var values = new Dictionary<Setting, string>();
            if (frameRate > 0) values[FrameRateCap] = frameRate.ToString();
            if (lowGraphics)
            {
                values[GraphicsQuality] = "1";
                values[SavedQuality] = "1";
            }
            if (bounds != null)
            {
                values[Fullscreen] = "false";
                values[StartMaximized] = "false";
                values[StartPosition] = FormatVector(bounds.Value.Left, bounds.Value.Top);
                values[StartSize] = FormatVector(bounds.Value.Width, bounds.Value.Height);
            }

            lock (fileLock)
            {
                EditSettings((setting, current) =>
                {
                    if (reverted || setting.Original == null) setting.Original = current;
                    string value;
                    if (!values.TryGetValue(setting, out value)) return current;
                    if (!setting.Applied.Contains(value)) setting.Applied.Add(value);
                    return value;
                });
                if (lowGraphics) WriteFlags(Path.Combine(robloxFolder, @"ClientSettings\ClientAppSettings.json"));
            }
        }

        public static bool Revert(bool windowMoved = true)
        {
            lock (fileLock)
            {
                reverted = EditSettings((setting, current) =>
                {
                    if (setting.Original == null) return current;
                    if (!setting.IsWindowPlacement) return setting.Applied.Contains(current) ? setting.Original : current;
                    if (!windowMoved) setting.Original = current;
                    return setting.Original;
                });
                return RevertFlags() && reverted;
            }
        }

        public static void Reset()
        {
            lock (fileLock)
            {
                if (!Revert()) return;
                foreach (Setting setting in Settings)
                {
                    setting.Original = null;
                    setting.Applied.Clear();
                }
                string undoPath = Files.GetPath(UndoFile);
                Retry(() =>
                {
                    foreach (string file in new[] { undoPath, undoPath + ".old" }.Where(File.Exists)) File.Delete(file);
                });
            }
        }

        static string FindSettingsFile()
        {
            if (!Directory.Exists(Install.Root)) return null;
            return Directory.GetFiles(Install.Root, "GlobalBasicSettings_*.xml")
                .Where(file => Regex.IsMatch(file, @"_\d+\.xml$"))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }

        static bool EditSettings(Func<Setting, string, string> edit)
        {
            return Retry(() =>
            {
                string file = FindSettingsFile();
                if (file == null) return;
                string before = Latin1.GetString(File.ReadAllBytes(file));
                bool isComplete = backup == null || before.TrimEnd().EndsWith("</roblox>");
                string after = isComplete ? before : Latin1.GetString(backup);
                foreach (Setting setting in Settings)
                {
                    after = setting.Pattern.Replace(after, match => edit(setting, match.Value), 1);
                }
                if (after == before) return;
                SaveUndoFile();
                File.WriteAllBytes(file, Latin1.GetBytes(after));
            });
        }

        static string FormatVector(int x, int y)
        {
            return "\n\t\t\t\t<X>" + x + "</X>\n\t\t\t\t<Y>" + y + "</Y>\n\t\t\t";
        }

        static void WriteFlags(string file)
        {
            if (flagsFile != null) return;
            Retry(() =>
            {
                if (flagsFile == null) originalFlags = File.Exists(file) ? File.ReadAllText(file) : null;
                flagsFile = file;
                Dictionary<string, object> flags = ParseFlags(originalFlags);
                foreach (var flag in LowGraphicsFlags) flags[flag.Key] = flag.Value;
                appliedFlags = Json.Serialize(flags);
                SaveUndoFile();
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, appliedFlags);
            });
        }

        static bool RevertFlags()
        {
            if (flagsFile == null) return true;
            bool restored = Retry(() =>
            {
                if (!File.Exists(flagsFile) || File.ReadAllText(flagsFile) != appliedFlags) return;
                if (originalFlags != null)
                {
                    File.WriteAllText(flagsFile, originalFlags);
                    return;
                }
                string folder = Path.GetDirectoryName(flagsFile);
                File.Delete(flagsFile);
                if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
            });
            if (!restored) return false;
            flagsFile = null;
            originalFlags = null;
            appliedFlags = null;
            Retry(SaveUndoFile);
            return true;
        }

        static Dictionary<string, object> ParseFlags(string text)
        {
            try
            {
                return Json.Parse(text) as Dictionary<string, object> ?? new Dictionary<string, object>();
            }
            catch (FormatException)
            {
                return new Dictionary<string, object>();
            }
        }

        static void SaveUndoFile()
        {
            var data = new Dictionary<string, object>
            {
                { "own", Settings.Select(s => s.Original) },
                { "used", Settings.Select(s => s.Applied) },
                { "flagsFile", flagsFile },
                { "flagsBefore", originalFlags },
                { "flagsNow", appliedFlags }
            };
            Files.Write(Files.GetPath(UndoFile), Encoding.UTF8.GetBytes(Json.Serialize(data)));
        }

        static bool Retry(Action action)
        {
            for (int attempt = 1; attempt <= WriteAttempts; attempt++)
            {
                try
                {
                    action();
                    return true;
                }
                catch (IOException error)
                {
                    if (attempt == WriteAttempts) Files.Log("Roblox's settings are busy: " + error.Message);
                }
                catch (UnauthorizedAccessException error)
                {
                    Files.Log("Roblox's settings can't be changed: " + error.Message);
                    return false;
                }
                if (attempt < WriteAttempts) Thread.Sleep(80);
            }
            return false;
        }

        sealed class Setting
        {
            public readonly bool IsWindowPlacement;
            public readonly Regex Pattern;
            public readonly List<string> Applied = new List<string>();
            public string Original;

            public Setting(string name, bool isWindowPlacement = false)
            {
                IsWindowPlacement = isWindowPlacement;
                Pattern = new Regex("(?<=<(\\w+) name=\"" + name + "\">).*?(?=</\\1>)", RegexOptions.Singleline);
            }
        }
    }
}
