using System;
using System.Collections.Generic;
using FFO.Shared;
using Godot;
using NVec3 = System.Numerics.Vector3;

namespace FFO.Client;

/// <summary>
/// UDP client transport for the authoritative game server. Sends the shared binary
/// protocol (see shared/Net.cs) and raises events as packets arrive.
/// </summary>
public sealed class GameClient : IDisposable
{
    private PacketPeerUdp _udp;
    private MatchStartAssembler _assembler = new();
    private readonly Dictionary<byte, ulong> _pingSentAt = new();
    private uint _seq;
    private double _pingTimer;
    private byte _pingToken;

    public string Host { get; private set; } = "127.0.0.1";
    public int Port { get; private set; } = 27015;

    public int PlayerId { get; private set; }
    public string ServerName { get; private set; } = "";
    public string ServerVersion { get; private set; } = "";
    public int TickRate { get; private set; } = GameConstants.TickRate;
    public int MaxPlayers { get; private set; } = GameConstants.MaxPlayersPerMatch;
    public ProfileDto Profile { get; private set; }
    public MatchStartDto Match { get; private set; }
    public Snapshot Latest { get; private set; }
    public MatchResultDto Result { get; private set; }
    public int PingMs { get; private set; }
    public string LastError { get; private set; } = "";
    public bool LoggedIn => PlayerId > 0;
    public bool InMatch => Match != null;
    public bool SocketOpen => _udp != null;

    public event Action<GameClient> Welcome;
    public event Action<GameClient> ProfileUpdated;
    public event Action<string, LobbyEnvelope> LobbyMessage;
    public event Action<GameClient> MatchStarted;
    public event Action<GameClient> SnapshotReceived;
    public event Action<List<GameEvent>> EventsReceived;
    public event Action<GameClient> MatchEnded;
    public event Action<string> Failed;
    public event Action<GameClient> SocketLost;

    // ---------------------------------------------------------------- transport

    public Error Connect(string host, int port)
    {
        Disconnect();
        Host = host;
        Port = port;

        _udp = new PacketPeerUdp();
        var err = _udp.Bind(0);
        if (err != Error.Ok)
        {
            _udp = null;
            LastError = $"Cannot open a UDP socket ({err}).";
            Failed?.Invoke(LastError);
            return err;
        }

        err = _udp.SetDestAddress(host, port);
        if (err != Error.Ok)
        {
            _udp.Close();
            _udp = null;
            LastError = $"Cannot reach {host}:{port} ({err}).";
            Failed?.Invoke(LastError);
            return err;
        }

        return Error.Ok;
    }

    public void Disconnect()
    {
        if (_udp == null) return;
        try
        {
            if (LoggedIn && InMatch) SendLeaveMatch();
            _udp.Close();
        }
        catch (Exception)
        {
            // The socket is already gone; nothing useful to report to the player.
        }

        _udp = null;
        PlayerId = 0;
        Profile = null;
        ResetMatch();
        SocketLost?.Invoke(this);
    }

    /// <summary>Drains the receive queue and keeps the session alive with pings.</summary>
    public void Poll(double delta)
    {
        if (_udp == null) return;

        int available = _udp.GetAvailablePacketCount();
        for (int i = 0; i < available; i++)
        {
            byte[] data;
            try
            {
                data = _udp.GetPacket();
            }
            catch (Exception)
            {
                break;
            }

            if (data == null || data.Length == 0) continue;
            Handle(data);
        }

        _pingTimer += delta;
        if (_pingTimer >= 1.0)
        {
            _pingTimer = 0;
            SendPing();
        }
    }

    private void Put(byte[] bytes)
    {
        if (_udp == null) return;
        try
        {
            _udp.PutPacket(bytes);
        }
        catch (Exception e)
        {
            LastError = $"Send failed: {e.Message}";
        }
    }

    private void Handle(byte[] data)
    {
        switch ((ServerOp)data[0])
        {
            case ServerOp.Welcome:
            {
                var r = new ByteReader(data, 1);
                PlayerId = r.I32();
                _ = r.U16();
                ServerName = r.String();
                ServerVersion = r.String();
                TickRate = r.U8();
                MaxPlayers = r.U8();
                Welcome?.Invoke(this);
                break;
            }

            case ServerOp.Error:
            {
                var r = new ByteReader(data, 1);
                _ = r.U8();
                LastError = r.String();
                Failed?.Invoke(LastError);
                break;
            }

            case ServerOp.Lobby:
            {
                var r = new ByteReader(data, 1);
                var envelope = FFO.Shared.Json.Deserialize<LobbyEnvelope>(r.String());
                if (envelope == null) break;
                ApplyEnvelope(envelope);
                LobbyMessage?.Invoke(envelope.Type ?? "", envelope);
                break;
            }

            case ServerOp.MatchStart:
            {
                var dto = _assembler.Add(data);
                if (dto != null)
                {
                    Match = dto;
                    Result = null;
                    Latest = null;
                    MatchStarted?.Invoke(this);
                }
                break;
            }

            case ServerOp.Snapshot:
                Latest = Snapshot.Decode(data);
                SnapshotReceived?.Invoke(this);
                break;

            case ServerOp.Events:
            {
                var (_, events) = EventCodec.Decode(data);
                if (events.Count > 0) EventsReceived?.Invoke(events);
                break;
            }

            case ServerOp.Pong:
                if (data.Length > 1 && _pingSentAt.TryGetValue(data[1], out ulong sentAt))
                {
                    PingMs = (int)Math.Min(int.MaxValue, Time.GetTicksMsec() - sentAt);
                    _pingSentAt.Remove(data[1]);
                }
                break;
        }
    }

    private void ApplyEnvelope(LobbyEnvelope envelope)
    {
        if (!envelope.Ok && !string.IsNullOrEmpty(envelope.Message)) LastError = envelope.Message;

        switch (envelope.Type)
        {
            case "profile":
            case "buy":
            case "openbox":
            case "loadout":
                if (envelope.Ok)
                {
                    Profile = envelope.Read<ProfileDto>() ?? Profile;
                    ProfileUpdated?.Invoke(this);
                }
                break;

            case "matchend":
                Result = envelope.Read<MatchResultDto>();
                if (Result != null)
                {
                    Match = null;
                    Latest = null;
                    _assembler = new MatchStartAssembler();
                    MatchEnded?.Invoke(this);
                }
                break;
        }
    }

    // ---------------------------------------------------------------- handshake

    public void Register(string name, string password) =>
        SendHello(new LobbyRequest { Type = "register", Name = name, Password = password });

    public void Login(string name, string password) =>
        SendHello(new LobbyRequest { Type = "login", Name = name, Password = password });

    private void SendHello(LobbyRequest request)
    {
        var w = new ByteWriter(512);
        w.U8((byte)ClientOp.Hello);
        w.U16((ushort)GameConstants.ProtocolVersion);
        w.String(FFO.Shared.Json.Serialize(request));
        Put(w.ToArray());
    }

    private void SendPing()
    {
        _pingToken = (byte)(_pingToken + 1);
        _pingSentAt[_pingToken] = Time.GetTicksMsec();
        var w = new ByteWriter(4);
        w.U8((byte)ClientOp.Ping);
        w.U8(_pingToken);
        Put(w.ToArray());
    }

    // ------------------------------------------------------------------ in match

    public void SendInput(float dt, float moveX, float moveZ, float yaw, float pitch, InputButtons buttons)
    {
        var w = new ByteWriter(32);
        w.U8((byte)ClientOp.Input);
        NetInput.Encode(_seq++, dt, moveX, moveZ, yaw, pitch, buttons).Write(w);
        Put(w.ToArray());
    }

    public void SendShoot(NVec3 direction)
    {
        var w = new ByteWriter(16);
        w.U8((byte)ClientOp.Shoot);
        w.F32(direction.X);
        w.F32(direction.Y);
        w.F32(direction.Z);
        Put(w.ToArray());
    }

    public void SendAction(ActionKind kind, byte arg = 0, NVec3 aim = default)
    {
        var w = new ByteWriter(24);
        w.U8((byte)ClientOp.Action);
        w.U8((byte)kind);
        w.U8(arg);
        w.F32(aim.X);
        w.F32(aim.Y);
        w.F32(aim.Z);
        Put(w.ToArray());
    }

    public void SendLeaveMatch()
    {
        var w = new ByteWriter(2);
        w.U8((byte)ClientOp.LeaveMatch);
        Put(w.ToArray());
        Match = null;
        Latest = null;
        _assembler = new MatchStartAssembler();
    }

    private void ResetMatch()
    {
        Match = null;
        Latest = null;
        Result = null;
        _assembler = new MatchStartAssembler();
    }

    // -------------------------------------------------------------------- lobby

    public void SendLobby(LobbyRequest request)
    {
        var w = new ByteWriter(768);
        w.U8((byte)ClientOp.Lobby);
        w.String(FFO.Shared.Json.Serialize(request));
        Put(w.ToArray());
    }

    public void RequestProfile() => SendLobby(new LobbyRequest { Type = "profile" });
    public void RequestStore() => SendLobby(new LobbyRequest { Type = "store" });
    public void RequestInfo() => SendLobby(new LobbyRequest { Type = "info" });

    public void Queue(string mode) => SendLobby(new LobbyRequest { Type = "queue", Mode = mode });
    public void Unqueue() => SendLobby(new LobbyRequest { Type = "unqueue" });

    public void Buy(string itemId) => SendLobby(new LobbyRequest { Type = "buy", ItemId = itemId });
    public void OpenBox(string itemId) => SendLobby(new LobbyRequest { Type = "openbox", ItemId = itemId });
    public void SaveLoadout(LoadoutDto loadout) =>
        SendLobby(new LobbyRequest { Type = "loadout", Loadout = loadout });

    public void Chat(string text) => SendLobby(new LobbyRequest { Type = "chat", Text = text });

    public void PartyCreate() => SendLobby(new LobbyRequest { Type = "party_create" });
    public void PartyLeave() => SendLobby(new LobbyRequest { Type = "party_leave" });
    public void PartyJoin(string code) => SendLobby(new LobbyRequest { Type = "party_join", Code = code });
    public void PartyInvite(string name) => SendLobby(new LobbyRequest { Type = "party_invite", Name = name });

    public void RoomCreate(string mode) => SendLobby(new LobbyRequest { Type = "room_create", Mode = mode });
    public void RoomJoin(string code) => SendLobby(new LobbyRequest { Type = "room_join", Code = code });
    public void RoomLeave() => SendLobby(new LobbyRequest { Type = "room_leave" });
    public void RoomStart() => SendLobby(new LobbyRequest { Type = "room_start" });

    public void FriendAdd(string name) => SendLobby(new LobbyRequest { Type = "friend", Name = name });

    public void Dispose() => Disconnect();
}
