using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

// Cloud save of the player's progress (PlayerPrefs keys of Keys(), never settings like volume or keys) through the Cloud Code
// script "community" (pull / push, Cloud Save player data "progress"). Starts by itself: syncs after the sign-in, then every
// Every seconds if something changed (that groups the changes), offline it tries again every Retry seconds.
// Merge (pure, CloudSyncTests): for every key the better of the two copies, so progress is never lost:
//   done / easy / harddone / bought = finished beats not finished (max); best = lowest record (0 = none);
//   lives + shots of a level go together: fewer lives, then fewer shots; skin / cue / table chosen = this device's choice,
//   the cloud's only on a device that never chose; coins = a wallet of per-device counters (earned.<device>, spent.<device>,
//   each written only by its device, merged with max): coins = all earned - all spent. Coins spent twice on two devices that
//   were both offline go below zero: shown as 0, the debt is paid by the next coins earned.
// push carries the write lock of the pull: if another device wrote in between, the server refuses it and we pull again.
public class CloudSync : MonoBehaviour
{
    const float Every = 5, Retry = 30;
    const int MaxLevel = 100; // shortcut: level indices synced 1..100, raise it if levels ever go past 100
    public const string WalletKey = "MiniPool.wallet", DeviceKey = "MiniPool.device";
    const string Earned = "MiniPool.earned.", Spent = "MiniPool.spent.", Lives = "MiniPool.lives.", Shots = "MiniPool.shots.", Best = "MiniPool.best.";
    static readonly string[] LevelKeys = { "MiniPool.done.", "MiniPool.easy.", "MiniPool.harddone.", Best, Lives, Shots };
    static readonly string[] Selections = { "MiniPool.skin", "MiniPool.skinId", "MiniPool.cue", "MiniPool.table" }; // skin = the old index, skinId = by name (BallArt.SelectedSkin)

    /// <summary>Last sync: true = the cloud has everything, false = offline or failed, null = not yet.</summary>
    public static bool? Synced { get; private set; }

    static CloudSync inst;
    static string sent; // fingerprint of what the cloud has (null = sync at once)
    static bool busy;
    float next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (inst) return;
        var go = new GameObject("CloudSync");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<CloudSync>();
        sent = null;
    }

    void Update()
    {
        if (busy || Time.unscaledTime < next) return;
        next = Time.unscaledTime + Every;
        if (sent == null || Fingerprint(Collect()) != sent) _ = Sync();
    }

    void OnApplicationPause(bool paused) { if (paused && !busy && sent != Fingerprint(Collect())) _ = Sync(); } // phone sent to the background

    /// <summary>Next frame syncs whatever there is (new account signed in).</summary>
    public static void Again() { sent = null; if (inst) inst.next = 0; }

    class Pulled { public Dictionary<string, int> data; public string @lock; }

    /// <summary>Pull, merge into PlayerPrefs, push the merged copy. Errors stay here: offline is normal.</summary>
    public static async Task Sync()
    {
        if (busy) return;
        busy = true;
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                var cloud = await Community.Call<Pulled>("pull");
                var merged = Merge(Collect(), cloud.data ?? new Dictionary<string, int>());
                Apply(merged);
                try
                {
                    await Community.Call<Pulled>("push", new Dictionary<string, object> { ["data"] = merged, ["lock"] = cloud.@lock ?? "", ["text"] = JsonUtility.ToJson(Summary()) }); // the summary rides in "text": Cloud Code takes at most 10 parameters
                    sent = Fingerprint(merged);
                    Synced = true;
                    return;
                }
                catch (Exception) when (attempt < 2) { } // another device wrote in between (write lock): pull again
            }
        }
        catch (Exception e)
        {
            Synced = false;
            if (inst) inst.next = Time.unscaledTime + Retry;
            Debug.Log("MiniPool: salvataggio nel cloud non riuscito (" + e.Message + ")");
        }
        finally { busy = false; }
    }

    // ---------- merge (pure) ----------

    /// <summary>Local and cloud copies into one: for every key the better value (see the top of the file).</summary>
    public static Dictionary<string, int> Merge(IReadOnlyDictionary<string, int> local, IReadOnlyDictionary<string, int> cloud)
    {
        var o = new Dictionary<string, int>();
        foreach (var (k, v) in cloud) o[k] = v;
        foreach (var (k, v) in local)
            o[k] = !o.TryGetValue(k, out int c) || Selections.Contains(k) ? v
                : k.StartsWith(Best) ? (v == 0 ? c : c == 0 ? v : Math.Min(v, c))
                : Math.Max(v, c);
        // the best run of a level: lives and shots of the same copy
        foreach (var k in local.Keys.Where(k => k.StartsWith(Lives) && cloud.ContainsKey(k)))
        {
            string s = Shots + k[Lives.Length..];
            bool ls = local.TryGetValue(s, out int lShots), cs = cloud.TryGetValue(s, out int cShots);
            int l = local[k], c = cloud[k];
            bool cloudBetter = c < l || c == l && cShots > 0 && (lShots == 0 || cShots < lShots);
            o[k] = cloudBetter ? c : l;
            if (cloudBetter ? cs : ls) o[s] = cloudBetter ? cShots : lShots;
        }
        return o;
    }

    /// <summary>A PlayerPrefs key this sync owns (progress, not settings).</summary>
    public static bool Owns(string k) =>
        LevelKeys.Any(k.StartsWith) || k.StartsWith("MiniPool.bought.") || Selections.Contains(k) || k.StartsWith(Earned) || k.StartsWith(Spent);

    static string Fingerprint(Dictionary<string, int> d) => string.Join(";", d.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));

    // ---------- PlayerPrefs ----------

    /// <summary>The progress keys that exist on this device, with the coin wallet spelled out as earned / spent keys.</summary>
    public static Dictionary<string, int> Collect()
    {
        var d = new Dictionary<string, int>();
        void Add(string k) { if (PlayerPrefs.HasKey(k)) d[k] = PlayerPrefs.GetInt(k); }
        for (int i = 1; i <= MaxLevel; i++)
            foreach (var p in LevelKeys) Add(p + i);
        foreach (var u in BallArt.Skins.Cast<BallArt.Unlockable>().Concat(BallArt.Cues)) Add(u.Key);
        foreach (var k in Selections) Add(k);
        foreach (var (dev, (e, s)) in Wallet()) { d[Earned + dev] = e; d[Spent + dev] = s; }
        return d;
    }

    static void Apply(Dictionary<string, int> d)
    {
        var w = new Dictionary<string, (int e, int s)>();
        foreach (var (k, v) in d)
        {
            if (!Owns(k)) continue; // whatever else the cloud has isn't ours to write
            if (k.StartsWith(Earned)) { var dev = k[Earned.Length..]; w[dev] = (v, w.GetValueOrDefault(dev).s); }
            else if (k.StartsWith(Spent)) { var dev = k[Spent.Length..]; w[dev] = (w.GetValueOrDefault(dev).e, v); }
            else if (PlayerPrefs.GetInt(k, int.MinValue) != v) PlayerPrefs.SetInt(k, v);
        }
        PlayerPrefs.SetString(WalletKey, FormatWallet(w));
        PlayerPrefs.Save();
    }

    // ---------- coins ----------

    /// <summary>This device in the wallet: 8 random characters, made once, never synced.</summary>
    static string Device
    {
        get
        {
            var id = PlayerPrefs.GetString(DeviceKey, "");
            if (id.Length == 0) { PlayerPrefs.SetString(DeviceKey, id = Guid.NewGuid().ToString("N")[..8]); PlayerPrefs.Save(); }
            return id;
        }
    }

    static Dictionary<string, (int e, int s)> Wallet()
    {
        if (!PlayerPrefs.HasKey(WalletKey)) // saves from before the wallet: the old coins become this device's
            return new Dictionary<string, (int e, int s)> { [Device] = (PlayerPrefs.GetInt("MiniPool.coins", 0), 0) };
        return ParseWallet(PlayerPrefs.GetString(WalletKey));
    }

    /// <summary>"device:earned:spent,..." -> counters.</summary>
    public static Dictionary<string, (int e, int s)> ParseWallet(string s)
    {
        var w = new Dictionary<string, (int e, int s)>();
        foreach (var part in (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = part.Split(':');
            if (f.Length == 3 && int.TryParse(f[1], out int e) && int.TryParse(f[2], out int sp)) w[f[0]] = (e, sp);
        }
        return w;
    }

    public static string FormatWallet(Dictionary<string, (int e, int s)> w) => string.Join(",", w.Select(p => $"{p.Key}:{p.Value.e}:{p.Value.s}"));

    /// <summary>Coins of a wallet: all earned - all spent, never below 0.</summary>
    public static int Total(Dictionary<string, (int e, int s)> w) => Math.Max(0, w.Values.Sum(v => v.e - v.s));

    /// <summary>GameManager.Coins: setting it records the difference as earned or spent by this device.</summary>
    public static int Coins
    {
        get => Total(Wallet());
        set
        {
            var w = Wallet();
            int d = value - Total(w);
            if (d == 0) return;
            var me = w.GetValueOrDefault(Device);
            w[Device] = d > 0 ? (me.e + d, me.s) : (me.e, me.s - d);
            PlayerPrefs.SetString(WalletKey, FormatWallet(w));
            PlayerPrefs.Save();
        }
    }

    // ---------- what the profile shows ----------

    /// <summary>The profile's numbers (community.js summaryOf): levels beaten per world, crowns, hard, coins, skins in use.</summary>
    [Serializable]
    public class Stats
    {
        public int[] worlds;
        public int crowns, hard, coins, skin, cue, table;
    }

    public static Stats Summary() => new()
    {
        worlds = Enumerable.Range(0, Worlds.Themes.Length)
            .Select(w => Enumerable.Range(1, Worlds.LevelsPerWorld).Count(b => GameManager.Beaten(Worlds.Level(w, b)))).ToArray(),
        crowns = GameManager.Count(GameManager.Crown), hard = GameManager.Count(GameManager.HardDone), coins = GameManager.Coins,
        skin = BallArt.SelectedSkin, cue = BallArt.SelectedCue, table = GameManager.TableSkin,
    };
}
