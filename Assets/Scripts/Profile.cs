using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;

// Player profile, friends and account (Cloud Code script "community", actions profile / setProfile / addFriend / removeFriend).
// Visibility: "public" = everyone, "friends" = only the players in the owner's friend list, "private" = only the owner.
// Account on another device: Unity Authentication username + password (Link adds it to this anonymous player, Login signs in
// to it elsewhere: same player id, so the cloud progress, profile, friends and community levels come along).
public static class Profile
{
    /// <summary>Daily challenge reward (community.js DAILY_COINS; the server decides, this is only for the text).</summary>
    public const int DailyCoins = 50;

    public class Friend { public string id, name; }
    public class Level { public string id, name; public int plays, likes; }

    /// <summary>A profile as this player may see it: hidden = private (only id and name), code / visibility / friends only on your own.</summary>
    public class View
    {
        public string id, name, code, visibility;
        public bool hidden, missing, isFriend;
        public CloudSync.Stats summary;
        public List<Level> levels = new();
        public List<Friend> friends = new();
        public bool Mine => id == AuthenticationService.Instance.PlayerId;
    }

    public static readonly (string key, string label)[] Visibilities = { ("public", "Pubblico"), ("friends", "Solo amici"), ("private", "Solo io") };

    /// <summary>A player's profile; null = your own.</summary>
    public static Task<View> Get(string id = null) =>
        Community.Call<View>("profile", id == null ? null : new Dictionary<string, object> { ["id"] = id });

    public static Task<View> SetName(string name) => Community.Call<View>("setProfile", new Dictionary<string, object> { ["name"] = name });

    public static Task<View> SetVisibility(string v) => Community.Call<View>("setProfile", new Dictionary<string, object> { ["visibility"] = v });

    /// <summary>Adds the player with this friend code; returns their profile.</summary>
    public static Task<View> AddFriend(string code) => Community.Call<View>("addFriend", new Dictionary<string, object> { ["code"] = code.Trim().ToUpperInvariant() });

    public static Task<View> RemoveFriend(string id) => Community.Call<View>("removeFriend", new Dictionary<string, object> { ["id"] = id });

    /// <summary>Username of this account, or null = anonymous only (this device).</summary>
    public static async Task<string> Username()
    {
        await Net.SignIn();
        return (await AuthenticationService.Instance.GetPlayerInfoAsync())?.Username;
    }

    /// <summary>Gives this player a username + password, to sign in to it on another device.</summary>
    public static async Task Link(string user, string password)
    {
        await Net.SignIn();
        await AuthenticationService.Instance.AddUsernamePasswordAsync(user, password);
    }

    /// <summary>Switches to the account with this username: this device's progress is merged into it (CloudSync).
    /// Wrong password: the old player comes back (its session token stays, SignOut without clearing credentials).</summary>
    public static async Task Login(string user, string password)
    {
        await Net.SignIn();
        AuthenticationService.Instance.SignOut();
        try { await AuthenticationService.Instance.SignInWithUsernamePasswordAsync(user, password); }
        catch { await Net.SignIn(); throw; }
        CloudSync.Again();
    }
}
