using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;

namespace Relucent
{
    public sealed class Game : ObservableObject
    {
        public static readonly Game Home = new Game { Name = "Roblox home" };

        static readonly string[] ShareLinkFields =
        {
            "privateServerInviteData", "experienceInviteData", "experienceDetailsInviteData", "experienceAffiliateData",
            "experienceEventData", "notificationExperienceInviteData", "screenshotInviteData"
        };

        ImageSource icon;

        public Target Target = new Target();
        public string Name { get; set; }
        public long PlayerCount { get; set; }

        public ImageSource Icon
        {
            get { return icon; }
            set { SetProperty(ref icon, value); }
        }

        public string Detail
        {
            get
            {
                if (this == Home) return "Just open the app";
                if (Target.Description != "") return Target.Description;
                return PlayerCount > 0 ? PlayerCount.ToString("N0") + " playing" : "Any server";
            }
        }

        public override string ToString()
        {
            return Name;
        }

        public bool HasSameTarget(Game other)
        {
            Target a = Target;
            Target b = other.Target;
            return a.PlaceId == b.PlaceId && a.UserId == b.UserId && a.ServerId == b.ServerId
                && a.LinkCode == b.LinkCode && a.AccessCode == b.AccessCode && a.ShareCode == b.ShareCode && a.LaunchData == b.LaunchData;
        }

        public Dictionary<string, object> ToJson()
        {
            return new Dictionary<string, object>
            {
                { "name", Name },
                { "place", Target.PlaceId },
                { "universe", Target.UniverseId },
                { "user", Target.UserId },
                { "server", Target.ServerId },
                { "link", Target.LinkCode },
                { "access", Target.AccessCode },
                { "share", Target.ShareCode },
                { "shareType", Target.ShareType },
                { "launchData", Target.LaunchData }
            };
        }

        public static Game FromJson(object data)
        {
            return new Game
            {
                Name = Json.GetString(data, "name"),
                Target = new Target
                {
                    PlaceId = Json.GetLong(data, "place"),
                    UniverseId = Json.GetLong(data, "universe"),
                    UserId = Json.GetLong(data, "user"),
                    ServerId = Json.GetString(data, "server"),
                    LinkCode = Json.GetString(data, "link"),
                    AccessCode = Json.GetString(data, "access"),
                    ShareCode = Json.GetString(data, "share"),
                    ShareType = Json.GetString(data, "shareType"),
                    LaunchData = Json.GetString(data, "launchData")
                }
            };
        }

        public static async Task<List<Game>> Search(string query)
        {
            string parameters = "?searchQuery=" + Uri.EscapeDataString(query) + "&sessionId=" + Guid.NewGuid() + "&pageType=all";
            object result = await Api.Get("apis", "/search-api/omni-search" + parameters);
            return Json.GetList(result, "searchResults")
                .Where(r => Json.GetString(r, "contentGroupType") == "Game")
                .SelectMany(r => Json.GetList(r, "contents").Take(1))
                .Where(c => Json.GetLong(c, "rootPlaceId") > 0)
                .Take(6)
                .Select(c => new Game
                {
                    Name = Json.GetString(c, "name").Trim(),
                    PlayerCount = Json.GetLong(c, "playerCount"),
                    Target = new Target { PlaceId = Json.GetLong(c, "rootPlaceId"), UniverseId = Json.GetLong(c, "universeId") }
                })
                .ToList();
        }

        public static async Task<Game> Load(Target target, Account account)
        {
            if (target.ShareCode != "") target = await ResolveShareLink(target, account);
            if (target.UserId != 0)
            {
                object user = await Api.Get("users", "/v1/users/" + target.UserId);
                return new Game { Name = "@" + Json.GetString(user, "name"), Target = target };
            }
            if (target.UniverseId == 0)
            {
                target.UniverseId = Json.GetLong(await Api.Get("apis", "/universes/v1/places/" + target.PlaceId + "/universe"), "universeId");
            }
            object info = null;
            if (target.UniverseId != 0)
            {
                info = Json.GetList(await Api.Get("games", "/v1/games?universeIds=" + target.UniverseId), "data").FirstOrDefault();
            }
            if (info == null) throw new RobloxError(ErrorKind.Refused, "Roblox doesn't know a game with that ID.");
            if (target.PlaceId == 0) target.PlaceId = Json.GetLong(info, "rootPlaceId");
            return new Game { Name = Json.GetString(info, "name").Trim(), PlayerCount = Json.GetLong(info, "playing"), Target = target };
        }

        static async Task<Target> ResolveShareLink(Target shared, Account account)
        {
            if (account == null) throw new RobloxError(ErrorKind.Refused, "Add an account first. Roblox only opens share links for signed-in accounts.");
            var request = new Dictionary<string, object> { { "linkId", shared.ShareCode }, { "linkType", shared.ShareType } };
            object response = await Api.Post("apis", "/sharelinks/v1/resolve-link", request, account);
            foreach (string field in ShareLinkFields)
            {
                object data = Json.Get(response, field);
                if (data == null) continue;
                var result = new Target
                {
                    PlaceId = Json.GetLong(data, "placeId"),
                    UniverseId = Json.GetLong(data, "universeId"),
                    LinkCode = Json.GetString(data, "linkCode"),
                    ServerId = Json.GetString(data, "instanceId"),
                    LaunchData = Json.GetString(data, "launchData")
                };
                if (result.PlaceId != 0 || result.UniverseId != 0) return result;
            }
            throw new RobloxError(ErrorKind.Refused, "That share link has expired or isn't for a game.");
        }
    }
}
