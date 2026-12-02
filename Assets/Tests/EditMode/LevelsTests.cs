using System.Linq;
using NUnit.Framework;
using UnityEngine;

// every shipped level builds and is playable: a cue ball, the level's ball (Worlds.BallOf) and a pocket
public class LevelsTests
{
    [Test] public void EveryLevelHasCueBlackAndPocket()
    {
        var files = Resources.LoadAll<TextAsset>("Levels").Where(t => t.name.StartsWith("level")).ToList();
        Assert.IsNotEmpty(files);
        foreach (var t in files)
        {
            var lv = LevelBuilder.Build(t.text, t.name);
            try
            {
                Assert.IsTrue(lv.balls.Any(b => b.number == 0), $"{t.name}: manca la bianca");
                int goal = Worlds.BallOf(int.Parse(t.name.Substring(5)));
                Assert.IsTrue(lv.balls.Any(b => b.number == goal), $"{t.name}: manca la palla {goal}");
                Assert.IsTrue(lv.sheets.Any(s => s.pockets.Count > 0), $"{t.name}: manca la buca");
            }
            finally { Object.DestroyImmediate(lv.root.gameObject); }
        }
    }
    // a negative floor is written before floor 0, which then needs its own "piano 0" line
    [Test] public void NegativeFloorsSurviveWriteAndRead()
    {
        var plans = new System.Collections.Generic.SortedDictionary<int, LevelBuilder.FloorPlan>();
        foreach (int f in new[] { -100, 0 })
        {
            plans[f] = new LevelBuilder.FloorPlan();
            plans[f].cells[new Vector2Int(0, 0)] = '.';
            plans[f].cells[new Vector2Int(1, 0)] = f == 0 ? '#' : 'O';
        }
        var back = LevelBuilder.ReadFloors(LevelBuilder.WriteFloors(plans, out _));
        CollectionAssert.AreEqual(new[] { -100, 0 }, back.Keys);
        Assert.AreEqual('#', back[0].cells[new Vector2Int(1, 0)]);
        Assert.AreEqual('O', back[-100].cells[new Vector2Int(1, 0)]);
    }
}
