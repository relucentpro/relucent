using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Relucent
{
    static class Api
    {
        const string Site = "https://www.roblox.com";
        const string CookieName = ".ROBLOSECURITY";
        const int MaxAttempts = 4;
        const int MaxRetryDelay = 20;

        static readonly HttpClient http = CreateClient();
        static readonly Dictionary<long, string> csrfTokens = new Dictionary<long, string>();

        public static string CleanCookie(string text)
        {
            string value = (text ?? "").Trim().Trim('"', '\'');
            if (value.StartsWith(CookieName + "=", StringComparison.OrdinalIgnoreCase)) value = value.Substring(CookieName.Length + 1);
            value = value.TrimEnd(';');
            bool valid = value.Length >= 100 && value.Length <= 8192 && value.All(c => c > ' ' && c < 127 && c != ';' && c != ',' && c != '"');
            return valid ? value : null;
        }

        public static async Task LoadProfile(Account account)
        {
            object profile = (await Send("GET", "users", "/v1/users/authenticated", null, account)).Data;
            long id = Json.GetLong(profile, "id");
            if (id == 0) throw new RobloxError(ErrorKind.Refused, "Roblox didn't say whose account this is. Try again.");
            if (account.Id != 0 && account.Id != id) throw new RobloxError(ErrorKind.Refused, "That sign-in belongs to @" + Json.GetString(profile, "name") + ".");
            account.Id = id;
            account.Name = Json.GetString(profile, "name");
            account.DisplayName = Json.GetString(profile, "displayName");
            account.SignedOut = false;
        }

        public static async Task LoadRobux(Account account)
        {
            object data = (await Send("GET", "economy", "/v1/user/currency", null, account)).Data;
            if (Json.Get(data, "robux") != null) account.Robux = Json.GetLong(data, "robux");
        }

        public static async Task<string> GetTicket(Account account)
        {
            string assertion = "{}";
            try
            {
                assertion = (await Send("GET", "auth", "/v1/client-assertion/", null, account)).Body;
            }
            catch (RobloxError error)
            {
                if (error.Kind != ErrorKind.Refused) throw;
            }
            string ticket = (await Send("POST", "auth", "/v1/authentication-ticket/", assertion, account)).Header("rbx-authentication-ticket");
            if (ticket == "") throw new RobloxError(ErrorKind.Refused, "Roblox didn't hand out a launch ticket. Try again.");
            return ticket;
        }

        public static async Task<object> Get(string host, string path)
        {
            return (await Send("GET", host, path, null, null)).Data;
        }

        public static async Task<object> Post(string host, string path, object body, Account account)
        {
            return (await Send("POST", host, path, Json.Serialize(body), account)).Data;
        }

        public static async Task<byte[]> GetImage(string url)
        {
            var uri = new Uri(url);
            if (uri.Scheme != "https" || !uri.Host.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                return await http.GetByteArrayAsync(uri);
            }
            catch (HttpRequestException)
            {
                return null;
            }
            catch (TaskCanceledException)
            {
                return null;
            }
        }

        static async Task<ApiResponse> Send(string method, string host, string path, string body, Account account)
        {
            for (int attempt = 1; ; attempt++)
            {
                ApiResponse result = await SendOnce(method, host, path, body, account);
                if (result.Status >= 200 && result.Status < 300) return result;

                string token = result.Header("x-csrf-token");
                bool lastAttempt = attempt == MaxAttempts;
                if (!lastAttempt && result.Status == 403 && token != "" && account != null && result.Header("rblx-challenge-id") == "")
                {
                    csrfTokens[account.Id] = token;
                }
                else if (!lastAttempt && result.Status == 429 && result.RetryAfter <= MaxRetryDelay)
                {
                    await Task.Delay(result.RetryAfter * 1000 + 250);
                }
                else if (!lastAttempt && result.Status >= 500)
                {
                    await Task.Delay(attempt * 700);
                }
                else
                {
                    Files.Log(method + " " + host + path.Split('?')[0] + " returned " + result.Status);
                    throw CreateError(result, account);
                }
            }
        }

        static async Task<ApiResponse> SendOnce(string method, string host, string path, string body, Account account)
        {
            using (var request = new HttpRequestMessage(new HttpMethod(method), GetHost(host) + path))
            {
                if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                if (account != null)
                {
                    string token;
                    request.Headers.TryAddWithoutValidation("Cookie", CookieName + "=" + account.Cookie);
                    request.Headers.TryAddWithoutValidation("Referer", Site + "/");
                    request.Headers.TryAddWithoutValidation("Origin", Site);
                    if (csrfTokens.TryGetValue(account.Id, out token)) request.Headers.TryAddWithoutValidation("x-csrf-token", token);
                }
                try
                {
                    using (HttpResponseMessage response = await http.SendAsync(request))
                    {
                        var result = new ApiResponse((int)response.StatusCode, response.Headers, await response.Content.ReadAsStringAsync());
                        if (account != null) UpdateCookie(account, result.Header("Set-Cookie"));
                        return result;
                    }
                }
                catch (HttpRequestException error)
                {
                    Files.Log(host + " can't be reached: " + error.GetBaseException().Message);
                }
                catch (TaskCanceledException)
                {
                    Files.Log(host + " took too long");
                }
                throw new RobloxError(ErrorKind.Offline, "Can't reach Roblox. Check your internet connection.");
            }
        }

        static void UpdateCookie(Account account, string cookies)
        {
            Match match = Regex.Match(cookies, @"(?:^|[,\s])" + Regex.Escape(CookieName) + @"=([^;,\s]+)(.*?)(?=,\s*[\w.\-]+=|$)");
            string attributes = match.Groups[2].Value.ToLowerInvariant();
            if (!match.Success || attributes.Contains("max-age=0") || attributes.Contains("1970")) return;
            string renewed = CleanCookie(match.Groups[1].Value);
            if (renewed == null || renewed == account.Cookie) return;
            account.Cookie = renewed;
            if (AccountStore.Find(account.Id) == account) AccountStore.Save();
        }

        static RobloxError CreateError(ApiResponse result, Account account)
        {
            object error = Json.GetList(result.Data, "errors").FirstOrDefault() ?? result.Data;
            bool wrongDevice = Json.GetLong(error, "code") == 9002 && Json.GetLong(error, "subcode") == 2;
            if (wrongDevice || result.Header("rblx-challenge-id") != "")
            {
                return new RobloxError(ErrorKind.NeedsBrowser, "Roblox wants to check this account first. Open it in the browser and press Play there.");
            }
            if (result.Status == 401)
            {
                if (account != null) account.SignedOut = true;
                return new RobloxError(ErrorKind.SignedOut, "Roblox signed this account out. Sign in again.");
            }
            if (result.Status == 403 && Json.GetString(error, "message") == "User is moderated")
            {
                return new RobloxError(ErrorKind.Refused, "Roblox has restricted this account.");
            }
            if (result.Status == 429)
            {
                int seconds = Math.Max(result.RetryAfter, 10);
                return new RobloxError(ErrorKind.RateLimited, "Roblox wants a break. Try again in " + seconds + " seconds.");
            }
            if (result.Status >= 500) return new RobloxError(ErrorKind.Refused, "Roblox has problems right now (error " + result.Status + ").");
            return new RobloxError(ErrorKind.Refused, "Roblox said no (error " + result.Status + ").");
        }

        static string GetHost(string host)
        {
            return "https://" + host + ".roblox.com";
        }

        static HttpClient CreateClient()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var client = new HttpClient(new HttpClientHandler
            {
                UseCookies = false,
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            });
            client.Timeout = TimeSpan.FromSeconds(20);
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Relucent/1.0");
            return client;
        }

        sealed class ApiResponse
        {
            public readonly int Status;
            public readonly string Body;
            readonly HttpResponseHeaders headers;
            object data;

            public ApiResponse(int status, HttpResponseHeaders headers, string body)
            {
                Status = status;
                Body = body;
                this.headers = headers;
            }

            public object Data
            {
                get
                {
                    if (data != null || Body == "") return data;
                    try
                    {
                        data = Json.Parse(Body);
                    }
                    catch (FormatException)
                    {
                        data = new Dictionary<string, object>();
                    }
                    return data;
                }
            }

            public int RetryAfter
            {
                get
                {
                    int seconds;
                    foreach (string name in new[] { "x-ratelimit-reset", "Retry-After" })
                    {
                        if (int.TryParse(Header(name).Split(',', ';')[0], out seconds)) return Math.Max(1, seconds);
                    }
                    return 2;
                }
            }

            public string Header(string name)
            {
                IEnumerable<string> values;
                return headers.TryGetValues(name, out values) ? string.Join(", ", values) : "";
            }
        }
    }
}
