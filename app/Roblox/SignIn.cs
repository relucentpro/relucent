using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Relucent
{
    static class SignIn
    {
        public static async Task<Account> WithCookie(string cookie)
        {
            var account = new Account { Cookie = cookie };
            await Api.LoadProfile(account);
            Account saved = AccountStore.AddOrUpdate(account);
            LoadExtras(saved);
            return saved;
        }

        public static async Task RefreshAll(IEnumerable<Account> accounts)
        {
            foreach (Account account in accounts.Where(a => !a.SignedOut).ToList())
            {
                try
                {
                    await Api.LoadProfile(account);
                    await Api.LoadRobux(account);
                }
                catch (RobloxError error)
                {
                    if (error.Kind == ErrorKind.Offline) break;
                }
                await Task.Delay(120);
            }
            AccountStore.Save();
        }

        static async void LoadExtras(Account account)
        {
            await Thumbnails.LoadAvatars(new[] { account });
            try
            {
                await Api.LoadRobux(account);
                AccountStore.Save();
            }
            catch (RobloxError)
            {
            }
        }
    }
}
