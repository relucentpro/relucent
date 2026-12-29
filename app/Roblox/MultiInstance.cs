using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Relucent
{
    static class MultiInstance
    {
        const string MutexName = "ROBLOX_singletonEvent";

        static readonly string[] LoginFiles = { "RobloxCookies.dat", "appStorage.json" };

        static readonly List<FileStream> lockedFiles = new List<FileStream>();
        static readonly List<string> createdFiles = new List<string>();
        static Mutex mutex;

        public static bool Acquire()
        {
            if (mutex != null) return true;
            try
            {
                mutex = new Mutex(false, MutexName);
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                return false;
            }
            string folder = Path.Combine(Install.Root, "LocalStorage");
            Directory.CreateDirectory(folder);
            foreach (string file in LoginFiles) LockFile(Path.Combine(folder, file));
            return true;
        }

        public static void Release()
        {
            if (mutex == null) return;
            foreach (FileStream file in lockedFiles) file.Dispose();
            foreach (string file in createdFiles) File.Delete(file);
            lockedFiles.Clear();
            createdFiles.Clear();
            mutex.Dispose();
            mutex = null;
        }

        static void LockFile(string path)
        {
            try
            {
                bool isNew = !File.Exists(path);
                lockedFiles.Add(new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.None));
                if (isNew) createdFiles.Add(path);
            }
            catch (IOException error)
            {
                Files.Log("Could not lock " + Path.GetFileName(path) + ": " + error.Message);
            }
        }
    }
}
