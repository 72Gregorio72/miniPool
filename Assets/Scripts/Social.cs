using System.Collections.Generic;
using System.Threading.Tasks;

// The menu PC's social side (Cloud Code script "community", actions ping / online / invite): who is online now,
// and invites to a game. A player is "online" while the game pings (every PingEvery seconds, GameUI.Update);
// an invite carries the host's join code and reaches the friend with their next ping.
public static class Social
{
    /// <summary>Seconds between pings (community.js ONLINE_FOR is how long one keeps you online).</summary>
    public const float PingEvery = 20;

    public class Player { public string id, name; public bool isFriend; }

    /// <summary>An invite to a game: who sent it and the join code of their game.</summary>
    public class Invite { public string fromId, from, code; }

    public class Pong { public Invite invite; }

    /// <summary>"I'm here": keeps you in the online list; returns an invite waiting for you (null = none).</summary>
    public static async Task<Invite> Ping() => (await Community.Call<Pong>("ping"))?.invite;

    /// <summary>Players online now (not you), names containing `search` (empty = all), at most community.js MAX_ONLINE.</summary>
    public static Task<List<Player>> Online(string search) =>
        Community.Call<List<Player>>("online", new Dictionary<string, object> { ["name"] = search ?? "" });

    /// <summary>Invites the player `id` to the game with this join code.</summary>
    public static Task<bool> SendInvite(string id, string code) =>
        Community.Call<bool>("invite", new Dictionary<string, object> { ["id"] = id, ["code"] = code });

    /// <summary>Adds a player as a friend by id (from the online list); returns their profile.</summary>
    public static Task<Profile.View> AddFriend(string id) =>
        Community.Call<Profile.View>("addFriend", new Dictionary<string, object> { ["id"] = id });
}
