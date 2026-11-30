using System.IO;
using NUnit.Framework;

// online: who gets their seat back after a dropped connection, how long it is kept, the sounds sent in the state
public class RejoinTests
{
    static readonly (int id, string token, bool gone)[] Seats = { (0, null, false), (1, "aaa", false), (2, "bbb", true) };

    [Test] public void SameToken_GetsItsSeatBack() => Assert.AreEqual(1, MultiplayerGame.RejoinSeat("aaa", Seats));

    [Test] public void UnknownToken_IsAStranger() => Assert.AreEqual(-1, MultiplayerGame.RejoinSeat("zzz", Seats));

    [Test] public void SeatGivenUp_IsNotKept() => Assert.AreEqual(-1, MultiplayerGame.RejoinSeat("bbb", Seats));

    [Test] public void EmptyToken_NeverMatchesTheHost()
    {
        Assert.AreEqual(-1, MultiplayerGame.RejoinSeat(null, Seats));
        Assert.AreEqual(-1, MultiplayerGame.RejoinSeat("", Seats));
    }

    [Test] public void Seat_KeptForTheWindowThenExpires()
    {
        Assert.IsFalse(MultiplayerGame.SeatExpired(-1, 1000), "connected");
        Assert.IsFalse(MultiplayerGame.SeatExpired(10, 10 + MultiplayerGame.RejoinWindow), "still inside the window");
        Assert.IsTrue(MultiplayerGame.SeatExpired(10, 10.1f + MultiplayerGame.RejoinWindow), "past the window");
    }

    [Test] public void Sounds_RoundTripByKindNumber_AndClear()
    {
        var heard = new float[256];
        heard[0] = 1;      // Ball
        heard[3] = 0.5f;   // Pocket
        heard[200] = 0.2f; // a kind this build may not know: still sent by number
        var ms = new MemoryStream();
        MultiplayerGame.WriteSounds(new BinaryWriter(ms), heard);
        ms.Position = 0;

        var got = MultiplayerGame.ReadSounds(new BinaryReader(ms));

        Assert.AreEqual(3, got.Count);
        Assert.AreEqual((0, 1f), got[0]);
        Assert.AreEqual(3, got[1].kind);
        Assert.AreEqual(0.5f, got[1].strength, 0.01f);
        Assert.AreEqual(200, got[2].kind);
        Assert.AreEqual(0, heard[0] + heard[3] + heard[200], "cleared once sent");
    }
}
