using System.Linq;
using NUnit.Framework;
using UnityEngine;

// The slot machine's pure logic (Gacha) and the cue-ball skins file it reads.
public class GachaTests
{
    static BallArt.Skin S(string name, int rarity) => new() { name = name, body = Color.white, band = Color.white, req = BallArt.Req.Gacha, n = rarity };

    static readonly BallArt.Skin[] Pool = { S("a", 0), S("b", 0), S("c", 1), S("d", 2), S("e", 3), new() { name = "shop", req = BallArt.Req.Coins, n = 100 } };

    [Test]
    public void Roll_FollowsTheOdds()
    {
        var rng = new System.Random(7);
        var count = new int[4];
        const int N = 100000;
        for (int i = 0; i < N; i++) count[Gacha.Roll(rng, Pool)]++;
        for (int r = 0; r < 4; r++) Assert.AreEqual(Gacha.Odds[r] / 100.0, count[r] / (double)N, 0.01, Gacha.Rarities[r]);
    }

    [Test]
    public void Roll_SkipsRaritiesWithoutSkins()
    {
        var rng = new System.Random(1);
        var noLegend = Pool.Where(s => s.n != 3 || s.req != BallArt.Req.Gacha).ToArray();
        for (int i = 0; i < 5000; i++) Assert.AreNotEqual(3, Gacha.Roll(rng, noLegend));
        Assert.AreEqual(-1, Gacha.Roll(rng, new[] { Pool[5] }));
    }

    [Test]
    public void Pick_OnlyThatRarity_NeverAShopSkin()
    {
        var rng = new System.Random(3);
        for (int i = 0; i < 200; i++) Assert.Contains(Gacha.Pick(rng, Pool, 0), new[] { 0, 1 });
        Assert.AreEqual(4, Gacha.Pick(rng, Pool, 3));
        Assert.AreEqual(-1, Gacha.Pick(rng, new[] { Pool[5] }, 0));
    }

    [Test]
    public void SpinTen_SameSkinTwice_SecondIsDuplicate()
    {
        var one = new[] { S("a", 0) };
        var pulls = Gacha.Spin(new System.Random(5), one, 10, s => false);
        Assert.AreEqual(10, pulls.Count);
        Assert.IsTrue(pulls[0].fresh);
        Assert.IsTrue(pulls.Skip(1).All(p => !p.fresh && p.skin == 0));
    }

    [Test]
    public void SpinTen_OwnedOrEmptyPool_NoNewOrNothing()
    {
        Assert.IsTrue(Gacha.Spin(new System.Random(2), Pool, 10, s => true).All(p => !p.fresh));
        Assert.AreEqual(0, Gacha.Spin(new System.Random(2), new[] { Pool[5] }, 10, s => false).Count);
    }

    [Test]
    public void Refund_IsPartOfThePrice() => Assert.That(Gacha.Refund(Gacha.Price), Is.GreaterThan(0).And.LessThan(Gacha.Price));

    [Test]
    public void FormatParse_RoundTrip_SameText()
    {
        var text = Gacha.Format(new[]
        {
            new BallArt.Skin { name = "Uno", body = new Color(1, 0, 0), band = new Color(0, 0, 1), req = BallArt.Req.Free },
            new BallArt.Skin { name = "Due", body = Color.white, band = Color.white, pattern = BallArt.Pattern.Stars, patternColor = Color.black, req = BallArt.Req.Gacha, n = 3 },
            new BallArt.Skin { name = "Tre", body = Color.black, band = Color.green, pattern = BallArt.Pattern.Spots, patternColor = Color.yellow, req = BallArt.Req.Secret, n = 2 },
        });
        var back = Gacha.Parse(text);
        Assert.AreEqual(3, back.Count);
        Assert.AreEqual(BallArt.Pattern.Stars, back[1].pattern);
        Assert.AreEqual(BallArt.Req.Gacha, back[1].req);
        Assert.AreEqual(3, back[1].n);
        Assert.AreEqual(BallArt.Req.Secret, back[2].req);
        Assert.AreEqual(text, Gacha.Format(back));
    }

    [Test]
    public void ParseFoto_ImageAndRoundTrip_Kept()
    {
        var back = Gacha.Parse("Terra | #3E9B3A | #3E9B3A | - | - | slot rara | foto Terra\nSenza | #FFFFFF | #FFFFFF | - | - | libera | -\n");
        Assert.AreEqual(2, back.Count);
        Assert.AreEqual("Terra", back[0].image);
        Assert.IsNull(back[1].image);
        Assert.AreEqual("Terra | #3E9B3A | #3E9B3A | - | - | slot rara | foto Terra", Gacha.Line(back[0]));
    }

    [Test]
    public void SkinsFile_EveryFoto_HasItsImage()
    {
        foreach (var s in Gacha.Parse(Resources.Load<TextAsset>("Skins/balls").text))
            if (s.image != null) Assert.IsNotNull(Resources.Load<Texture2D>(BallArt.ImageFolder + s.image), s.name);
    }

    [Test]
    public void Parse_BadLine_Skipped()
    {
        var list = Gacha.Parse("# comment\nBuona | #FFFFFF | #FFFFFF | - | - | libera\nRotta | #FFFFFF | ZZZ | - | - | libera\nAltra | #FFFFFF | #FFFFFF | boh | - | libera\n");
        Assert.AreEqual(1, list.Count);
        Assert.AreEqual("Buona", list[0].name);
    }

    [Test]
    public void Id_SameNameSameId_DifferentNamesDiffer()
    {
        Assert.AreEqual(Gacha.Id("Classica"), Gacha.Id("Classica"));
        Assert.AreNotEqual(Gacha.Id("Classica"), Gacha.Id("Perla"));
    }

    [Test]
    public void SkinsFile_HasTheOldSkinsAndThePool()
    {
        var skins = Gacha.Parse(Resources.Load<TextAsset>("Skins/balls").text);
        Assert.AreEqual(skins.Count, skins.Select(s => s.name).Distinct().Count(), "names must be unique");
        string[] old = { "Classica", "Perla", "Oceano", "Menta", "Ciliegia", "Oro", "Lava", "Notte", "Smeraldo", "Reale", "Ghiaccio", "Pesca",
            "Lime", "Corallo", "Fenicottero", "Bronzo", "Laguna", "Tramonto", "Tempesta", "Vulcano", "Diamante", "Corona", "Abisso", "Fenice",
            "Gentiluomo", "Murano", "Jackpot" };
        CollectionAssert.IsSubsetOf(old, skins.Select(s => s.name).ToList());
        Assert.AreEqual(BallArt.Req.Free, skins[0].req);
        int[] pool = Enumerable.Range(0, 4).Select(r => skins.Count(s => s.req == BallArt.Req.Gacha && s.n == r)).ToArray();
        CollectionAssert.AreEqual(new[] { 23, 14, 10, 3 }, pool);
    }
}
