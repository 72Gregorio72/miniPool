using NUnit.Framework;

public class RulesTests
{
    static readonly int[] None = { };
    static Rules.Outcome Eval(int firstHit, int[] potted, int[] lost) => Rules.Evaluate(firstHit, potted, lost);

    [Test] public void EightPotted_Wins_EvenAsFirstShot() => Assert.IsTrue(Eval(3, new[] { 8 }, None).win);

    [Test] public void Crown_OnlyAtOrUnderPar()
    {
        Assert.IsTrue(Rules.Crown(3, 3));
        Assert.IsTrue(Rules.Crown(2, 3));
        Assert.IsFalse(Rules.Crown(4, 3), "over par");
        Assert.IsFalse(Rules.Crown(0, 3), "never won");
        Assert.IsFalse(Rules.Crown(1, 0), "no par set");
    }

    [Test] public void Reward_NothingInEasy_BonusesAddUp()
    {
        Assert.AreEqual(0, Rules.Reward(Rules.Mode.Easy, true, true, false), "easy earns nothing");
        Assert.AreEqual(5, Rules.Reward(Rules.Mode.Normal, false, false, false), "replay");
        Assert.AreEqual(25, Rules.Reward(Rules.Mode.Normal, true, false, false), "first win");
        Assert.AreEqual(70, Rules.Reward(Rules.Mode.Hard, true, true, true), "first win in hard with the crown");
    }

    [Test] public void Reward_SecretLevel_PaysTenTimes()
    {
        Assert.AreEqual(250, Rules.Reward(Rules.Mode.Normal, true, false, false, secret: true), "first win of a secret");
        Assert.AreEqual(0, Rules.Reward(Rules.Mode.Easy, true, true, false, secret: true), "easy still earns nothing");
    }

    [Test] public void SecretOpen_OnlyWithEveryCrown()
    {
        Assert.IsTrue(Rules.SecretOpen(15, 15));
        Assert.IsFalse(Rules.SecretOpen(14, 15), "one crown missing");
        Assert.IsFalse(Rules.SecretOpen(0, 0), "a world with no levels");
    }

    [Test] public void Crowns_OnePerCrownedLevel_SecretsIncluded()
    {
        var levels = new[] { 1, 2, 3, 2, Worlds.Secret(0) };
        Assert.AreEqual(3, Rules.Crowns(levels, l => l != 3), "1, 2 and the secret; a level listed twice counts once");
    }

    [Test] public void Secret_MapsToItsWorld_GoalIsTheEight()
    {
        Assert.AreEqual(101, Worlds.Secret(0));
        Assert.AreEqual((2, 8), (Worlds.WorldOf(Worlds.Secret(2)), Worlds.BallOf(Worlds.Secret(2))));
        Assert.IsFalse(Worlds.IsSecret(90));
    }

    [Test] public void Unlocked_OnlyAfterThePreviousIsDone()
    {
        var order = new[] { 1, 2, 3, 16 };
        System.Func<int, bool> done = l => l == 1 || l == 3;
        Assert.IsTrue(Rules.Unlocked(order, 1, done), "first always open");
        Assert.IsTrue(Rules.Unlocked(order, 2, done), "1 done");
        Assert.IsFalse(Rules.Unlocked(order, 3, done), "2 not done, even if 3 itself was");
        Assert.IsTrue(Rules.Unlocked(order, 16, done), "next world's first follows the previous world's last");
        Assert.IsFalse(Rules.Unlocked(order, 99, done), "missing level");
    }

    [Test] public void ParLine_ReadAndIgnoredByObjects()
    {
        const string text = "#0#\n---\n8 3 0\ntiri 4\n";
        Assert.AreEqual(4, LevelBuilder.ParOf(text));
        Assert.AreEqual(0, LevelBuilder.ParOf("#0#\n"));
        Assert.AreEqual(1, LevelBuilder.ParseObjects(text).Count);
    }

    [Test] public void FoulsLine_ReadNextToPar()
    {
        const string text = "#0#\n---\n8 3 0\ntiri 4\nfalli 2\n";
        Assert.AreEqual(2, LevelBuilder.FoulsOf(text));
        Assert.AreEqual(4, LevelBuilder.ParOf(text));
        Assert.AreEqual(0, LevelBuilder.FoulsOf("#0#\n"));
    }

    [Test] public void Run_ForgivenFoul_ThenRestart_ThenWin()
    {
        var run = new Rules.Run();
        run.Begin(1);
        run.Shot();
        Assert.AreEqual((1, 1), (run.attempts, run.shots));
        Assert.AreEqual(Rules.Run.End.Forgiven, run.EndShot(-1, None, None, 8, out var msg), "the level's one foul pays for it");
        StringAssert.Contains("Fallo concesso", msg);
        Assert.AreEqual(Rules.Run.End.Continue, run.EndShot(3, None, None, 8, out msg));
        Assert.IsNull(msg);
        Assert.AreEqual(Rules.Run.End.Restart, run.EndShot(-1, None, None, 8, out msg), "no fouls left");
        StringAssert.Contains("ricomincia", msg);
        run.Begin(1);
        Assert.AreEqual((2, 0, 1), (run.attempts, run.shots, run.foulsLeft), "restart: new attempt, shots and fouls from scratch");
        Assert.AreEqual(Rules.Run.End.Win, run.EndShot(8, new[] { 8 }, None, 8, out _));
    }

    [Test] public void Run_LostWhileAiming_AppliesFoulWithoutCountingAShot()
    {
        var run = new Rules.Run();
        run.Begin(1);
        run.Shot();
        Assert.AreEqual(Rules.Run.End.Continue, run.EndShot(3, None, None, 8, out _));

        Assert.AreEqual(Rules.Run.End.Forgiven, run.EndIdleLoss(0, 8, out _), "a cue lost between shots spends a foul");
        Assert.AreEqual((1, 1, 0), (run.attempts, run.shots, run.foulsLeft), "no extra shot is counted");
        Assert.AreEqual(Rules.Run.End.Continue, run.EndIdleLoss(BallArt.Grey, 8, out _), "a grey ball is harmless");
        Assert.AreEqual(Rules.Run.End.Restart, run.EndIdleLoss(3, 8, out _), "a numbered ball lost with no fouls left restarts");
        Assert.AreEqual((1, 1), (run.attempts, run.shots), "the idle loss did not count as a shot");
    }

    [Test] public void SpendFoul_ForgivesUntilNoneLeft()
    {
        int left = 2;
        Assert.IsTrue(Rules.SpendFoul(ref left));
        Assert.IsTrue(Rules.SpendFoul(ref left));
        Assert.AreEqual(0, left);
        Assert.IsFalse(Rules.SpendFoul(ref left), "none left: restart");
        Assert.AreEqual(0, left);
    }

    [Test] public void AnyBallHitFirst_IsFine()
    {
        var o = Eval(8, None, None);
        Assert.IsFalse(o.restart || o.win);
    }

    [Test] public void ObjectBallsPottedOrGreyLost_NoRestart()
    {
        var o = Eval(2, new[] { 1, 12 }, new[] { BallArt.Grey });
        Assert.IsFalse(o.restart || o.win);
    }

    [Test] public void CueFouls_Restart()
    {
        Assert.IsTrue(Eval(-1, None, None).restart, "no ball hit");
        Assert.IsTrue(Eval(2, new[] { 0 }, None).restart, "cue potted");
        Assert.IsTrue(Eval(2, None, new[] { 0 }).restart, "cue off the table / spikes");
    }

    [Test] public void LevelBall_IsTheTarget()
    {
        Assert.IsTrue(Rules.Evaluate(BallArt.Grey, new[] { 3 }, None, target: 3).win, "level ball potted, first hit a grey ball");
        Assert.IsFalse(Rules.Evaluate(3, new[] { 8 }, None, target: 3).win, "the 8 is just another ball here");
        Assert.IsTrue(Rules.Evaluate(1, None, new[] { 3 }, target: 3).restart, "level ball lost");
        Assert.IsFalse(Rules.Evaluate(BallArt.Grey, new[] { BallArt.Grey }, new[] { BallArt.Grey }, target: 3).restart, "grey balls can go anywhere");
    }

    [Test] public void NumberedBallLost_IsFoul_GreyIsNot()
    {
        Assert.IsTrue(Rules.Evaluate(1, None, new[] { 5 }, target: 3).restart, "a numbered ball off the table");
        Assert.IsTrue(Rules.Evaluate(1, None, new[] { BallArt.Grey, 8 }, target: 3).restart, "the 8 off the table, not the target");
        Assert.IsFalse(Rules.Evaluate(1, new[] { 5 }, None, target: 3).restart, "numbered balls can still be potted");
    }

    static Rules.PoolShot Pool(int group, bool cleared, int firstHit, int[] potted, int[] lost = null, bool isBreak = false) =>
        Rules.EightBall(group, cleared, isBreak, firstHit, potted, lost ?? None);

    [Test] public void EightBall_Break()
    {
        var s = Pool(0, false, 1, new[] { 3, 12 }, isBreak: true);
        Assert.IsTrue(!s.foul && s.keepTurn && s.assign == 0, "a pot on the break keeps the turn, table stays open");
        Assert.IsFalse(Pool(0, false, 1, None, isBreak: true).keepTurn);
        Assert.IsTrue(Pool(0, false, 1, new[] { 8 }, isBreak: true).shooterWins);
    }

    [Test] public void EightBall_OpenTableAssignsTheFirstPotted()
    {
        var s = Pool(0, false, 12, new[] { 12, 3 });
        Assert.AreEqual(2, s.assign);
        Assert.IsTrue(s.keepTurn);
        Assert.IsTrue(Pool(0, false, 8, None).foul, "the 8 first on an open table");
    }

    [Test] public void EightBall_TurnAndFouls()
    {
        Assert.IsTrue(Pool(1, false, 2, new[] { 2 }).keepTurn);
        var s = Pool(1, false, 2, new[] { 10 });
        Assert.IsTrue(!s.foul && !s.keepTurn, "only the opponent's ball went in: turn passes, no foul");
        Assert.IsTrue(Pool(1, false, 10, new[] { 2 }).foul, "hit the opponent's ball first");
        Assert.IsTrue(Pool(1, false, 2, new[] { 0 }).foul, "scratch");
        Assert.IsTrue(Pool(1, false, -1, None).foul, "nothing hit");
        Assert.IsTrue(Pool(1, false, 2, None, new[] { 5 }).foul, "ball off the table");
        Assert.IsTrue(Pool(1, true, 3, None).foul, "group cleared: the 8 must be hit first");
    }

    [Test] public void EightBall_TheEight()
    {
        Assert.IsTrue(Pool(1, true, 8, new[] { 8 }).shooterWins);
        var early = Pool(1, false, 2, new[] { 2, 8 });
        Assert.IsTrue(early.over && !early.shooterWins, "the 8 before the group is cleared loses");
        var scratch = Pool(1, true, 8, new[] { 8, 0 });
        Assert.IsTrue(scratch.over && !scratch.shooterWins, "the 8 with a scratch loses");
        Assert.IsFalse(Pool(1, true, 8, None, new[] { 8 }).shooterWins, "the 8 off the table loses");
    }

    [Test] public void EightLost_Restarts() => Assert.IsTrue(Eval(8, None, new[] { 8 }).restart);

    [Test] public void EightPottedWithCue_RestartsNotWins()
    {
        var o = Eval(8, new[] { 8, 0 }, None);
        Assert.IsTrue(o.restart && !o.win);
    }

    [Test] public void LevelText_RoundTripsThroughCells()
    {
        const string text = "##O\n#.0\n  #\n";
        var cells = LevelBuilder.ToCells(text, new UnityEngine.Vector2Int(5, -3));
        Assert.AreEqual('O', cells[new UnityEngine.Vector2Int(7, -1)]); // top-right
        Assert.IsFalse(cells.ContainsKey(new UnityEngine.Vector2Int(5, -3))); // spaces are empty
        Assert.AreEqual(text, LevelBuilder.ToText(cells, out var min));
        Assert.AreEqual(new UnityEngine.Vector2Int(5, -3), min);
    }

    [Test] public void LevelText_ObjectsRoundTripOnTheFineGrid()
    {
        const string text = "###\n#>#\n#.#\n---\n8 4 0\n0 3 4\n";
        var objs = new System.Collections.Generic.Dictionary<UnityEngine.Vector2Int, char>();
        var cells = LevelBuilder.ToCells(text, new UnityEngine.Vector2Int(2, 1), objs);
        Assert.AreEqual('>', cells[new UnityEngine.Vector2Int(3, 2)], "the booster tile stays under the ball");
        Assert.AreEqual('0', objs[new UnityEngine.Vector2Int(3 + 6, 4 + 3)]);
        Assert.AreEqual(text, LevelBuilder.ToText(cells, out _, objs));
    }

    [Test] public void LevelText_GridBallsBecomeObjects()
    {
        var objs = new System.Collections.Generic.Dictionary<UnityEngine.Vector2Int, char>();
        var cells = LevelBuilder.ToCells("#0#\n", UnityEngine.Vector2Int.zero, objs);
        Assert.AreEqual('.', cells[new UnityEngine.Vector2Int(1, 0)]);
        Assert.AreEqual('0', objs[new UnityEngine.Vector2Int(3, 0)]);
    }

    [Test] public void LevelText_BoosterAnglesRoundTrip()
    {
        var objs = new System.Collections.Generic.Dictionary<UnityEngine.Vector2Int, char>();
        var angles = new System.Collections.Generic.Dictionary<UnityEngine.Vector2Int, int>();
        var cells = LevelBuilder.ToCells("#^#\n#V#\n---\n> 1 1 45\n", UnityEngine.Vector2Int.zero, objs, angles);
        Assert.AreEqual(45, angles[new UnityEngine.Vector2Int(1, 1)], "angle line wins over the char");
        Assert.AreEqual(180, angles[new UnityEngine.Vector2Int(1, 0)], "legacy V = 180");
        Assert.AreEqual("#>#\n#>#\n---\n> 1 0 180\n> 1 1 45\n", LevelBuilder.ToText(cells, out _, objs, angles));
    }

    [Test] public void NineBall_LowestFirstAndPotKeepsTurn()
    {
        var s = Rules.NineBall(1, 1, new[] { 4 }, None);
        Assert.IsTrue(!s.foul && s.keepTurn && !s.over);
        Assert.IsFalse(Rules.NineBall(1, 1, None, None).keepTurn, "nothing potted: turn passes");
        Assert.IsTrue(Rules.NineBall(2, 5, new[] { 2 }, None).foul, "hit the 5 before the 2");
        Assert.IsTrue(Rules.NineBall(1, -1, None, None).foul);
        Assert.IsTrue(Rules.NineBall(1, 1, new[] { 0 }, None).foul);
    }

    [Test] public void NineBall_NineWinsOnlyWithoutFoul()
    {
        Assert.IsTrue(Rules.NineBall(1, 1, new[] { 9 }, None).shooterWins, "combo on the 9 wins");
        var s = Rules.NineBall(1, 3, new[] { 9 }, None);
        Assert.IsTrue(s.foul && !s.over && s.respot, "9 potted with a foul: respotted");
        s = Rules.NineBall(1, 1, None, new[] { 9 });
        Assert.IsTrue(s.foul && s.respot, "9 off the table: foul and respot");
    }

    [Test] public void Snooker_RedThenColourThenRed()
    {
        var s = Rules.Snooker(1, 15, 1, new[] { 1, 1 }, None);
        Assert.IsTrue(!s.foul && s.keepTurn && s.points == 2 && s.nextOn == 0, "two reds: 2 points, a colour next");
        s = Rules.Snooker(0, 13, 7, new[] { 7 }, None);
        Assert.IsTrue(!s.foul && s.points == 7 && s.nextOn == 1 && s.respot.Contains(7), "black after a red: respotted, a red next");
        s = Rules.Snooker(1, 15, 1, None, None);
        Assert.IsTrue(!s.keepTurn && !s.foul && s.nextOn == 1, "missed pot: turn passes, red for the other");
        CollectionAssert.AreEqual(new[] { 2, 3, 4, 5, 6, 7 }, Rules.SnookerBallsOn(0));
        Assert.AreEqual(147, Rules.SnookerRemaining(1, 15));
        Assert.AreEqual(27, Rules.SnookerRemaining(2, 0));
        Assert.AreEqual(7, Rules.SnookerRemaining(7, 0));
    }

    [Test] public void Snooker_FoulsGiveAtLeastFour()
    {
        var s = Rules.Snooker(1, 15, 1, new[] { 0 }, None);
        Assert.IsTrue(s.foul && s.penalty == 4 && !s.keepTurn, "cue potted");
        Assert.AreEqual(6, Rules.Snooker(1, 15, 6, None, None).penalty, "pink hit first when on a red");
        Assert.AreEqual(7, Rules.Snooker(1, 15, 1, new[] { 1, 7 }, None).penalty, "black potted with a red");
        s = Rules.Snooker(0, 10, 3, new[] { 5 }, None);
        Assert.IsTrue(s.foul && s.penalty == 5 && s.respot.Contains(5), "nominated green (hit first), potted blue");
        Assert.AreEqual(4, Rules.Snooker(1, 15, -1, None, None).penalty, "nothing hit");
        Assert.IsTrue(Rules.Snooker(1, 15, 1, None, new[] { 1 }).foul, "red off the table");
    }

    [Test] public void Snooker_ClearanceInOrderAndFrameEnd()
    {
        var s = Rules.Snooker(1, 1, 1, new[] { 1 }, None);
        Assert.AreEqual(0, s.nextOn, "last red potted: still a colour of choice");
        s = Rules.Snooker(0, 0, 4, new[] { 4 }, None);
        Assert.IsTrue(s.nextOn == 2 && s.respot.Contains(4), "colour after the last red is respotted, then yellow");
        s = Rules.Snooker(2, 0, 2, new[] { 2 }, None);
        Assert.IsTrue(s.nextOn == 3 && s.respot.Count == 0 && s.points == 2, "yellow stays down");
        Assert.IsTrue(Rules.Snooker(3, 0, 4, None, None).foul, "brown hit before the green");
        Assert.IsTrue(Rules.Snooker(7, 0, 7, new[] { 7 }, None).over, "final black");
        s = Rules.Snooker(7, 0, 7, new[] { 0 }, None);
        Assert.IsTrue(s.over && s.foul && s.penalty == 7, "foul on the final black ends the frame");
    }

    [Test] public void Title_OnePerWorldBeaten()
    {
        Assert.AreEqual("Novellino", Rules.Title(0));
        Assert.AreEqual("Apprendista", Rules.Title(1));
        Assert.AreEqual("Pool Master", Rules.Title(Rules.Titles.Length - 1));
        Assert.AreEqual("Pool Master", Rules.Title(99), "more worlds than titles: the top one");
    }
}
