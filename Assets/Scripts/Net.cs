using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Networking.Transport.Utilities;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

// Host / join through Unity Relay (a join code, no open ports) on Unity Transport.
// Star topology: clients talk only to the host. A message is a byte array whose first byte is its type.
public class Net : IDisposable
{
    public bool IsHost { get; private set; }
    public string Code { get; private set; }
    public Action<int, byte[]> onMessage;          // (from: player id on the host, 0 = host on a client, data)
    public Action<int> onConnected, onDisconnected; // host: player id; client: 0 = the host
    public Unity.Networking.Transport.Error.DisconnectReason lastReason; // why the last Disconnect came (ClosedByRemote = closed on purpose)

    NetworkDriver driver;
    IHostSession listing; // quick match: this match is listed in the public sessions (Sessions API used as a directory, not as the network)
    NetworkPipeline reliable, unreliable;
    readonly List<NetworkConnection> conns = new(); // host: player id = index + 1; client: [0] = host

    /// <summary>Unity Services + anonymous sign-in (Relay, Community).</summary>
    static Task signingIn;

    /// <summary>Services up and signed in; calls made meanwhile wait for the same sign-in (a second one would fail).</summary>
    public static Task SignIn()
    {
        if (signingIn == null || signingIn.IsFaulted || signingIn.IsCanceled || signingIn.IsCompleted && !AuthenticationService.Instance.IsSignedIn)
            signingIn = DoSignIn();
        return signingIn;
    }

    static async Task DoSignIn()
    {
        var options = new InitializationOptions();
#if UNITY_EDITOR
        // Multiplayer Play Mode instances share PlayerPrefs (= the same anonymous player): one profile per editor process
        options.SetProfile("p" + System.Diagnostics.Process.GetCurrentProcess().Id);
#endif
        if (UnityServices.State != ServicesInitializationState.Initialized) await UnityServices.InitializeAsync(options);
        if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    /// <summary>Offline match (vs the computer): a host with no driver, so every Send / Update / Kick does nothing.</summary>
    public static Net Local() => new() { IsHost = true, Code = "" };

    public async Task Host(int maxPlayers)
    {
        await SignIn();
        var alloc = await RelayService.Instance.CreateAllocationAsync(maxPlayers - 1);
        Code = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
        var data = alloc.ToRelayServerData("dtls");
        Create(ref data);
        IsHost = true;
        if (driver.Bind(NetworkEndpoint.AnyIpv4) != 0 || driver.Listen() != 0) throw new Exception("Impossibile aprire la partita");
    }

    public async Task Join(string code)
    {
        await SignIn();
        var join = await RelayService.Instance.JoinAllocationAsync(code.Trim().ToUpperInvariant());
        var data = join.ToRelayServerData("dtls");
        Create(ref data);
        Code = code;
        conns.Add(driver.Connect(data.Endpoint));
    }

    /// <summary>Client whose connection dropped: a new driver and a new Relay allocation on the same join code.</summary>
    public async Task Rejoin()
    {
        if (driver.IsCreated) driver.Dispose();
        conns.Clear();
        await Join(Code);
    }

    /// <summary>Host: the connection that came in as player `from` takes back the seat of player `to` (rejoin); the old one is closed.</summary>
    public void Move(int from, int to)
    {
        if (!IsHost || from == to || from - 1 >= conns.Count || to - 1 >= conns.Count) return;
        if (conns[to - 1].IsCreated) driver.Disconnect(conns[to - 1]);
        conns[to - 1] = conns[from - 1];
        conns[from - 1] = default;
    }

    // quick match: the open lobbies are public sessions carrying the Relay join code and the game mode in properties
    const string CodeKey = "code", ModeKey = "mode";

    /// <summary>Join code of an open public match of this mode, null if there is none.</summary>
    public static async Task<string> FindQuick(string mode)
    {
        await SignIn();
        var found = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions
        {
            Count = 20, // shortcut: newest 20, filtered by mode here (not on the server), index the property if lists ever grow past that
            SortOptions = { new SortOption(SortOrder.Descending, SortField.CreationTime) },
        });
        foreach (var s in found.Sessions)
            if (s.Properties != null && s.Properties.TryGetValue(ModeKey, out var m) && m.Value == mode
                && s.Properties.TryGetValue(CodeKey, out var p) && !string.IsNullOrEmpty(p.Value)) return p.Value;
        return null;
    }

    /// <summary>Host: list this match for quick match (strangers looking for the same mode find it with FindQuick).</summary>
    public async Task Publish(int maxPlayers, string mode)
    {
        listing = await MultiplayerService.Instance.CreateSessionAsync(new SessionOptions
        {
            MaxPlayers = maxPlayers,
            IsPrivate = false,
            SessionProperties = new()
            {
                [CodeKey] = new SessionProperty(Code, VisibilityPropertyOptions.Public),
                [ModeKey] = new SessionProperty(mode, VisibilityPropertyOptions.Public),
            },
        });
    }

    /// <summary>Host: take the match off the quick match list (started or closed).</summary>
    public void Unpublish()
    {
        var s = listing;
        listing = null;
        s?.DeleteAsync().ContinueWith(t => { if (t.IsFaulted) UnityEngine.Debug.LogWarning("[Net] " + t.Exception?.GetBaseException().Message); });
    }

    void Create(ref RelayServerData data)
    {
        var settings = new NetworkSettings(Allocator.Temp);
        settings.WithRelayParameters(ref data);
        settings.WithNetworkConfigParameters(disconnectTimeoutMS: 10000); // a dropped client is noticed in 10 s (default 30), then it has RejoinWindow to come back
        settings.WithFragmentationStageParameters(payloadCapacity: 32 * 1024); // level text + ball list fit in one message
        driver = NetworkDriver.Create(settings);
        reliable = driver.CreatePipeline(typeof(FragmentationPipelineStage), typeof(ReliableSequencedPipelineStage));
        unreliable = driver.CreatePipeline(typeof(FragmentationPipelineStage));
    }

    public void Update()
    {
        if (!driver.IsCreated) return;
        driver.ScheduleUpdate().Complete();
        if (IsHost)
        {
            NetworkConnection c;
            while ((c = driver.Accept()) != default)
            {
                conns.Add(c);
                onConnected?.Invoke(conns.Count);
            }
        }
        for (int i = 0; i < conns.Count; i++)
        {
            int from = IsHost ? i + 1 : 0;
            NetworkEvent.Type type;
            while (driver.IsCreated && conns[i].IsCreated && (type = driver.PopEventForConnection(conns[i], out var reader)) != NetworkEvent.Type.Empty)
            {
                if (type == NetworkEvent.Type.Data)
                {
                    var bytes = new byte[reader.Length];
                    reader.ReadBytes(bytes.AsSpan());
                    onMessage?.Invoke(from, bytes);
                }
                else if (type == NetworkEvent.Type.Connect) onConnected?.Invoke(from);
                else if (type == NetworkEvent.Type.Disconnect)
                {
                    lastReason = reader.Length > 0 ? (Unity.Networking.Transport.Error.DisconnectReason)reader.ReadByte() : default;
                    conns[i] = default;
                    onDisconnected?.Invoke(from);
                }
            }
        }
    }

    // host: to = player id, -1 = everyone; client: always to the host
    public void Send(int to, byte[] data, bool reliableSend = true)
    {
        if (!driver.IsCreated) return;
        if (!IsHost) SendTo(conns[0], data, reliableSend);
        else if (to < 0) foreach (var c in conns) SendTo(c, data, reliableSend);
        else if (to - 1 < conns.Count) SendTo(conns[to - 1], data, reliableSend);
    }

    public void Kick(int id)
    {
        if (IsHost && id - 1 < conns.Count && conns[id - 1].IsCreated) driver.Disconnect(conns[id - 1]);
        if (IsHost && id - 1 < conns.Count) conns[id - 1] = default;
    }

    void SendTo(NetworkConnection c, byte[] data, bool reliableSend)
    {
        if (!c.IsCreated) return;
        if (driver.BeginSend(reliableSend ? reliable : unreliable, c, out var w) != 0) return;
        w.WriteBytes(data.AsSpan());
        driver.EndSend(w);
    }

    public void Dispose()
    {
        Unpublish();
        if (!driver.IsCreated) return;
        driver.ScheduleUpdate().Complete();
        foreach (var c in conns) if (c.IsCreated) driver.Disconnect(c);
        driver.ScheduleUpdate().Complete();
        driver.Dispose();
    }

    // message helpers
    public static byte[] Msg(byte type, Action<BinaryWriter> body)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(type);
        body?.Invoke(w);
        w.Flush();
        return ms.ToArray();
    }
}
