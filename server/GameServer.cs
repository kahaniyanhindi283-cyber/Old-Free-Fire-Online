using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using FFO.Shared;

namespace FFO.Server;

public sealed class ServerConfig
{
    public int Port = 27015;
    public string Name = "Old Free Fire Online — Official";
    public string Version = "1.0.0";
    public int MaxPlayersPerMatch = GameConstants.MaxPlayersPerMatch;
    public float QueueMaxWaitSeconds = 18f;
    public bool RegistrationOpen = true;

    public static ServerConfig FromEnvironment()
    {
        var cfg = new ServerConfig();
        string port = Environment.GetEnvironmentVariable("FFO_PORT");
        if (int.TryParse(port, out int p) && p > 0 && p < 65536) cfg.Port = p;
        string name = Environment.GetEnvironmentVariable("FFO_SERVER_NAME");
        if (!string.IsNullOrWhiteSpace(name)) cfg.Name = name;
        return cfg;
    }
}

/// <summary>One connected human player. The UDP endpoint identifies the session.</summary>
public sealed class Session
{
    public int PlayerId;
    public IPEndPoint End;
    public long AccountId;
    public string Name = "";
    public ProfileDto Profile;
    public Match Match;
    public string PartyCode = "";
    public string RoomCode = "";
    public bool Queued;
    public MatchMode QueueMode;
    public float QueuedAt;
    public float LastSeen;
    public uint LastHelloAt;
    public bool Authed;

    public bool InMatch => Match != null;
    public bool InLobby => !InMatch;
}

/// <summary>
/// Authoritative UDP game server: session handling, accounts, matchmaking,
/// custom rooms, parties, friends and match orchestration.
/// Every combatant in a match is a connected human session — there is no bot code path.
/// </summary>
public sealed class GameServer
{
    private readonly UdpClient _udp;
    private readonly ServerConfig _config;
    private readonly Accounts _accounts;
    private readonly ConcurrentQueue<(byte[] Data, IPEndPoint From)> _inbox = new();
    private readonly Dictionary<int, Session> _sessions = new();
    private readonly Dictionary<string, Session> _byEndPoint = new();
    private readonly Dictionary<string, Room> _rooms = new();
    private readonly Dictionary<string, Party> _parties = new();
    private readonly Dictionary<string, Match> _matches = new();
    private readonly Dictionary<MatchMode, List<Session>> _queues = new();
    private readonly Dictionary<int, uint> _rateWindow = new();
    private readonly Random _random = new();
    private readonly DateTime _startedAt = DateTime.UtcNow;

    private int _nextPlayerId = 1;
    private int _tickCounter;
    private float _uptime;
    private bool _running;

    public GameServer(ServerConfig config, Accounts accounts)
    {
        _config = config;
        _accounts = accounts;
        _udp = new UdpClient(new IPEndPoint(IPAddress.Any, config.Port));
        _udp.Client.ReceiveBufferSize = 1 << 20;
        _udp.Client.SendBufferSize = 1 << 20;
        foreach (MatchMode mode in Enum.GetValues<MatchMode>()) _queues[mode] = new List<Session>();
    }

    public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    public void Start()
    {
        _running = true;
        _ = Task.Run(ReceiveLoopAsync);
        _ = Task.Run(TickLoopAsync);
    }

    public void Stop()
    {
        _running = false;
        try { _udp.Close(); } catch { /* socket already closed */ }
    }

    // ------------------------------------------------------------------
    // Loops
    // ------------------------------------------------------------------

    private async Task ReceiveLoopAsync()
    {
        while (_running)
        {
            try
            {
                UdpReceiveResult result = await _udp.ReceiveAsync().ConfigureAwait(false);
                if (result.Buffer.Length > 0 && result.Buffer.Length <= 2048)
                    _inbox.Enqueue((result.Buffer, result.RemoteEndPoint));
            }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { await Task.Delay(2).ConfigureAwait(false); }
        }
    }

    private async Task TickLoopAsync()
    {
        var last = DateTime.UtcNow;
        var step = TimeSpan.FromMilliseconds(1000.0 / GameConstants.TickRate);
        while (_running)
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)(now - last).TotalSeconds;
            last = now;
            if (dt > 0.25f) dt = 0.25f;
            _uptime += dt;
            _tickCounter++;

            try { Pump(dt); }
            catch (Exception ex) { Log($"tick error: {ex.Message}"); }

            TimeSpan spent = DateTime.UtcNow - now;
            if (spent < step) await Task.Delay(step - spent).ConfigureAwait(false);
        }
    }

    private void Pump(float dt)
    {
        while (_inbox.TryDequeue(out var packet)) HandlePacket(packet.Data, packet.From);

        foreach (var match in _matches.Values.ToArray())
        {
            match.Tick(dt);
            match.BroadcastSnapshot(dt);
        }

        UpdateMatchmaking(dt);
        PruneSessions();

        if (_tickCounter % 40 == 0) PushQueueStatus();
    }

    // ------------------------------------------------------------------
    // Packet routing
    // ------------------------------------------------------------------

    private void HandlePacket(byte[] data, IPEndPoint from)
    {
        ClientOp op = (ClientOp)data[0];
        string key = from.ToString();

        if (!_rateWindow.TryGetValue(from.GetHashCode(), out uint count))
        {
            _rateWindow[from.GetHashCode()] = 1;
        }
        else
        {
            _rateWindow[from.GetHashCode()] = count + 1;
            if (count > 1200) return; // flood guard; window resets each second
        }
        if (_tickCounter % GameConstants.TickRate == 0 && count > 0) _rateWindow[from.GetHashCode()] = 1;

        _byEndPoint.TryGetValue(key, out Session session);

        switch (op)
        {
            case ClientOp.Hello:
                HandleHello(data, from);
                return;
            case ClientOp.Ping:
                // A client that is idle in the lobby only sends pings, so a ping must keep the
                // session alive or it would be pruned by PruneSessions mid-lobby.
                if (session != null) session.LastSeen = _uptime;
                Send(from, new byte[] { (byte)ServerOp.Pong, data.Length > 1 ? data[1] : (byte)0 });
                return;
        }

        if (session == null || !session.Auth()) return;
        session.LastSeen = _uptime;

        try
        {
            switch (op)
            {
                case ClientOp.Input:
                {
                    if (session.Match == null) return;
                    var input = NetInput.From(new ByteReader(data, 1));
                    session.Match.HandleInput(session.Match.FindPlayer(session.PlayerId), input);
                    return;
                }
                case ClientOp.Shoot:
                {
                    if (session.Match == null) return;
                    var r = new ByteReader(data, 1);
                    Vector3 dir = new(r.F32(), r.F32(), r.F32());
                    session.Match.HandleShoot(session.Match.FindPlayer(session.PlayerId), dir);
                    return;
                }
                case ClientOp.Action:
                {
                    if (session.Match == null) return;
                    var r = new ByteReader(data, 1);
                    var kind = (ActionKind)r.U8();
                    byte arg = r.U8();
                    Vector3 aim = new(r.F32(), r.F32(), r.F32());
                    session.Match.HandleAction(session.Match.FindPlayer(session.PlayerId), kind, arg, aim);
                    return;
                }
                case ClientOp.Lobby:
                    HandleLobby(session, data);
                    return;
                case ClientOp.LeaveMatch:
                    LeaveMatch(session, true);
                    return;
            }
        }
        catch (Exception ex)
        {
            Log($"packet {op} error: {ex.Message}");
        }
    }

    private void HandleHello(byte[] data, IPEndPoint from)
    {
        var r = new ByteReader(data, 1);
        int version = r.U16();
        if (version != GameConstants.ProtocolVersion)
        {
            SendError(from, 1, $"Protocol mismatch: server {GameConstants.ProtocolVersion}, client {version}");
            return;
        }

        string json = r.String();
        var request = Json.Deserialize<LobbyRequest>(json) ?? new LobbyRequest();

        ProfileDto profile;
        string error;
        switch (request.Type)
        {
            case "register":
                if (!_config.RegistrationOpen) { SendError(from, 2, "Registration is closed"); return; }
                (profile, error) = _accounts.Register(request.Name, request.Password);
                break;
            case "login":
                (profile, error) = _accounts.Login(request.Name, request.Password);
                break;
            default:
                SendError(from, 3, "Unsupported handshake");
                return;
        }

        if (profile == null)
        {
            SendError(from, 4, error ?? "Login failed");
            return;
        }

        string key = from.ToString();
        if (_byEndPoint.TryGetValue(key, out Session existing))
        {
            existing.AccountId = profile.AccountId;
            existing.Name = profile.Name;
            existing.Profile = profile;
            existing.LastSeen = _uptime;
            SendWelcome(existing);
            SendProfile(existing);
            return;
        }

        var session = new Session
        {
            PlayerId = _nextPlayerId++,
            End = from,
            AccountId = profile.AccountId,
            Name = profile.Name,
            Profile = profile,
            LastSeen = _uptime,
        };

        _sessions[session.PlayerId] = session;
        _byEndPoint[key] = session;
        Log($"{session.Name} connected from {from}");
        SendWelcome(session);
        SendProfile(session);
    }

    private void SendWelcome(Session session)
    {
        var w = new ByteWriter(256);
        w.U8((byte)ServerOp.Welcome);
        w.I32(session.PlayerId);
        w.U16((ushort)GameConstants.ProtocolVersion);
        w.String(_config.Name, 64);
        w.String(_config.Version, 16);
        w.U8((byte)GameConstants.TickRate);
        w.U8((byte)GameConstants.MaxPlayersPerMatch);
        Send(session.End, w.ToArray());
    }

    private void HandleLobby(Session session, byte[] data)
    {
        var r = new ByteReader(data, 1);
        var request = Json.Deserialize<LobbyRequest>(r.String()) ?? new LobbyRequest();

        switch (request.Type)
        {
            case "profile":
            case "refresh":
                SendProfile(session);
                break;

            case "loadout":
                SaveLoadout(session, request);
                break;

            case "store":
                Send(session.End, LobbyEnvelope.Make("store", BuildStore(session)));
                break;

            case "buy":
                Buy(session, request.ItemId);
                break;

            case "openbox":
                OpenBox(session, request.ItemId);
                break;

            case "friend":
                AddFriend(session, request.Name);
                break;

            case "party_create":
                CreateParty(session);
                break;

            case "party_join":
                JoinParty(session, request.Code);
                break;

            case "party_leave":
                LeaveParty(session);
                break;

            case "party_invite":
                InviteToParty(session, request.Name);
                break;

            case "room_create":
                CreateRoom(session, request.Mode);
                break;

            case "room_join":
                JoinRoom(session, request.Code);
                break;

            case "room_leave":
                LeaveRoom(session);
                break;

            case "room_start":
                StartRoom(session);
                break;

            case "queue":
                StartQueue(session, request.Mode);
                break;

            case "unqueue":
                StopQueue(session);
                break;

            case "chat":
                BroadcastChat(session, request.Text);
                break;

            case "info":
                Send(session.End, LobbyEnvelope.Make("info", ServerInfo()));
                break;

            default:
                Send(session.End, LobbyEnvelope.Make<object>("error", null, false, "Unknown request"));
                break;
        }
    }

    // ------------------------------------------------------------------
    // Profile + store
    // ------------------------------------------------------------------

    private void SendProfile(Session session)
    {
        ProfileDto profile = _accounts.LoadProfile(session.AccountId);
        if (profile == null) return;
        profile.Friends = MarkOnline(profile.Friends);
        session.Profile = profile;
        Send(session.End, LobbyEnvelope.Make("profile", profile));
    }

    private List<FriendDto> MarkOnline(List<FriendDto> friends)
    {
        foreach (var friend in friends)
        {
            var online = _sessions.Values.FirstOrDefault(s =>
                string.Equals(s.Name, friend.Name, StringComparison.OrdinalIgnoreCase));
            friend.Online = online != null;
            friend.Status = online == null ? "Offline" : online.InMatch ? "In match" : online.Queued ? "In queue" : "Lobby";
            if (online?.Profile != null) friend.RankPoints = online.Profile.RankPoints;
        }
        return friends;
    }

    private void SaveLoadout(Session session, LobbyRequest request)
    {
        if (request.Loadout == null)
        {
            Send(session.End, LobbyEnvelope.Make<object>("loadout", null, false, "Missing loadout"));
            return;
        }
        var (ok, error) = _accounts.SaveLoadout(session.AccountId, request.Loadout);
        if (!ok)
        {
            Send(session.End, LobbyEnvelope.Make<object>("loadout", null, false, error));
            return;
        }
        SendProfile(session);
    }

    private List<StoreItemDto> BuildStore(Session session)
    {
        var owned = new HashSet<string>(session.Profile?.Owned ?? new List<string>());
        var list = new List<StoreItemDto>();
        foreach (var entry in Catalog.StoreEntries())
        {
            list.Add(new StoreItemDto
            {
                Id = entry.Id,
                Name = entry.Name,
                Category = entry.Category,
                Rarity = entry.Rarity,
                Price = entry.Price,
                Currency = entry.Currency,
                Owned = owned.Contains(entry.Id),
                Description = entry.Description,
                Color = entry.Color,
            });
        }
        return list;
    }

    private void Buy(Session session, string itemId)
    {
        var (ok, error, profile) = _accounts.Buy(session.AccountId, itemId);
        if (!ok)
        {
            Send(session.End, LobbyEnvelope.Make<object>("buy", null, false, error));
            return;
        }
        session.Profile = profile;
        Send(session.End, LobbyEnvelope.Make("buy", profile));
    }

    private void OpenBox(Session session, string boxId)
    {
        var (ok, error, profile, reward) = _accounts.OpenLootBox(session.AccountId, boxId);
        if (!ok)
        {
            Send(session.End, LobbyEnvelope.Make<object>("openbox", null, false, error));
            return;
        }
        session.Profile = profile;
        var dto = new LootBoxResultDto { RewardId = reward, RewardName = Catalog.DisplayName(reward) };
        Send(session.End, LobbyEnvelope.Make("openbox", dto));
        SendProfile(session);
    }

    private void AddFriend(Session session, string name)
    {
        var (ok, error, friends) = _accounts.AddFriend(session.AccountId, name);
        var payload = new ProfileDto { Friends = MarkOnline(friends ?? new List<FriendDto>()) };
        Send(session.End, LobbyEnvelope.Make("friend", payload, ok, error ?? ""));
        if (ok) SendProfile(session);
    }

    // ------------------------------------------------------------------
    // Parties
    // ------------------------------------------------------------------

    private void CreateParty(Session session)
    {
        LeaveParty(session, false);
        string code = NewCode(_parties.Keys);
        var party = new Party { Code = code, LeaderId = session.PlayerId };
        party.Members.Add(session.PlayerId);
        _parties[code] = party;
        session.PartyCode = code;
        BroadcastParty(party);
    }

    private void JoinParty(Session session, string code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (!_parties.TryGetValue(code, out Party party))
        {
            Send(session.End, LobbyEnvelope.Make<object>("party", null, false, "Party not found"));
            return;
        }
        if (party.Members.Count >= MatchModes.TeamSize(MatchMode.Squad) * 4)
        {
            Send(session.End, LobbyEnvelope.Make<object>("party", null, false, "Party full"));
            return;
        }
        LeaveParty(session, false);
        party.Members.Add(session.PlayerId);
        session.PartyCode = code;
        BroadcastParty(party);
    }

    private void LeaveParty(Session session, bool notify = true)
    {
        if (string.IsNullOrEmpty(session.PartyCode)) return;
        if (_parties.TryGetValue(session.PartyCode, out Party party))
        {
            party.Members.Remove(session.PlayerId);
            if (party.LeaderId == session.PlayerId)
                party.LeaderId = party.Members.Count > 0 ? party.Members[0] : 0;
            if (party.Members.Count == 0) _parties.Remove(party.Code);
            else BroadcastParty(party);
        }
        session.PartyCode = "";
        if (notify) Send(session.End, LobbyEnvelope.Make<object>("party", null, true, "Left party"));
    }

    private void InviteToParty(Session session, string name)
    {
        var target = _sessions.Values.FirstOrDefault(s =>
            string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        if (target == null)
        {
            Send(session.End, LobbyEnvelope.Make<object>("party", null, false, "Player is not online"));
            return;
        }
        if (string.IsNullOrEmpty(session.PartyCode)) CreateParty(session);
        JoinParty(target, session.PartyCode);
        Send(target.End, LobbyEnvelope.Make("notice", new NoticeDto
        {
            Text = $"{session.Name} invited you to a party ({session.PartyCode})",
        }));
    }

    private void BroadcastParty(Party party)
    {
        foreach (int id in party.Members)
        {
            if (!_sessions.TryGetValue(id, out Session member)) continue;
            var dto = new PartyStateDto
            {
                Code = party.Code,
                IsLeader = party.LeaderId == id,
                Members = party.Members.Select(mid => _sessions.TryGetValue(mid, out Session m)
                    ? new LobbyMemberDto
                    {
                        PlayerId = (ushort)Math.Clamp(m.PlayerId, 0, 65535),
                        AccountId = m.AccountId,
                        Name = m.Name,
                        Ready = true,
                        IsHost = party.LeaderId == mid,
                        Character = m.Profile?.Loadout?.Character ?? "",
                        Bundle = m.Profile?.Loadout?.Bundle ?? "",
                        Pet = m.Profile?.Loadout?.Pet ?? "",
                        RankPoints = m.Profile?.RankPoints ?? 0,
                    }
                    : null).Where(x => x != null).ToList(),
            };
            Send(member.End, LobbyEnvelope.Make("party", dto));
        }
    }

    // ------------------------------------------------------------------
    // Custom rooms
    // ------------------------------------------------------------------

    private void CreateRoom(Session session, string modeText)
    {
        LeaveRoom(session, false);
        var mode = ParseMode(modeText);
        string code = NewCode(_rooms.Keys);
        var room = new Room
        {
            Code = code,
            Mode = mode,
            HostId = session.PlayerId,
        };
        room.Members.Add(session.PlayerId);
        _rooms[code] = room;
        session.RoomCode = code;
        BroadcastRoom(room);
    }

    private void JoinRoom(Session session, string code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (!_rooms.TryGetValue(code, out Room room))
        {
            Send(session.End, LobbyEnvelope.Make<object>("room", null, false, "Room not found"));
            return;
        }
        if (room.Members.Count >= _config.MaxPlayersPerMatch)
        {
            Send(session.End, LobbyEnvelope.Make<object>("room", null, false, "Room full"));
            return;
        }
        LeaveRoom(session, false);
        room.Members.Add(session.PlayerId);
        session.RoomCode = code;
        BroadcastRoom(room);
    }

    private void LeaveRoom(Session session, bool notify = true)
    {
        if (string.IsNullOrEmpty(session.RoomCode)) return;
        if (_rooms.TryGetValue(session.RoomCode, out Room room))
        {
            room.Members.Remove(session.PlayerId);
            if (room.HostId == session.PlayerId)
                room.HostId = room.Members.Count > 0 ? room.Members[0] : 0;
            if (room.Members.Count == 0) _rooms.Remove(room.Code);
            else BroadcastRoom(room);
        }
        session.RoomCode = "";
        if (notify) Send(session.End, LobbyEnvelope.Make<object>("room", null, true, "Left room"));
    }

    private void StartRoom(Session session)
    {
        if (string.IsNullOrEmpty(session.RoomCode) || !_rooms.TryGetValue(session.RoomCode, out Room room))
        {
            Send(session.End, LobbyEnvelope.Make<object>("room", null, false, "Not in a room"));
            return;
        }
        if (room.HostId != session.PlayerId)
        {
            Send(session.End, LobbyEnvelope.Make<object>("room", null, false, "Only the host can start"));
            return;
        }

        var members = room.Members
            .Select(id => _sessions.TryGetValue(id, out Session s) ? s : null)
            .Where(s => s != null && !s.InMatch)
            .ToList();

        if (members.Count == 0)
        {
            Send(session.End, LobbyEnvelope.Make<object>("room", null, false, "Room is empty"));
            return;
        }

        _rooms.Remove(room.Code);
        foreach (var member in members) member.RoomCode = "";
        StartMatch(members, room.Mode, true);
    }

    private void BroadcastRoom(Room room)
    {
        foreach (int id in room.Members)
        {
            if (!_sessions.TryGetValue(id, out Session member)) continue;
            var dto = new RoomStateDto
            {
                Code = room.Code,
                Mode = MatchModes.Label(room.Mode),
                HostName = _sessions.TryGetValue(room.HostId, out Session host) ? host.Name : "",
                IsHost = room.HostId == id,
                Capacity = _config.MaxPlayersPerMatch,
                Members = room.Members.Select(mid => _sessions.TryGetValue(mid, out Session m)
                    ? new LobbyMemberDto
                    {
                        PlayerId = (ushort)Math.Clamp(m.PlayerId, 0, 65535),
                        AccountId = m.AccountId,
                        Name = m.Name,
                        Ready = true,
                        IsHost = room.HostId == mid,
                        Character = m.Profile?.Loadout?.Character ?? "",
                        Bundle = m.Profile?.Loadout?.Bundle ?? "",
                        Pet = m.Profile?.Loadout?.Pet ?? "",
                        RankPoints = m.Profile?.RankPoints ?? 0,
                    }
                    : null).Where(x => x != null).ToList(),
            };
            Send(member.End, LobbyEnvelope.Make("room", dto));
        }
    }

    // ------------------------------------------------------------------
    // Matchmaking
    // ------------------------------------------------------------------

    private void StartQueue(Session session, string modeText)
    {
        if (session.InMatch) return;
        LeaveParty(session, false);
        LeaveRoom(session, false);

        MatchMode mode = ParseMode(modeText);
        StopQueue(session, false);
        session.Queued = true;
        session.QueueMode = mode;
        session.QueuedAt = _uptime;
        if (!_queues[mode].Contains(session)) _queues[mode].Add(session);
        Send(session.End, LobbyEnvelope.Make("queue", QueueStatus(mode)));
    }

    private void StopQueue(Session session, bool notify = true)
    {
        foreach (var queue in _queues.Values) queue.Remove(session);
        session.Queued = false;
        if (notify)
        {
            Send(session.End, LobbyEnvelope.Make("queue", new QueueStatusDto
            {
                Mode = MatchModes.Label(session.QueueMode),
                Queued = 0,
            }, true, "Left queue"));
        }
    }

    private void UpdateMatchmaking(float dt)
    {
        foreach (var pair in _queues)
        {
            MatchMode mode = pair.Key;
            List<Session> queue = pair.Value;
            queue.RemoveAll(s => !_sessions.ContainsKey(s.PlayerId) || s.InMatch);
            if (queue.Count == 0) continue;

            float oldest = _uptime - queue.Min(s => s.QueuedAt);
            bool full = queue.Count >= _config.MaxPlayersPerMatch;
            bool timedOut = oldest >= _config.QueueMaxWaitSeconds && queue.Count >= GameConstants.MinPlayersToStart;

            if (!full && !timedOut) continue;

            var group = queue.Take(_config.MaxPlayersPerMatch).ToList();
            foreach (var s in group) { s.Queued = false; queue.Remove(s); }
            StartMatch(group, mode, false);
        }
    }

    private QueueStatusDto QueueStatus(MatchMode mode)
    {
        var queue = _queues[mode];
        float oldest = queue.Count == 0 ? 0f : _uptime - queue.Min(s => s.QueuedAt);
        return new QueueStatusDto
        {
            Mode = MatchModes.Label(mode),
            Queued = queue.Count,
            Capacity = _config.MaxPlayersPerMatch,
            SecondsLeft = (int)MathF.Max(0f, _config.QueueMaxWaitSeconds - oldest),
        };
    }

    private void PushQueueStatus()
    {
        foreach (var session in _sessions.Values)
        {
            if (!session.Queued || session.InMatch) continue;
            Send(session.End, LobbyEnvelope.Make("queue", QueueStatus(session.QueueMode)));
        }
    }

    private void StartMatch(List<Session> players, MatchMode mode, bool customRoom)
    {
        if (players.Count == 0) return;

        int seed = _random.Next(1, int.MaxValue);
        string matchId = Guid.NewGuid().ToString("N")[..10];
        var match = new Match(matchId, mode, seed, customRoom)
        {
            SendTo = (session, data) => Send(session.End, data),
            OnFinished = m => OnMatchFinished(m),
        };

        // Team assignment: party members stay together, everyone else fills teams in join order.
        int teamSize = MatchModes.TeamSize(mode);
        byte nextTeam = 0;
        int slotInTeam = 0;
        var partyTeams = new Dictionary<string, byte>();

        foreach (var session in players)
        {
            byte team;
            if (!string.IsNullOrEmpty(session.PartyCode) && partyTeams.TryGetValue(session.PartyCode, out byte existing) && teamSize > 1)
            {
                team = existing;
                slotInTeam++;
                if (slotInTeam >= teamSize) { slotInTeam = 0; }
            }
            else
            {
                team = nextTeam;
                if (!string.IsNullOrEmpty(session.PartyCode) && teamSize > 1) partyTeams[session.PartyCode] = team;
                slotInTeam++;
                if (slotInTeam >= teamSize) { nextTeam++; slotInTeam = 0; }
            }
            match.AddPlayer(session, team);
        }

        _matches[matchId] = match;
        Log($"Match {matchId} starting: {players.Count} humans, {MatchModes.Label(mode)}{(customRoom ? " (custom room)" : "")}");

        foreach (var session in players)
        {
            var start = new MatchStartDto
            {
                MatchId = matchId,
                Mode = MatchModes.Label(mode),
                Seed = seed,
                Countdown = GameConstants.MatchStartCountdown,
                PlaneStartX = match.PlaneStart.X,
                PlaneStartZ = match.PlaneStart.Z,
                PlaneEndX = match.PlaneEnd.X,
                PlaneEndZ = match.PlaneEnd.Z,
                TeamSize = teamSize,
                Players = match.PlayerDtos(),
            };
            foreach (var dto in start.Players) dto.Self = dto.Id == session.PlayerId;
            // The roster is chunked so a 50-player match never depends on one huge datagram.
            foreach (var packet in MatchStartCodec.Encode(start, session.PlayerId)) Send(session.End, packet);
        }
    }

    private void OnMatchFinished(Match match)
    {
        _matches.Remove(match.Id);

        foreach (var player in match.Players.Values)
        {
            Session session = player.Session;
            if (session == null) continue;

            MatchResultDto result = match.BuildResult(player);
            _accounts.RecordMatch(player.AccountId, result);
            ProfileDto profile = _accounts.LoadProfile(player.AccountId);
            if (profile != null)
            {
                result.RankPoints = profile.RankPoints;
                session.Profile = profile;
            }

            var end = new MatchEndDto { Result = result, Standings = match.Standings() };
            Send(session.End, LobbyEnvelope.Make("matchend", end));
            session.Match = null;
            SendProfile(session);
        }

        Log($"Match {match.Id} finished. Winner: {(string.IsNullOrEmpty(match.WinnerName) ? "none" : match.WinnerName)}");
    }

    private void LeaveMatch(Session session, bool notify)
    {
        if (session.Match == null) return;
        Match match = session.Match;
        match.RemovePlayer(session.PlayerId);
        session.Match = null;

        if (match.Players.Count == 0)
        {
            _matches.Remove(match.Id);
        }
        else if (!match.Ended && match.Phase == MatchPhase.Live)
        {
            match.CheckWin();
        }

        if (notify) Send(session.End, LobbyEnvelope.Make<object>("lobby", null, true, "Left match"));
    }

    // ------------------------------------------------------------------
    // Chat + info
    // ------------------------------------------------------------------

    private void BroadcastChat(Session session, string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) return;
        if (text.Length > 140) text = text[..140];

        var chat = new ChatDto { From = session.Name, Text = text, Channel = "global" };
        byte[] packet = BuildLobbyPacket(Json.Serialize(LobbyEnvelope.Make("chat", chat)));

        foreach (var other in _sessions.Values) Send(other.End, packet);
    }

    private ServerInfoDto ServerInfo()
    {
        var info = new ServerInfoDto
        {
            Name = _config.Name,
            Version = _config.Version,
            Online = _sessions.Count,
            Accounts = _accounts.TotalAccounts(),
            Matches = _matches.Count,
            UptimeSeconds = (int)(DateTime.UtcNow - _startedAt).TotalSeconds,
            RegistrationOpen = _config.RegistrationOpen,
        };
        foreach (MatchMode mode in Enum.GetValues<MatchMode>())
        {
            info.Queues.Add(QueueStatus(mode));
        }
        return info;
    }

    // ------------------------------------------------------------------
    // Housekeeping
    // ------------------------------------------------------------------

    private void PruneSessions()
    {
        if (_tickCounter % GameConstants.TickRate != 0) return;
        var stale = _sessions.Values.Where(s => _uptime - s.LastSeen > GameConstants.SessionTimeoutSeconds).ToList();
        foreach (var session in stale)
        {
            Log($"{session.Name} timed out");
            LeaveMatch(session, false);
            LeaveParty(session, false);
            LeaveRoom(session, false);
            StopQueue(session, false);
            _sessions.Remove(session.PlayerId);
            _byEndPoint.Remove(session.End.ToString());
        }
    }

    private void Send(IPEndPoint to, byte[] data)
    {
        if (to == null || data == null) return;
        try { _udp.Send(data, data.Length, to); }
        catch (SocketException) { /* transient: peer unreachable */ }
        catch (ObjectDisposedException) { /* shutting down */ }
    }

    /// <summary>Wraps a lobby envelope in a ServerOp.Lobby packet and sends it.</summary>
    private void Send(IPEndPoint to, LobbyEnvelope envelope)
    {
        if (to == null || envelope == null) return;
        Send(to, BuildLobbyPacket(Json.Serialize(envelope)));
    }

    private static byte[] BuildLobbyPacket(string json)
    {
        var w = new ByteWriter(512);
        w.U8((byte)ServerOp.Lobby);
        w.String(json, 4096);
        return w.ToArray();
    }

    private void SendError(IPEndPoint to, byte code, string message)
    {
        var w = new ByteWriter(128);
        w.U8((byte)ServerOp.Error);
        w.U8(code);
        w.String(message ?? "", 120);
        Send(to, w.ToArray());
    }

    private string NewCode(IEnumerable<string> existing)
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var used = new HashSet<string>(existing);
        for (int attempt = 0; attempt < 64; attempt++)
        {
            var chars = new char[5];
            for (int i = 0; i < chars.Length; i++) chars[i] = alphabet[_random.Next(alphabet.Length)];
            string code = new string(chars);
            if (!used.Contains(code)) return code;
        }
        return Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
    }

    private static MatchMode ParseMode(string text) => (text ?? "").Trim().ToLowerInvariant() switch
    {
        "duo" => MatchMode.Duo,
        "squad" => MatchMode.Squad,
        _ => MatchMode.Solo,
    };

    private static void Log(string message) =>
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {message}");

    private sealed class Room
    {
        public string Code;
        public MatchMode Mode;
        public int HostId;
        public readonly List<int> Members = new();
    }

    private sealed class Party
    {
        public string Code;
        public int LeaderId;
        public readonly List<int> Members = new();
    }
}

public static class SessionExtensions
{
    public static bool Auth(this Session session) => session != null && session.AccountId > 0;
}
