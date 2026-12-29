using System;

namespace Relucent
{
    public static class ByteSize
    {
        public const long Megabyte = 1024 * 1024;

        public static string Format(long bytes)
        {
            double megabytes = (double)bytes / Megabyte;
            return megabytes < 1000 ? Math.Round(megabytes) + " MB" : (megabytes / 1024).ToString("0.0") + " GB";
        }
    }
}
