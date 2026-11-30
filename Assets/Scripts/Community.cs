using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;

// Community levels ("Crea livelli" > Community): published, listed, liked and counted by the Cloud Code script "community"
// (Assets/CloudCode/community.js, stored in the Cloud Save custom item "community"). The client never writes Cloud Save itself:
// likes and plays of other players' levels need the server.
public static class Community
{
    /// <summary>A published level as the server shows it to this player.</summary>
    public class Entry
    {
        public string id, name, author, authorId, text;
        public long date; // ms since 1970 (UTC)
        public int plays, likes;
        public bool liked, mine, reported;
    }

    /// <summary>Today's daily challenge (UTC day): entry null = nothing published yet; claimed = its coins already paid today.</summary>
    public class Daily
    {
        public string day;
        public Entry entry;
        public bool claimed;
        public int coins;
    }

    /// <summary>Longest level text the server takes (same as community.js).</summary>
    public const int MaxText = 20000;

    /// <summary>List order: newest, most liked, most played.</summary>
    public static readonly (string key, string label)[] Sorts = { ("new", "Nuovi"), ("likes", "Più piaciuti"), ("plays", "Più giocati") };

    /// <summary>One action of the "community" script (also CloudSync and Profile).</summary>
    public static async Task<T> Call<T>(string action, Dictionary<string, object> args = null)
    {
        await Net.SignIn();
        args ??= new Dictionary<string, object>();
        args["action"] = action;
        return await CloudCodeService.Instance.CallEndpointAsync<T>("community", args);
    }

    /// <summary>Publishes (or updates, same name) a level of this player under their player name.</summary>
    public static async Task<Entry> Publish(string name, string text)
    {
        await Net.SignIn();
        string author = await AuthenticationService.Instance.GetPlayerNameAsync(); // made up the first time ("Name#1234")
        int hash = author?.IndexOf('#') ?? -1;
        if (hash > 0) author = author[..hash];
        return await Call<Entry>("publish", new Dictionary<string, object> { ["name"] = name, ["text"] = text, ["author"] = author ?? "" });
    }

    public static Task<List<Entry>> List(string sort) => Call<List<Entry>>("list", new Dictionary<string, object> { ["sort"] = sort });

    /// <summary>Likes the level, or takes the like back; returns it updated.</summary>
    public static Task<Entry> Like(string id) => Call<Entry>("like", new Dictionary<string, object> { ["id"] = id });

    /// <summary>One more play.</summary>
    public static Task<Entry> Played(string id) => Call<Entry>("play", new Dictionary<string, object> { ["id"] = id });

    /// <summary>Takes one of this player's levels off the community.</summary>
    public static Task<Entry> Unpublish(string id) => Call<Entry>("unpublish", new Dictionary<string, object> { ["id"] = id });

    /// <summary>Reports a level (not your own): with community.js REPORT_HIDE reports from different players it leaves the lists.</summary>
    public static Task<Entry> Report(string id) => Call<Entry>("report", new Dictionary<string, object> { ["id"] = id });

    public static Task<Daily> GetDaily() => Call<Daily>("daily");

    /// <summary>The daily challenge was won: the coins it pays (0 = already paid today).</summary>
    public static async Task<int> DailyDone() => (await Call<Daily>("dailyDone")).coins;
}
