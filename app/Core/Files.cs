using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Relucent
{
    static class Files
    {
        const int MaxLogSize = 256 * 1024;

        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("relucent accounts");
        static readonly object logLock = new object();

        public static readonly string DataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Relucent");

        public static string GetPath(string name)
        {
            return Path.Combine(DataFolder, name);
        }

        public static object ReadJson(string name)
        {
            string path = GetPath(name);
            if (!File.Exists(path)) return null;
            try
            {
                return Json.Parse(File.ReadAllText(path));
            }
            catch (FormatException error)
            {
                Log(name + " is damaged: " + error.Message);
                return null;
            }
        }

        public static void Write(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".new";
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, path + ".old", true);
            else File.Move(temporary, path);
        }

        public static void TryWrite(string path, byte[] bytes)
        {
            try
            {
                Write(path, bytes);
            }
            catch (IOException error)
            {
                Log(Path.GetFileName(path) + " wasn't saved: " + error.Message);
            }
            catch (UnauthorizedAccessException error)
            {
                Log(Path.GetFileName(path) + " wasn't saved: " + error.Message);
            }
        }

        public static byte[] Encrypt(byte[] data)
        {
            return ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
        }

        public static byte[] Decrypt(byte[] data)
        {
            return ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);
        }

        public static void Log(string message)
        {
            lock (logLock)
            {
                try
                {
                    string path = GetPath("relucent.log");
                    Directory.CreateDirectory(DataFolder);
                    if (File.Exists(path) && new FileInfo(path).Length > MaxLogSize) File.Delete(path);
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + message + "\r\n");
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }
}
