using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Relucent
{
    sealed class GameLog
    {
        const int MaxRead = 1024 * 1024;
        const int HeaderSize = 128 * 1024;

        readonly string trackerLine;
        readonly DateTime since;
        string path;
        long position;
        string partialLine = "";

        public GameLog(long trackerId, DateTime since)
        {
            trackerLine = "websiteBTId is " + trackerId;
            this.since = since.AddSeconds(-5);
        }

        public List<string> ReadNewLines()
        {
            var lines = new List<string>();
            try
            {
                if (path == null) path = FindFile();
                if (path == null) return lines;
                string text = partialLine + ReadText(path, position, MaxRead);
                int end = text.LastIndexOf('\n') + 1;
                partialLine = text.Substring(end);
                lines.AddRange(text.Substring(0, end).Split('\n'));
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            return lines;
        }

        string FindFile()
        {
            var folder = new DirectoryInfo(Path.Combine(Install.Root, "logs"));
            if (!folder.Exists) return null;
            foreach (FileInfo file in folder.GetFiles("*_Player_*_last.log").Where(f => f.CreationTimeUtc >= since && !f.Name.Contains("CrashHandler")))
            {
                bool matches = ReadText(file.FullName, 0, HeaderSize).Contains(trackerLine);
                position = 0;
                if (matches) return file.FullName;
            }
            return null;
        }

        string ReadText(string file, long start, int maxBytes)
        {
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                stream.Seek(start, SeekOrigin.Begin);
                var bytes = new byte[Math.Min(maxBytes, Math.Max(0, stream.Length - start))];
                int count = 0;
                int read;
                while (count < bytes.Length && (read = stream.Read(bytes, count, bytes.Length - count)) > 0) count += read;
                position = start + count;
                return Encoding.UTF8.GetString(bytes, 0, count);
            }
        }
    }
}
