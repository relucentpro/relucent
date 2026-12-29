using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        public static bool FilesInUse { get; private set; }

        public static bool Acquire()
        {
            if (mutex != null) return true;
            try
            {
                mutex = new Mutex(false, MutexName);
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                FilesInUse = false;
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                FilesInUse = false;
                return false;
            }
            string folder = Path.Combine(Install.Root, "LocalStorage");
            FilesInUse = !LoginFiles.All(file => LockFile(Path.Combine(folder, file)));
            if (FilesInUse) Release();
            return !FilesInUse;
        }

        public static void Release()
        {
            if (mutex == null) return;
            foreach (FileStream file in lockedFiles) file.Dispose();
            foreach (string file in createdFiles) DeleteFile(file);
            lockedFiles.Clear();
            createdFiles.Clear();
            mutex.Dispose();
            mutex = null;
        }

        static bool LockFile(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                bool isNew = !File.Exists(path);
                lockedFiles.Add(new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.None));
                if (isNew) createdFiles.Add(path);
                return true;
            }
            catch (IOException error)
            {
                LogFailure(path, error);
            }
            catch (UnauthorizedAccessException error)
            {
                LogFailure(path, error);
            }
            return false;
        }

        static void DeleteFile(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException error)
            {
                Files.Log("Could not delete " + Path.GetFileName(path), error);
            }
        }

        static void LogFailure(string path, Exception error)
        {
            if (!FilesInUse) Files.Log("Could not lock " + Path.GetFileName(path), error);
        }
    }
}
