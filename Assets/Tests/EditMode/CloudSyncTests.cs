using System.Collections.Generic;
using NUnit.Framework;

// CloudSync.Merge and the coin wallet: merging two copies never loses progress.
public class CloudSyncTests
{
    static Dictionary<string, int> D(params (string k, int v)[] p)
    {
        var d = new Dictionary<string, int>();
        foreach (var (k, v) in p) d[k] = v;
        return d;
    }

    [Test]
    public void Merge_FinishedBeatsNotFinished_BothWays()
    {
        var m = CloudSync.Merge(D(("MiniPool.done.1", 1), ("MiniPool.harddone.2", 0)), D(("MiniPool.done.1", 0), ("MiniPool.harddone.2", 1), ("MiniPool.easy.3", 1)));
        Assert.AreEqual(1, m["MiniPool.done.1"]);
        Assert.AreEqual(1, m["MiniPool.harddone.2"]);
        Assert.AreEqual(1, m["MiniPool.easy.3"]);
    }

    [Test]
    public void Merge_Record_LowestNonZero()
    {
        Assert.AreEqual(3, CloudSync.Merge(D(("MiniPool.best.4", 5)), D(("MiniPool.best.4", 3)))["MiniPool.best.4"]);
        Assert.AreEqual(5, CloudSync.Merge(D(("MiniPool.best.4", 5)), D(("MiniPool.best.4", 0)))["MiniPool.best.4"]);
        Assert.AreEqual(2, CloudSync.Merge(D(("MiniPool.best.4", 0)), D(("MiniPool.best.4", 2)))["MiniPool.best.4"]);
    }

    [Test]
    public void Merge_LivesAndShots_TakenTogetherFromTheBetterRun()
    {
        // local: 0 lives in 9 shots; cloud: 1 life in 3 shots -> local (fewer lives), shots 9 not 3
        var m = CloudSync.Merge(D(("MiniPool.lives.7", 0), ("MiniPool.shots.7", 9)), D(("MiniPool.lives.7", 1), ("MiniPool.shots.7", 3)));
        Assert.AreEqual(0, m["MiniPool.lives.7"]);
        Assert.AreEqual(9, m["MiniPool.shots.7"]);
        // same lives: fewer shots
        m = CloudSync.Merge(D(("MiniPool.lives.7", 2), ("MiniPool.shots.7", 9)), D(("MiniPool.lives.7", 2), ("MiniPool.shots.7", 4)));
        Assert.AreEqual(4, m["MiniPool.shots.7"]);
    }

    [Test]
    public void Merge_Selection_LocalWins_CloudOnlyWhenMissing()
    {
        Assert.AreEqual(2, CloudSync.Merge(D(("MiniPool.skin", 2)), D(("MiniPool.skin", 5)))["MiniPool.skin"]);
        Assert.AreEqual(5, CloudSync.Merge(D(), D(("MiniPool.skin", 5)))["MiniPool.skin"]);
    }

    [Test]
    public void Merge_CoinCounters_PerDevice_NothingLost()
    {
        // device a earned 100 and spent 40 here; the cloud knows b's 70 earned and an older a
        var m = CloudSync.Merge(D(("MiniPool.earned.a", 100), ("MiniPool.spent.a", 40)),
            D(("MiniPool.earned.a", 60), ("MiniPool.spent.a", 0), ("MiniPool.earned.b", 70), ("MiniPool.spent.b", 10)));
        var w = new Dictionary<string, (int e, int s)> { ["a"] = (m["MiniPool.earned.a"], m["MiniPool.spent.a"]), ["b"] = (m["MiniPool.earned.b"], m["MiniPool.spent.b"]) };
        Assert.AreEqual(100 - 40 + 70 - 10, CloudSync.Total(w));
    }

    [Test]
    public void Wallet_RoundTrip_AndNeverBelowZero()
    {
        var w = CloudSync.ParseWallet("a:10:30,b:5:0,bad");
        Assert.AreEqual(2, w.Count);
        Assert.AreEqual(0, CloudSync.Total(w));
        Assert.AreEqual(w, CloudSync.ParseWallet(CloudSync.FormatWallet(w)));
    }

    [Test]
    public void Owns_ProgressOnly_NotSettings()
    {
        Assert.IsTrue(CloudSync.Owns("MiniPool.done.3"));
        Assert.IsTrue(CloudSync.Owns("MiniPool.bought.Skin.Oro"));
        Assert.IsFalse(CloudSync.Owns("MiniPool.volume"));
        Assert.IsFalse(CloudSync.Owns("MiniPool.key.Undo"));
    }
}
