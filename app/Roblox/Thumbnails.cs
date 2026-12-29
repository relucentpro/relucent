using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Relucent
{
    static class Thumbnails
    {
        const int BatchSize = 50;
        const int DecodeWidth = 96;

        static readonly TimeSpan MaxAge = TimeSpan.FromDays(2);

        public static Task LoadAvatars(IEnumerable<Account> accounts)
        {
            return Load(accounts.Where(a => a.Avatar == null), a => a.Id, "u", "users/avatar-headshot?userIds=", (a, image) => a.Avatar = image);
        }

        public static Task LoadIcons(IEnumerable<Game> games)
        {
            IEnumerable<Game> missing = games.Where(g => g.Icon == null && g.Target.UniverseId != 0);
            return Load(missing, g => g.Target.UniverseId, "g", "games/icons?returnPolicy=PlaceHolder&universeIds=", (g, image) => g.Icon = image);
        }

        static async Task Load<T>(IEnumerable<T> items, Func<T, long> getId, string prefix, string path, Action<T, ImageSource> assign)
        {
            var outdated = new List<T>();
            foreach (T item in items.ToList())
            {
                string file = GetCachePath(prefix, getId(item));
                ImageSource cached = File.Exists(file) ? Decode(File.ReadAllBytes(file)) : null;
                if (cached != null) assign(item, cached);
                if (cached == null || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > MaxAge) outdated.Add(item);
            }

            for (int i = 0; i < outdated.Count; i += BatchSize)
            {
                List<T> batch = outdated.Skip(i).Take(BatchSize).ToList();
                object result;
                try
                {
                    string ids = string.Join(",", batch.Select(getId).Distinct());
                    result = await Api.Get("thumbnails", "/v1/" + path + ids + "&size=150x150&format=Png&isCircular=false");
                }
                catch (RobloxError)
                {
                    return;
                }
                foreach (object thumbnail in Json.GetList(result, "data"))
                {
                    string url = Json.GetString(thumbnail, "imageUrl");
                    byte[] bytes = url == "" ? null : await Api.GetImage(url);
                    ImageSource image = Decode(bytes);
                    if (image == null) continue;
                    long targetId = Json.GetLong(thumbnail, "targetId");
                    Files.Write(GetCachePath(prefix, targetId), bytes);
                    foreach (T item in batch.Where(b => getId(b) == targetId)) assign(item, image);
                }
            }
        }

        static string GetCachePath(string prefix, long id)
        {
            return Files.GetPath(@"pictures\" + prefix + id + ".png");
        }

        static ImageSource Decode(byte[] bytes)
        {
            if (bytes == null) return null;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = DecodeWidth;
                image.StreamSource = new MemoryStream(bytes);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (NotSupportedException)
            {
                return null;
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}
