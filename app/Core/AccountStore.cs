using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Relucent
{
    public static class AccountStore
    {
        static string path;

        public static readonly ObservableCollection<Account> Accounts = new ObservableCollection<Account>();
        public static readonly ObservableCollection<Group> Groups = new ObservableCollection<Group>();

        public static event Action Changed;

        public static bool Load()
        {
            path = Files.GetPath("accounts.dat");
            foreach (string file in new[] { path, path + ".old" })
            {
                if (!File.Exists(file)) continue;
                try
                {
                    Fill(Json.Parse(Encoding.UTF8.GetString(Files.Decrypt(File.ReadAllBytes(file)))));
                    return true;
                }
                catch (CryptographicException error)
                {
                    Files.Log("Accounts could not be opened: " + error.Message);
                }
                catch (FormatException error)
                {
                    Files.Log("Accounts are damaged: " + error.Message);
                }
            }
            if (!File.Exists(path)) return true;
            File.Move(path, path + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            return false;
        }

        public static void Save()
        {
            var data = new Dictionary<string, object>
            {
                { "version", 1 },
                { "groups", Groups.Select(ToJson).ToList() },
                { "accounts", Accounts.Select(ToJson).ToList() }
            };
            Files.Write(path, Files.Encrypt(Encoding.UTF8.GetBytes(Json.Serialize(data))));
            UpdateGroupCounts();
            if (Changed != null) Changed();
        }

        public static Account Find(long id)
        {
            return Accounts.FirstOrDefault(a => a.Id == id);
        }

        public static Group FindGroup(string id)
        {
            return id == "" ? null : Groups.FirstOrDefault(g => g.Id == id);
        }

        public static Account AddOrUpdate(Account account)
        {
            Account existing = Find(account.Id);
            if (existing == null)
            {
                account.Added = DateTime.UtcNow;
                Accounts.Add(account);
                Save();
                return account;
            }
            existing.Name = account.Name;
            existing.DisplayName = account.DisplayName;
            existing.EncryptedCookie = account.EncryptedCookie;
            existing.SignedOut = false;
            existing.Error = "";
            Save();
            return existing;
        }

        public static Group AddGroup(string name, int colorIndex)
        {
            var group = new Group { Id = Guid.NewGuid().ToString("N").Substring(0, 8), Name = name, ColorIndex = colorIndex };
            Groups.Add(group);
            Save();
            return group;
        }

        public static void RemoveGroup(Group group)
        {
            foreach (Account account in Accounts.Where(a => a.GroupId == group.Id)) account.GroupId = "";
            Groups.Remove(group);
            Save();
        }

        public static void Move(IEnumerable<Account> accounts, Group group)
        {
            foreach (Account account in accounts) account.GroupId = group == null ? "" : group.Id;
            Save();
        }

        public static void Remove(IEnumerable<Account> accounts)
        {
            foreach (Account account in accounts.ToList()) Accounts.Remove(account);
            Save();
            File.Copy(path, path + ".old", true);
        }

        static void UpdateGroupCounts()
        {
            foreach (Group group in Groups) group.Count = Accounts.Count(a => a.GroupId == group.Id);
        }

        static Dictionary<string, object> ToJson(Group g)
        {
            return new Dictionary<string, object> { { "id", g.Id }, { "name", g.Name }, { "tint", g.ColorIndex } };
        }

        static Dictionary<string, object> ToJson(Account a)
        {
            return new Dictionary<string, object>
            {
                { "id", a.Id },
                { "name", a.Name },
                { "display", a.DisplayName },
                { "nick", a.Nickname },
                { "group", a.GroupId },
                { "main", a.Main },
                { "signedOut", a.SignedOut },
                { "robux", a.Robux },
                { "added", a.Added },
                { "used", a.LastUsed },
                { "cookie", a.EncryptedCookie == null ? "" : Convert.ToBase64String(a.EncryptedCookie) }
            };
        }

        static void Fill(object data)
        {
            Groups.Clear();
            Accounts.Clear();
            foreach (object g in Json.GetList(data, "groups"))
            {
                Groups.Add(new Group { Id = Json.GetString(g, "id"), Name = Json.GetString(g, "name"), ColorIndex = (int)Json.GetLong(g, "tint") });
            }
            foreach (object a in Json.GetList(data, "accounts"))
            {
                string cookie = Json.GetString(a, "cookie");
                Accounts.Add(new Account
                {
                    Id = Json.GetLong(a, "id"),
                    Name = Json.GetString(a, "name"),
                    DisplayName = Json.GetString(a, "display"),
                    Nickname = Json.GetString(a, "nick"),
                    GroupId = Json.GetString(a, "group"),
                    Main = Json.GetBool(a, "main"),
                    SignedOut = Json.GetBool(a, "signedOut"),
                    Robux = Json.GetLong(a, "robux"),
                    Added = ParseTime(Json.GetString(a, "added")),
                    LastUsed = ParseTime(Json.GetString(a, "used")),
                    EncryptedCookie = cookie == "" ? null : Convert.FromBase64String(cookie)
                });
            }
            UpdateGroupCounts();
        }

        static DateTime ParseTime(string text)
        {
            DateTime time;
            return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out time) ? time : DateTime.MinValue;
        }
    }
}
