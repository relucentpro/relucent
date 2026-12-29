using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Relucent
{
    public sealed class Target
    {
        static readonly string[] Hosts = { "roblox.com", "www.roblox.com", "web.roblox.com", "m.roblox.com" };

        public long PlaceId;
        public long UniverseId;
        public long UserId;
        public string ServerId = "";
        public string LinkCode = "";
        public string AccessCode = "";
        public string LaunchData = "";
        public string ShareCode = "";
        public string ShareType = "";

        public string Description
        {
            get
            {
                if (UserId != 0) return "Joins a player";
                if (LinkCode != "" || AccessCode != "" || ShareType == "Server") return "Private server";
                return ServerId != "" ? "One exact server" : "";
            }
        }

        public bool IsPublicGame
        {
            get { return UserId == 0 && ServerId == "" && LinkCode == "" && AccessCode == ""; }
        }

        public Target WithServer(string serverId, long placeId)
        {
            var copy = (Target)MemberwiseClone();
            copy.ServerId = serverId;
            if (placeId != 0) copy.PlaceId = placeId;
            return copy;
        }

        public static Target Parse(string text)
        {
            text = (text ?? "").Trim();
            long id;
            if (long.TryParse(text, out id) && id > 0) return new Target { PlaceId = id };

            Match placeAndServer = Regex.Match(text, @"^(\d+)[\s,;:/]+([0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})$");
            if (placeAndServer.Success)
            {
                if (!long.TryParse(placeAndServer.Groups[1].Value, out id) || id == 0) throw InvalidLink("There's no game with that place ID.");
                return new Target { PlaceId = id, ServerId = placeAndServer.Groups[2].Value };
            }
            Guid serverId;
            if (Guid.TryParseExact(text, "D", out serverId)) throw InvalidLink("That's only a server ID. Put the game's place ID in front of it.");

            if (Regex.IsMatch(text, "^roblox:", RegexOptions.IgnoreCase)) return ParseAppLink(text);
            if (Regex.IsMatch(text, @"^([a-z]+\.)?roblox\.com/", RegexOptions.IgnoreCase)) text = "https://" + text;
            Uri uri;
            if (!Regex.IsMatch(text, "^https?://", RegexOptions.IgnoreCase) || !Uri.TryCreate(text, UriKind.Absolute, out uri)) return null;
            if (uri.Host == "ro.blox.com") throw InvalidLink("Open that short link in a browser once, then paste the address you end up on.");
            if (!Hosts.Contains(uri.Host.ToLowerInvariant())) throw InvalidLink("That link isn't from roblox.com.");
            return ParseWebLink(uri);
        }

        public string GetLauncherUrl(long trackerId)
        {
            string request;
            string origin = "PlayButton";
            var values = new List<string>();
            if (UserId != 0)
            {
                request = "RequestFollowUser";
                origin = "JoinUser";
                values.Add("userId=" + UserId);
            }
            else if (ServerId != "")
            {
                request = "RequestGameJob";
                origin = "JoinInstance";
                values.Add("placeId=" + PlaceId);
                values.Add("gameId=" + Uri.EscapeDataString(ServerId));
                values.Add("isPlayTogetherGame=false");
            }
            else if (LinkCode != "" || AccessCode != "")
            {
                request = "RequestPrivateGame";
                values.Add("placeId=" + PlaceId);
                if (AccessCode != "") values.Add("accessCode=" + Uri.EscapeDataString(AccessCode));
                if (LinkCode != "") values.Add("linkCode=" + Uri.EscapeDataString(LinkCode));
            }
            else
            {
                request = "RequestGame";
                values.Add("placeId=" + PlaceId);
                if (LaunchData != "") values.Add("launchData=" + Uri.EscapeDataString(LaunchData));
                values.Add("isPlayTogetherGame=false");
            }
            return "https://www.roblox.com/Game/PlaceLauncher.ashx?request=" + request + "&browserTrackerId=" + trackerId + "&" + string.Join("&", values)
                + "&joinAttemptId=" + Guid.NewGuid() + "&joinAttemptOrigin=" + origin;
        }

        public static string BuildPlayerLink(string ticket, Target target, long trackerId)
        {
            var link = new StringBuilder("roblox-player:1+launchmode:").Append(target == null ? "app" : "play");
            link.Append("+gameinfo:").Append(Uri.EscapeDataString(ticket));
            link.Append("+launchtime:").Append((long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds);
            if (target != null) link.Append("+placelauncherurl:").Append(Uri.EscapeDataString(target.GetLauncherUrl(trackerId)));
            link.Append("+browsertrackerid:").Append(trackerId).Append("+robloxLocale:en_us+gameLocale:en_us+LaunchExp:InApp");
            return link.ToString();
        }

        static Target ParseWebLink(Uri uri)
        {
            Dictionary<string, string> query = ParseQuery(uri.Query);
            List<string> path = uri.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (path.Count > 1 && Regex.IsMatch(path[0], "^[a-z]{2}(-[a-z]{2,4})?$", RegexOptions.IgnoreCase)) path.RemoveAt(0);
            string section = path.Count > 0 ? path[0].ToLowerInvariant() : "";
            long id = 0;
            if (path.Count > 1) long.TryParse(path[1], out id);

            if (section == "share" || section == "share-links") return ParseShareLink(query);
            if (section == "users" && id > 0) return new Target { UserId = id };
            if (section == "games" && id == 0) id = GetId(query, "placeid");
            if (section != "games" || id == 0) throw InvalidLink("There's no game in that link. Copy it from the game's own page.");
            return CreateTarget(id, query);
        }

        static Target ParseAppLink(string text)
        {
            string body = Regex.Replace(text, "^roblox:/*", "", RegexOptions.IgnoreCase);
            int queryStart = body.IndexOf('?');
            string path = (queryStart < 0 ? body.Contains("=") ? "" : body : body.Substring(0, queryStart)).Trim('/').ToLowerInvariant();
            Dictionary<string, string> query = ParseQuery(queryStart < 0 ? body : body.Substring(queryStart));
            if (path == "navigation/share_links") return ParseShareLink(query);
            long userId = GetId(query, "userid");
            long placeId = GetId(query, "placeid");
            if (placeId == 0 && userId != 0) return new Target { UserId = userId };
            if (placeId == 0) throw InvalidLink("There's no game in that link.");
            return CreateTarget(placeId, query);
        }

        static Target CreateTarget(long placeId, Dictionary<string, string> query)
        {
            string serverId = GetValue(query, "gameinstanceid", "gameid", "serverjobid");
            Guid parsed;
            return new Target
            {
                PlaceId = placeId,
                ServerId = Guid.TryParse(serverId, out parsed) ? serverId : "",
                LinkCode = GetValue(query, "privateserverlinkcode", "linkcode"),
                AccessCode = GetValue(query, "accesscode"),
                LaunchData = GetValue(query, "launchdata")
            };
        }

        static Target ParseShareLink(Dictionary<string, string> query)
        {
            string code = GetValue(query, "code");
            if (code == "") throw InvalidLink("That share link is missing its code. Copy the whole link.");
            string type = GetValue(query, "type");
            return new Target { ShareCode = code, ShareType = type == "" ? "ExperienceDetails" : type };
        }

        static Dictionary<string, string> ParseQuery(string text)
        {
            var values = new Dictionary<string, string>();
            foreach (string part in text.TrimStart('?').Split('&'))
            {
                int equals = part.IndexOf('=');
                if (equals > 0) values[part.Substring(0, equals).ToLowerInvariant()] = Uri.UnescapeDataString(part.Substring(equals + 1).Replace('+', ' '));
            }
            return values;
        }

        static string GetValue(Dictionary<string, string> query, params string[] names)
        {
            foreach (string name in names)
            {
                string value;
                if (query.TryGetValue(name, out value) && value != "") return value;
            }
            return "";
        }

        static long GetId(Dictionary<string, string> query, string name)
        {
            long number;
            return long.TryParse(GetValue(query, name), out number) && number > 0 ? number : 0;
        }

        static RobloxError InvalidLink(string message)
        {
            return new RobloxError(ErrorKind.Refused, message);
        }
    }
}
