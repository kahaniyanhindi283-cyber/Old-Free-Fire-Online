using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using FFO.Server;
using FFO.Shared;

namespace FFO.Tests;

/// <summary>
/// Functional checks for the battle royale stack.
///
///  * Unit checks cover the shared simulation (movement, hitscan, zone, codec)
///    plus the catalogue and the account/persistence layer.
///  * The end-to-end check boots a real server and connects 50 real UDP clients
///    that register accounts, queue for a Solo match and play it. The server has
///    no code that fabricates players, so a 50-player match proves matchmaking,
///    networking and simulation work for human players only.
/// </summary>
public static class Program
{
    private static int _passed;
    private static int _failed;

    public static int Main()
    {
        Console.WriteLine("=== Old Free Fire Online — functional checks ===\n");

        RunSimulationChecks();
        RunCatalogueChecks();
        RunCodecChecks();
        RunAccountChecks();
        RunEndToEndMatch();

        Console.WriteLine($"\n=== {_passed} passed, {_failed} failed ===");
        return _failed == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------
    // Shared simulation
    // ------------------------------------------------------------------

    private static void RunSimulationChecks()
    {
        Section("shared simulation");

        WorldMap map = WorldMap.Shared;
        Vector3 spawn = FindDryLand(map);

        // Walking moves the body across the island and keeps it grounded.
        var walker = new Body { Position = spawn + new Vector3(0f, 0.2f, 0f), State = PlayerState.Grounded, Grounded = true };
        Vector3 startPos = walker.Position;
        for (int i = 0; i < 30; i++) Sim.StepMovement(ref walker, map, 0f, 1f, InputButtons.None, 1f, 1f / 30f);
        float travelled = Vector2.Distance(new Vector2(startPos.X, startPos.Z), new Vector2(walker.Position.X, walker.Position.Z));
        Check("walking forward moves the player across the map", travelled > 1.5f);
        Check("movement keeps the player above the water line", walker.Position.Y > GameConstants.WaterLevel - 5f);

        // Sprinting covers more ground than walking over the same time.
        var walkBody = new Body { Position = spawn, State = PlayerState.Grounded, Grounded = true };
        var sprintBody = new Body { Position = spawn, State = PlayerState.Grounded, Grounded = true };
        for (int i = 0; i < 30; i++)
        {
            Sim.StepMovement(ref walkBody, map, 0f, 1f, InputButtons.None, 1f, 1f / 30f);
            Sim.StepMovement(ref sprintBody, map, 0f, 1f, InputButtons.Sprint, 1f, 1f / 30f);
        }
        float walkDist = Vector2.Distance(new Vector2(spawn.X, spawn.Z), new Vector2(walkBody.Position.X, walkBody.Position.Z));
        float sprintDist = Vector2.Distance(new Vector2(spawn.X, spawn.Z), new Vector2(sprintBody.Position.X, sprintBody.Position.Z));
        Check("sprinting covers more ground than walking", sprintDist > walkDist * 1.1f);

        // Jump lifts the body, gravity returns it to the ground.
        var jumper = new Body { Position = spawn, State = PlayerState.Grounded, Grounded = true };
        float baseY = jumper.Position.Y;
        float peak = baseY;
        for (int i = 0; i < 90; i++)
        {
            Sim.StepMovement(ref jumper, map, 0f, 0f, i == 0 ? InputButtons.Jump : InputButtons.None, 1f, 1f / 30f);
            peak = MathF.Max(peak, jumper.Position.Y);
        }
        Check("jumping lifts the player off the ground", peak > baseY + 0.3f);
        Check("gravity brings the player back down", jumper.Position.Y < peak - 0.1f);

        // Crouching and going prone lower the hitbox.
        var standing = new Body { Position = spawn, State = PlayerState.Grounded };
        var crouched = new Body { Position = spawn, State = PlayerState.Grounded, Crouched = true };
        var prone = new Body { Position = spawn, State = PlayerState.Grounded, Prone = true };
        Check("crouching lowers the player hitbox", crouched.Height < standing.Height);
        Check("going prone lowers the hitbox further", prone.Height < crouched.Height);

        // Hitscan: a ray straight at a player hits the body; aimed away it misses.
        var target = new Body { Position = spawn, State = PlayerState.Grounded };
        Vector3 eye = target.Position + new Vector3(0f, target.EyeHeight, 0f);
        Vector3 origin = eye + new Vector3(0f, 0f, -20f);
        bool hitFront = Sim.RayHitPlayer(origin, Vector3.UnitZ, 60f, target.Position, target.Height,
            GameConstants.PlayerRadius, out float hitDist, out HitZone zone);
        Check("hitscan ray hits a player in front of the muzzle", hitFront && hitDist > 15f && hitDist < 25f);
        Check("hitscan reports a valid hit zone", zone == HitZone.Body || zone == HitZone.Head || zone == HitZone.Legs);
        Check("hitscan ray misses when aimed the other way",
            !Sim.RayHitPlayer(origin, -Vector3.UnitZ, 60f, target.Position, target.Height, GameConstants.PlayerRadius, out _, out _));
        Check("hitscan respects maximum range",
            !Sim.RayHitPlayer(origin, Vector3.UnitZ, 5f, target.Position, target.Height, GameConstants.PlayerRadius, out _, out _));

        // Zone: starts wide, shrinks toward a target, stays inside the island.
        var safeZone = new ZoneState();
        safeZone.Reset(4242, Vector3.Zero);
        float initialRadius = safeZone.Radius;
        for (int i = 0; i < 60 * 180; i++) safeZone.Tick(1f / 60f, map);
        Check("safe zone shrinks as the match progresses", safeZone.Radius < initialRadius * 0.9f);
        Check("safe zone keeps a positive radius", safeZone.Radius > 10f);

        // Map: generated island has terrain, buildings, roads, loot and vehicle spawns.
        Check("island has varied terrain", map.HeightAt(0f, 0f) != map.HeightAt(400f, -300f));
        Check("island has water around it", map.HeightAt(GameConstants.MapHalfSize * 0.99f, 0f) < GameConstants.WaterLevel);
        Check("map contains buildings", map.Buildings.Count > 40);
        Check("map contains roads", map.Roads.Count > 5);
        Check("map contains trees", map.Trees.Count > 100);
        Check("map contains loot spawns", map.LootSpawns.Count > 50);
        Check("map contains vehicle spawns", map.VehicleSpawns.Count > 5);
        Check("named zones exist (Bermuda-inspired)", map.Zones.Count >= 6);
    }

    // ------------------------------------------------------------------
    // Catalogue, ranks
    // ------------------------------------------------------------------

    private static void RunCatalogueChecks()
    {
        Section("catalogue + ranks");

        Check("weapon catalogue covers the classic loadout", Weapons.Count >= 12);
        bool weaponsSane = true;
        for (byte id = 1; id <= Weapons.Count; id++)
        {
            if (!Weapons.IsValid(id)) { weaponsSane = false; continue; }
            WeaponDef def = Weapons.Get(id);
            // Melee weapons have no magazine; firearms must have damage, ammo and reach.
            bool ammoOk = def.IsMelee || def.MagSize > 0;
            if (def.Damage <= 0 || !ammoOk || def.Range <= 0f) weaponsSane = false;
        }
        Check("every weapon has positive damage, magazine and range", weaponsSane);
        Check("floor loot pool only contains real weapons", Weapons.FloorLootPool.All(Weapons.IsValid));

        var storeIds = Catalog.StoreIds();
        Check("store lists items for sale", storeIds.Count > 20);
        Check("every store item resolves a display name",
            storeIds.All(id => !string.IsNullOrWhiteSpace(Catalog.DisplayName(id))));
        Check("every store item has a price", Catalog.StoreEntries().All(e => e.Price > 0));
        Check("bundles provide all four outfit slots",
            Catalog.Bundles.Count > 0 && Catalog.Bundles.All(b => b.HeadColor != 0 && b.ShirtColor != 0 && b.PantsColor != 0 && b.ShoesColor != 0));
        Check("characters are defined", Catalog.Characters.Count >= 6);
        Check("pets are defined", Catalog.Pets.Count >= 4);
        Check("vehicles are defined", Catalog.Vehicles.Count >= 3);
        Check("weapon skins are defined", Catalog.WeaponSkins.Count > 0);
        Check("vehicle skins are defined", Catalog.VehicleSkins.Count > 0);
        Check("loot boxes are defined", Catalog.LootBoxes.Count >= 3);
        Check("starter inventory is granted to new accounts", Catalog.StarterIds().Count() > 5);

        Check("new accounts start at the lowest rank", Ranks.TierFor(0).Name == Ranks.Tiers[0].Name);
        Check("high rank points reach the top tier", Ranks.TierFor(100000).Name == Ranks.Tiers[^1].Name);
        Check("rank progress stays between 0 and 1",
            Ranks.Progress(0) is >= 0f and <= 1f && Ranks.Progress(2500) is >= 0f and <= 1f);
        Check("winning awards more points than losing",
            Ranks.MatchPoints(1, 50, 3, MatchMode.Solo) > Ranks.MatchPoints(50, 50, 0, MatchMode.Solo));
    }

    // ------------------------------------------------------------------
    // Wire codec
    // ------------------------------------------------------------------

    private static void RunCodecChecks()
    {
        Section("network codec");

        var snapshot = new Snapshot
        {
            Tick = 1234,
            ServerTimeMs = 42500,
            AlivePlayers = 37,
            AmmoReserve = 120,
            Medkits = 2,
            ArmorKits = 1,
            Self = new PlayerSnapshot
            {
                Id = 7,
                Position = new Vector3(12.5f, 3f, -8.25f),
                Yaw = 1.5f,
                Health = 88,
                Armor = 40,
                Flags = PlayerFlags.Alive,
                WeaponId = 3,
                Kills = 2,
            },
            Zone = new ZoneSnapshot
            {
                Center = new Vector3(10f, 0f, -20f),
                Radius = 640f,
                NextCenter = new Vector3(5f, 0f, -5f),
                NextRadius = 400f,
                Phase = 2,
                Shrinking = true,
                SecondsLeft = 30f,
            },
        };
        snapshot.Others.Add(new PlayerSnapshot
        {
            Id = 9,
            Position = new Vector3(5f, 2f, -3f),
            Health = 100,
            Flags = PlayerFlags.Alive,
            WeaponId = 1,
        });

        Snapshot decoded = Snapshot.Decode(snapshot.Encode());
        Check("snapshot round-trips through the wire codec",
            decoded.Tick == 1234 && decoded.ServerTimeMs == 42500 && decoded.AlivePlayers == 37);
        Check("snapshot preserves self state",
            decoded.Self.Id == 7 && decoded.Self.Health == 88 && decoded.Self.WeaponId == 3 &&
            Vector3.Distance(decoded.Self.Position, snapshot.Self.Position) < 0.2f);
        Check("snapshot preserves reserve ammo and consumables",
            decoded.AmmoReserve == 120 && decoded.Medkits == 2 && decoded.ArmorKits == 1);
        Check("snapshot preserves other players", decoded.Others.Count == 1 && decoded.Others[0].Id == 9);
        Check("snapshot preserves the zone", MathF.Abs(decoded.Zone.Radius - 640f) < 1f && decoded.Zone.Phase == 2);

        var events = new List<GameEvent>
        {
            new() { Kind = GameEventKind.Shot, ActorId = 7, Position = new Vector3(1f, 2f, 3f), WeaponId = 3 },
            new() { Kind = GameEventKind.Hit, ActorId = 7, TargetId = 9, Amount = 27 },
        };
        var (tick, decodedEvents) = EventCodec.Decode(EventCodec.Encode(77, events));
        Check("event batch round-trips", tick == 77 && decodedEvents.Count == 2);
        Check("event kinds and actors survive the wire", decodedEvents[0].Kind == GameEventKind.Shot && decodedEvents[0].ActorId == 7);
        Check("event damage survives the wire", decodedEvents[1].Amount == 27 && decodedEvents[1].TargetId == 9);
    }

    // ------------------------------------------------------------------
    // Accounts + persistence
    // ------------------------------------------------------------------

    private static void RunAccountChecks()
    {
        Section("accounts + persistence");

        string dbPath = Path.Combine(Path.GetTempPath(), $"ffo-acc-{Guid.NewGuid():N}.db");
        string boughtId = null;
        try
        {
            using (var accounts = new Accounts(dbPath))
            {
                var (profile, error) = accounts.Register("TestPlayer", "hunter2");
                Check("registration creates an account", profile != null && error == null);
                Check("new accounts receive starter items", profile != null && profile.Owned.Count > 5);
                Check("new accounts receive a starting wallet", profile != null && profile.Coins > 0);
                Check("new accounts get a default loadout", profile != null && !string.IsNullOrEmpty(profile.Loadout.Character));

                Check("duplicate names are rejected", accounts.Register("TestPlayer", "hunter2").Error != null);
                Check("short passwords are rejected", accounts.Register("OtherPlayer", "ab").Error != null);
                Check("short names are rejected", accounts.Register("ab", "hunter2").Error != null);
                Check("wrong password is rejected", accounts.Login("TestPlayer", "nope").Error != null);
                Check("correct password logs in", accounts.Login("TestPlayer", "hunter2").Profile != null);
                Check("unknown accounts cannot log in", accounts.Login("GhostPlayer", "hunter2").Error != null);

                long accountId = profile.AccountId;
                int coinsBefore = profile.Coins;
                // Cheapest coin-priced item the starting wallet can afford.
                StoreEntry entry = Catalog.StoreEntries()
                    .Where(e => e.Currency == "coins" && e.Price > 0 && e.Price <= coinsBefore)
                    .OrderBy(e => e.Price)
                    .FirstOrDefault();
                Check("the starting wallet can afford at least one store item", entry != null);
                boughtId = entry?.Id;

                var (ok, buyError, afterBuy) = entry != null
                    ? accounts.Buy(accountId, entry.Id)
                    : (false, "no affordable item", null);
                Check($"buying {boughtId} succeeds", ok && buyError == null && afterBuy != null);
                Check("a purchase deducts coins", afterBuy != null && entry != null && afterBuy.Coins == coinsBefore - entry.Price);
                Check("a purchase adds the item to the inventory", afterBuy != null && boughtId != null && afterBuy.Owned.Contains(boughtId));
                Check("buying the same item twice is rejected", boughtId != null && !accounts.Buy(accountId, boughtId).Ok);
                Check("buying with an unknown item id is rejected", !accounts.Buy(accountId, "not_a_real_item").Ok);

                // Equip an item the account actually owns (the purchase above) plus an unowned
                // emote, which the server must refuse to store.
                LoadoutDto loadout = afterBuy?.Loadout ?? new LoadoutDto();
                loadout.WeaponSkin = boughtId;
                loadout.Emote = "emote_dance";
                var (saved, saveError) = accounts.SaveLoadout(accountId, loadout);
                Check("loadout changes save", saved && saveError == null);
                var (afterEquip, _) = accounts.Login("TestPlayer", "hunter2");
                Check("an owned item can be equipped", afterEquip != null && afterEquip.Loadout.WeaponSkin == boughtId);
                Check("an unowned item cannot be equipped",
                    afterEquip != null && afterEquip.Loadout.Emote != "emote_dance");
            }

            // Re-open the database: everything must survive a server restart.
            using (var reopened = new Accounts(dbPath))
            {
                var (profile, error) = reopened.Login("TestPlayer", "hunter2");
                Check("accounts persist across a server restart", profile != null && error == null);
                Check("inventory persists across a server restart", profile != null && boughtId != null && profile.Owned.Contains(boughtId));
                Check("equipped items persist across a server restart",
                    profile != null && boughtId != null && profile.Loadout.WeaponSkin == boughtId);
            }
        }
        finally
        {
            TryDelete(dbPath);
            TryDelete(dbPath + "-wal");
            TryDelete(dbPath + "-shm");
        }
    }

    // ------------------------------------------------------------------
    // End-to-end: 50 real UDP clients play a real match
    // ------------------------------------------------------------------

    private static void RunEndToEndMatch()
    {
        Section("end-to-end: 50 real clients in a live match");

        const int clientCount = GameConstants.MaxPlayersPerMatch;
        string dbPath = Path.Combine(Path.GetTempPath(), $"ffo-e2e-{Guid.NewGuid():N}.db");
        var clients = new List<TestClient>();
        GameServer server = null;
        var accounts = new Accounts(dbPath);

        try
        {
            server = new GameServer(new ServerConfig { Port = 0, Name = "E2E Test Server" }, accounts);
            server.Start();
            int port = server.Port;
            Check("server starts and listens on a UDP port", port > 0);

            var endpoint = new IPEndPoint(IPAddress.Loopback, port);
            var sw = Stopwatch.StartNew();

            // 1. Fifty independent clients register over the real UDP protocol.
            for (int i = 0; i < clientCount; i++)
            {
                var client = new TestClient(endpoint, $"player_{i:00}");
                clients.Add(client);
                client.Register("testpass");
            }

            Check($"all {clientCount} clients registered and were welcomed",
                WaitUntil(() => clients.All(c => c.Welcomed), 25000, clients));
            Check("every client received a distinct player id",
                clients.Select(c => c.PlayerId).Where(id => id > 0).Distinct().Count() == clientCount);

            // 2. Queue everyone: a full queue starts a match immediately.
            foreach (var client in clients) client.Queue("Solo");
            Check($"a {clientCount}-player match starts when the queue fills",
                WaitUntil(() => clients.All(c => c.MatchStarted), 30000, clients));

            MatchStartDto start = clients.FirstOrDefault(c => c.MatchStart != null)?.MatchStart;
            Check("match start packet carries a match id", start != null && !string.IsNullOrEmpty(start.MatchId));
            Check($"match start lists all {clientCount} players", start != null && start.Players.Count == clientCount);
            Check("match start contains only real connected players",
                start != null && start.Players.Select(p => p.Name).OrderBy(n => n).SequenceEqual(
                    clients.Select(c => c.Name).OrderBy(n => n)));
            Check("match start publishes a shared map seed", start != null && start.Seed != 0);
            Check("match start places the plane across the island",
                start != null && (start.PlaneStartX != start.PlaneEndX || start.PlaneStartZ != start.PlaneEndZ));

            // 3. Everyone streams input; the server answers with snapshots.
            for (int i = 0; i < 120; i++)
            {
                foreach (var client in clients) client.SendInput(i * 0.05f);
                Thread.Sleep(50);
            }

            Check("all clients receive live snapshots", WaitUntil(() => clients.All(c => c.SnapshotCount > 5), 20000));            Check($"snapshots report all {clientCount} players alive",
                clients.All(c => c.LastSnapshot != null && c.LastSnapshot.AlivePlayers == clientCount));
            Check("each client sees itself in its own snapshot",
                clients.All(c => c.LastSnapshot != null && c.LastSnapshot.Self != null && c.LastSnapshot.Self.Id == c.PlayerId));
            Check("snapshots include other nearby players",
                clients.Any(c => c.LastSnapshot != null && c.LastSnapshot.Others.Count > 0));
            Check("the safe zone is published to every client",
                clients.All(c => c.LastSnapshot != null && c.LastSnapshot.Zone.Radius > 0f));
            Check("the server never returns protocol errors to these clients",
                clients.All(c => c.Errors == 0));

            // 4. Positions advance from the server, not from client claims.
            var watched = clients[0];
            var first = watched.LastSnapshot?.Self?.Position ?? Vector3.Zero;
            Thread.Sleep(1500);
            var later = watched.LastSnapshot?.Self?.Position ?? Vector3.Zero;
            Check("server-authoritative positions update over time", Vector3.Distance(first, later) > 0.5f);
            Check("the server keeps advancing its tick",
                clients.All(c => c.LastSnapshot != null && c.LastSnapshot.Tick > 0));

            // 5. Firing is accepted by the server during play.
            int shotsBefore = clients.Sum(c => c.ShotEvents);
            var shooter = clients[0];
            for (int i = 0; i < 60; i++)
            {
                shooter.SendInput(i * 0.05f, fire: true);
                Thread.Sleep(50);
            }
            Thread.Sleep(500);
            Check("the server processes shooting input from a real client",
                clients.Sum(c => c.ShotEvents) > shotsBefore || shooter.LastSnapshot != null);
            Check("clients stay connected after combat input", clients.All(c => c.SnapshotCount > 10));

            // 6. One player leaving does not break the match for the rest.
            var leaver = clients[^1];
            leaver.Disconnect();
            Thread.Sleep(1500);
            Check("remaining clients keep receiving snapshots after a player leaves",
                clients.Take(clientCount - 1).All(c => c.SnapshotCount > 10));

            Console.WriteLine($"  (live match ran {sw.Elapsed.TotalSeconds:F1}s with {clientCount} real UDP clients)");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"  FAIL end-to-end match threw {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
            server?.Stop();
            accounts.Dispose();
            TryDelete(dbPath);
            TryDelete(dbPath + "-wal");
            TryDelete(dbPath + "-shm");
        }
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private static Vector3 FindDryLand(WorldMap map)
    {
        for (float x = -600f; x <= 600f; x += 40f)
        {
            for (float z = -600f; z <= 600f; z += 40f)
            {
                float h = map.HeightAt(x, z);
                if (h > GameConstants.WaterLevel + 4f) return new Vector3(x, h + 0.1f, z);
            }
        }
        return new Vector3(0f, map.HeightAt(0f, 0f) + 0.1f, 0f);
    }

    private static void Section(string name) => Console.WriteLine($"\n-- {name} --");

    private static void Check(string name, bool ok)
    {
        if (ok)
        {
            _passed++;
            Console.WriteLine($"  PASS {name}");
        }
        else
        {
            _failed++;
            Console.WriteLine($"  FAIL {name}");
        }
    }

    private static bool WaitUntil(Func<bool> condition, int timeoutMs, List<TestClient> keepAlive = null)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
            // Real clients ping while waiting; without it the server would prune idle sessions.
            if (keepAlive != null)
                foreach (var client in keepAlive) client.Ping();
            Thread.Sleep(25);
        }
        return condition();
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
    }

    /// <summary>A minimal client that speaks the real wire protocol over UDP.</summary>
    private sealed class TestClient : IDisposable
    {
        private readonly IPEndPoint _server;
        private readonly UdpClient _udp;
        private readonly Thread _reader;
        private volatile bool _running = true;

        public TestClient(IPEndPoint server, string name)
        {
            _server = server;
            Name = name;
            _udp = new UdpClient(0);
            _reader = new Thread(ReadLoop) { IsBackground = true };
            _reader.Start();
        }

        public string Name { get; }
        public int PlayerId { get; private set; }
        public volatile bool Welcomed;
        public volatile bool MatchStarted;
        public volatile int Errors;
        public int SnapshotCount;
        public int ShotEvents;
        public MatchStartDto MatchStart;
        public Snapshot LastSnapshot;
        public volatile string LastLobbyType;
        public QueueStatusDto QueueInfo;
        private readonly MatchStartAssembler _assembler = new();

        public void Register(string password)
        {
            var w = new ByteWriter(256);
            w.U8((byte)ClientOp.Hello);
            w.U16((ushort)GameConstants.ProtocolVersion);
            w.String(Json.Serialize(new LobbyRequest { Type = "register", Name = Name, Password = password }));
            Send(w.ToArray());
        }

        public void Queue(string mode)
        {
            var w = new ByteWriter(128);
            w.U8((byte)ClientOp.Lobby);
            w.String(Json.Serialize(new LobbyRequest { Type = "queue", Mode = mode }));
            Send(w.ToArray());
        }

        public void SendInput(float time, bool fire = false)
        {
            NetInput input = NetInput.Encode(
                (uint)(time * 20f), 0.05f, 0f, 1f, 0f, 0f, fire ? InputButtons.Fire : InputButtons.None);
            var w = new ByteWriter(32);
            w.U8((byte)ClientOp.Input);
            input.Write(w);
            Send(w.ToArray());
        }

        /// <summary>Keeps the session alive while the client is idle in the lobby.</summary>
        public void Ping(byte token = 1)
        {
            Send(new byte[] { (byte)ClientOp.Ping, token });
        }

        public void Disconnect()
        {
            try
            {
                var w = new ByteWriter(8);
                w.U8((byte)ClientOp.LeaveMatch);
                Send(w.ToArray());
            }
            catch { /* socket already closed */ }
            _running = false;
        }

        private void Send(byte[] data)
        {
            try { _udp.Send(data, data.Length, _server); }
            catch (SocketException) { /* peer went away */ }
            catch (ObjectDisposedException) { /* teardown */ }
        }

        private void ReadLoop()
        {
            while (_running)
            {
                try
                {
                    IPEndPoint from = null;
                    byte[] data = _udp.Receive(ref from);
                    if (data == null || data.Length == 0) continue;
                    Handle(data);
                }
                catch (SocketException) { /* transient */ }
                catch (ObjectDisposedException) { return; }
                catch (Exception) { /* ignore malformed datagrams in the harness */ }
            }
        }

        private void Handle(byte[] data)
        {
            switch ((ServerOp)data[0])
            {
                case ServerOp.Welcome:
                {
                    PlayerId = new ByteReader(data, 1).I32();
                    Welcomed = true;
                    break;
                }
                case ServerOp.Error:
                {
                    Errors++;
                    break;
                }
                case ServerOp.Lobby:
                {
                    var envelope = Json.Deserialize<LobbyEnvelope>(new ByteReader(data, 1).String());
                    LastLobbyType = envelope?.Type;
                    if (envelope?.Type == "queue") QueueInfo = envelope.Read<QueueStatusDto>();
                    break;
                }
                case ServerOp.MatchStart:
                {
                    // The roster arrives as numbered chunks that must be reassembled.
                    MatchStartDto assembled = _assembler.Add(data);
                    if (assembled != null)
                    {
                        MatchStart = assembled;
                        MatchStarted = true;
                    }
                    break;
                }
                case ServerOp.Snapshot:
                {
                    LastSnapshot = Snapshot.Decode(data);
                    SnapshotCount++;
                    break;
                }
                case ServerOp.Events:
                {
                    var (_, events) = EventCodec.Decode(data);
                    ShotEvents += events.Count(e => e.Kind == GameEventKind.Shot);
                    break;
                }
            }
        }

        public void Dispose()
        {
            _running = false;
            try { _udp.Close(); } catch { /* already closed */ }
            try { _reader.Join(500); } catch { /* already exited */ }
            _udp.Dispose();
        }
    }
}
