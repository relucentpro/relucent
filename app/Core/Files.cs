using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Relucent
{
    static class Files
    {
        const int MaxLogSize = 256 * 1024;
        const int ReadAttempts = 10;
        const int ReadInterval = 150;

        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("relucent accounts");
        static readonly object logLock = new object();

        public static readonly string DataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Relucent");

        public static string GetPath(string name)
        {
            return Path.Combine(DataFolder, name);
        }

        public static byte[] Read(string path)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return File.ReadAllBytes(path);
                }
                catch (IOException)
                {
                    if (attempt == ReadAttempts) throw;
                }
                Thread.Sleep(ReadInterval);
            }
        }

        public static object ReadJson(string name)
        {
            string path = GetPath(name);
            if (!File.Exists(path)) return null;
            try
            {
                return Json.Parse(Encoding.UTF8.GetString(Read(path)).TrimStart('\uFEFF'));
            }
            catch (FormatException error)
            {
                Log(name + " is damaged", error);
                return null;
            }
        }

        public static void Write(string path, byte[] bytes, bool keepPrevious = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".new";
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            string previous = path + ".old";
            if (File.Exists(path)) File.Replace(temporary, path, keepPrevious ? previous : null, true);
            else File.Move(temporary, path);
            if (!keepPrevious) File.Delete(previous);
        }

        public static void TryWrite(string path, byte[] bytes)
        {
            try
            {
                Write(path, bytes);
            }
            catch (IOException error)
            {
                Log(Path.GetFileName(path) + " wasn't saved", error);
            }
            catch (UnauthorizedAccessException error)
            {
                Log(Path.GetFileName(path) + " wasn't saved", error);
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

        public static string EncryptList(IEnumerable list)
        {
            return Convert.ToBase64String(Encrypt(Encoding.UTF8.GetBytes(Json.Serialize(list))));
        }

        public static List<object> DecryptList(object data)
        {
            var text = data as string;
            if (text == null) return data as List<object> ?? new List<object>();
            try
            {
                return (List<object>)Json.Parse(Encoding.UTF8.GetString(Decrypt(Convert.FromBase64String(text))));
            }
            catch (CryptographicException error)
            {
                Log("A saved list could not be opened", error);
            }
            catch (FormatException error)
            {
                Log("A saved list is damaged", error);
            }
            return new List<object>();
        }

        public static void Log(string message, Exception error)
        {
            Exception cause = error.GetBaseException();
            var native = cause as Win32Exception;
            string code = native == null ? "0x" + cause.HResult.ToString("X8") : native.NativeErrorCode.ToString();
            IEnumerable<string> methods = Regex.Matches(error.ToString(), @"Relucent\.[\w.<>+`]+(?=\()").Cast<Match>().Select(m => m.Value).Distinct();
            Log(message + " (" + string.Join(", ", new[] { cause.GetType().Name + " " + code }.Concat(methods)) + ")");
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
