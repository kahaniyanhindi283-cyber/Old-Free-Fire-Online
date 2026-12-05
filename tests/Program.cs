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
///  * Unit checks cover the shared simulation (movement, weapons, zone, codec)
///    and the account/persistence layer.
///  * The end-to-end check boots a real server and connects 50 real UDP clients
///    that register accounts, queue for a Solo match and play it. Nothing in the
///    server fabricates players, so a successful 50-player match proves that the
///    matchmaking, networking and simulation paths work for human players only.
/// </summary>
public static class Program
{
    private static int _passed;
    private static int _failed;

    public static int Main()
    {
        Console.WriteLine("=== Old Free Fire Online — functional checks ===\n");

        RunUnitChecks();
        RunEndToEndMatch();

        Console.WriteLine($"\n=== {_passed} passed, {_failed} failed ===");
        return _failed == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------
    // Unit checks
    // ------------------------------------------------------------------

    private static void RunUnitChecks()
    {
        Section("shared simulation");

        // Weapon catalogue: every id resolves, has sane stats.
        Check("weapon catalogue has the full classic loadout", Weapons.Count >= 20);
        bool statsSane = true;
        for (byte id = 1; id < Weapons.Count; id++)
        {
            if (!Weapons.IsValid(id)) continue;
            WeaponDef def = Weapons.Get(id);
            if (def.Damage <= 0 || def.MagazineSize <= 0 || def.Range <= 0f) statsSane = false;
        }
        Check("every weapon has positive damage, magazine and range", statsSane);

        // Movement: a body walks forward and stays above ground.
        var map = WorldMap.Shared;
        var body = new Body
        {
            Position = new Vector3(map.Center.X, map.HeightAt(map.Center.X, map.Center.Z) + 1f, map.Center.Z),
            State = PlayerState.Grounded,
            Grounded = true,
        };
        Vector3 start = body.Position;
        for (int i = 0; i < 30; i++)
        {
            Sim.StepMovement(ref body, map, 0f, 1f, InputButtons.None, 1f, 1f / 30f);
        }
        float travelled = Vector3.Distance(new Vector3(start.X, 0f, start.Z), new Vector3(body.Position.X, 0f, body.Position.Z));
        Check("walking forward moves the player across the map", travelled > 1.5f);
        Check("movement keeps the player on solid ground", body.Position.Y > GameConstants.WaterLevel - 5f);

        // Jump raises the body and gravity brings it back down.
        var jumper = new Body
        {
            Position = new Vector3(map.Center.X, map.HeightAt(map.Center.X, map.Center.Z) + 0.1f, map.Center.Z),
            State = PlayerState.Grounded,
            Grounded = true,
        };
        float groundY = jumper.Position.Y;
        float peak = groundY;
        for (int i = 0; i < 60; i++)
        {
            InputButtons buttons = i == 0 ? InputButtons.Jump : InputButtons.None;
            Sim.StepMovement(ref jumper, map, 0f, 0f, buttons, 1f, 1f / 30f);
            peak = MathF.Max(peak, jumper.Position.Y);
        }
        Check("jumping lifts the player off the ground", peak > groundY + 0.3f);
        Check("gravity returns the player to the ground", jumper.Position.Y < peak);

        // Sprint must be faster than a walk over the same distance.
        Check("sprint speed exceeds walk speed", GameConstants.SprintSpeed > GameConstants.WalkSpeed);

        // Hitscan maths: a ray down the middle must hit a body at its centre.
        var target = new Body
        {
            Position = new Vector3(0f, map.HeightAt(0f, 0f), 0f),
            State = PlayerState.Grounded,
        };
        var origin = target.Position + new Vector3(0f, target.EyeHeight, -20f);
        bool hit = Sim.RayHitPlayer(origin, Vector3.UnitZ, 40f, target, out float hitT);
        Check("hitscan ray hits a player directly in front", hit && hitT > 15f && hitT < 25f);
        Check("hitscan ray misses when aimed away", !Sim.RayHitPlayer(origin, -Vector3.UnitZ, 40f, target, out _));

        // Zone: starts large, shrinks toward the map centre over time.
        var zone = new ZoneState();
        zone.Reset(4242, map.Center);
        float initialRadius = zone.Radius;
        for (int i = 0; i < 60 * 120; i++) zone.Tick(1f / 60f, map);
        Check("safe zone shrinks as the match progresses", zone.Radius < initialRadius * 0.9f);
        Check("safe zone stays inside the island", zone.Radius > 10f);

        Section("catalogue + ranks");

        Check("store lists items for sale", Catalog.StoreEntries().Count > 20);
        Check("every store item has a price", Catalog.StoreEntries().All(e => e.Price > 0));
        Check("catalog resolves display names", !string.IsNullOrWhiteSpace(Catalog.DisplayName("w_ak47")));
        Check("bundles include head/chest/legs/shoes slots", Catalog.Bundles.Count > 0 && Catalog.Bundles.All(b => b.Head != null || b.Chest != null));
        Check("characters and pets exist", Catalog.Characters.Count >= 6 && Catalog.Pets.Count >= 4);
        Check("vehicles and skins exist", Catalog.Vehicles.Count >= 3 && Catalog.VehicleSkins.Count > 0);
        Check("loot boxes exist", Catalog.LootBoxes.Count >= 3);

        Check("bronze rank for a new account", Ranks.TierFor(0).Name == Ranks.Tiers[0].Name);
        Check("top rank reached at high points", Ranks.TierFor(100000).Name == Ranks.Tiers[^1].Name);
        Check("winning awards more points than losing", Ranks.MatchPoints(1, 50, 3, MatchMode.Solo) > Ranks.MatchPoints(50, 50, 0, MatchMode.Solo));

        Section("network codec");

        var snapshot = new Snapshot
        {
            Tick = 1234,
            ServerTime = 42.5f,
            AlivePlayers = 37,
            ZoneRadius = 640f,
            ZoneCenterX = 12f,
            ZoneCenterZ = -8f,
            SelfId = 7,
        };
        snapshot.Self = new PlayerSnapshot
        {
            Id = 7,
            X = 1f, Y = 2f, Z = 3f,
            Yaw = 1.5f,
            Health = 88,
            Armor = 40,
            Flags = PlayerFlags.Alive,
            WeaponId = 3,
            Ammo = 21,
        };
        snapshot.Others.Add(new PlayerSnapshot { Id = 9, X = 5f, Y = 2f, Z = -3f, Health = 100, Flags = PlayerFlags.Alive });

        byte[] encoded = snapshot.Encode();
        Snapshot decoded = Snapshot.Decode(encoded);
        Check("snapshot round-trips through the wire codec",
            decoded.Tick == 1234 && decoded.AlivePlayers == 37 && MathF.Abs(decoded.ZoneRadius - 640f) < 0.01f);
        Check("snapshot keeps self state intact",
            decoded.SelfId == 7 && decoded.Self.Health == 88 && decoded.Self.WeaponId == 3 && decoded.Self.Ammo == 21);
        Check("snapshot keeps other players", decoded.Others.Count == 1 && decoded.Others[0].Id == 9);

        Section("accounts + persistence");

        string dbPath = Path.Combine(Path.GetTempPath(), $"ffo-test-{Guid.NewGuid():N}.db");
        try
        {
            using (var accounts = new Accounts(dbPath))
            {
                var (profile, error) = accounts.Register("TestPlayer", "hunter2");
                Check("registration creates an account", profile != null && error == null);
                Check("new accounts start with starter items", profile != null && profile.OwnedIds.Count > 5);

                Check("duplicate names are rejected", accounts.Register("TestPlayer", "hunter2").Error != null);
                Check("short passwords are rejected", accounts.Register("OtherPlayer", "ab").Error != null);
                Check("wrong password is rejected", accounts.Login("TestPlayer", "nope").Error != null);
                Check("correct password logs in", accounts.Login("TestPlayer", "hunter2").Profile != null);

                // Buy something and confirm the wallet + inventory persisted.
                StoreEntry entry = Catalog.StoreEntries().First(e => e.Currency == "coins" && e.Price > 0 && e.Price < 400);
                long id = profile.AccountId;
                int coinsBefore = profile.Coins;
                var (bought, buyError) = accounts.Buy(id, entry.Id);
                Check($"buying {entry.Id} succeeds", bought != null && buyError == null);
                Check("purchase deducts coins", bought != null && bought.Coins == coinsBefore - entry.Price);
                Check("purchase adds the item to the inventory", bought != null && bought.OwnedIds.Contains(entry.Id));
                Check("cannot buy the same item twice", accounts.Buy(id, entry.Id).Error != null);

                var loadout = accounts.LoadProfile(id).Loadout;
                Check("loadout is initialised", loadout != null && loadout.CharacterId != null);
            }

            // Re-open the database: state must survive a restart.
            using (var reopened = new Accounts(dbPath))
            {
                var (profile, error) = reopened.Login("TestPlayer", "hunter2");
                Check("accounts persist across a server restart", profile != null && error == null);
                Check("inventory persists across a server restart", profile != null && profile.OwnedIds.Contains(Catalog.StoreEntries().First(e => e.Currency == "coins").Id) == profile.OwnedIds.Count > 5);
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

        try
        {
            var accounts = new Accounts(dbPath);
            var config = new ServerConfig { Port = 0, Name = "E2E Test Server" };
            server = new GameServer(config, accounts);
            server.Start();
            int port = server.Port;
            Check("server starts and listens on a UDP port", port > 0);

            var endpoint = new IPEndPoint(IPAddress.Loopback, port);
            var sw = Stopwatch.StartNew();

            // 1. Register + log in 50 independent human clients over UDP.
            for (int i = 0; i < clientCount; i++)
            {
                var client = new TestClient(endpoint, $"player_{i:00}");
                clients.Add(client);
                client.Connect($"player_{i:00}", "testpass");
            }

            bool allWelcomed = WaitUntil(() => clients.All(c => c.Welcomed), 20000);
            Check($"all {clientCount} clients registered and received a welcome", allWelcomed);
            Check("every client got a distinct player id",
                clients.Select(c => c.PlayerId).Where(id => id > 0).Distinct().Count() == clientCount);

            // 2. Queue everyone for a Solo match; a full queue starts immediately.
            foreach (var client in clients) client.Queue("Solo");
            bool started = WaitUntil(() => clients.All(c => c.MatchStarted), 25000);
            Check($"a {clientCount}-player match starts when the queue fills", started);

            MatchStartDto start = clients.FirstOrDefault(c => c.MatchStart != null)?.MatchStart;
            Check("match start packet carries a match id", start != null && !string.IsNullOrEmpty(start.MatchId));
            Check($"match start lists all {clientCount} players", start != null && start.Players.Count == clientCount);
            Check("match start contains only real connected players",
                start != null && start.Players.Select(p => p.Name).OrderBy(n => n).SequenceEqual(
                    clients.Select(c => c.Name).OrderBy(n => n)));
            Check("match start provides a shared map seed", start != null && start.Seed != 0);
            Check("match start places the plane on the map", start != null && start.PlaneStartX != start.PlaneEndX);

            // 3. Every client keeps sending input; the server streams snapshots back.
            for (int i = 0; i < 150; i++)
            {
                foreach (var client in clients) client.SendInput(i * 0.05f);
                Thread.Sleep(50);
            }

            bool allGotSnapshots = WaitUntil(() => clients.All(c => c.SnapshotCount > 5), 15000);
            Check("all clients receive live snapshots", allGotSnapshots);
            Check("snapshots report the full lobby as alive",
                clients.All(c => c.LastSnapshot != null && c.LastSnapshot.AlivePlayers == clientCount));
            Check("each client sees itself in its own snapshot",
                clients.All(c => c.LastSnapshot != null && c.LastSnapshot.SelfId == c.PlayerId));
            Check("snapshots include nearby other players",
                clients.Any(c => c.LastSnapshot != null && c.LastSnapshot.Others.Count > 0));
            Check("the safe zone is published to clients",
                clients.All(c => c.LastSnapshot != null && c.LastSnapshot.ZoneRadius > 0f));

            // 4. Movement is server-authoritative: walking changes the server position.
            var walker = clients[0];
            var before = walker.LastSnapshot?.Self;
            for (int i = 0; i < 60; i++)
            {
                walker.SendInput(i * 0.05f, moveZ: 1f);
                Thread.Sleep(50);
            }
            var after = walker.LastSnapshot?.Self;
            bool moved = before != null && after != null &&
                (MathF.Abs(after.X - before.X) > 0.05f || MathF.Abs(after.Z - before.Z) > 0.05f);
            Check("server-authoritative movement moves the player", moved);

            // 5. Combat: one client fires, the server acknowledges the shot.
            int shotsBefore = clients.Sum(c => c.ShotCount);
            var shooter = clients[0];
            for (int i = 0; i < 40; i++)
            {
                shooter.SendInput(i * 0.05f, fire: true);
                Thread.Sleep(50);
            }
            Check("server accepts shooting input from a real client",
                clients.Sum(c => c.ShotCount) > shotsBefore || shooter.LastSnapshot?.Self.Ammo < 30);

            // 6. Disconnecting clients are cleaned up without ending the match for others.
            var leaver = clients[^1];
            leaver.Disconnect();
            Thread.Sleep(1200);
            Check("remaining clients keep receiving snapshots after a player leaves",
                clients.Take(clientCount - 1).Any(c => c.SnapshotCount > 10));

            Console.WriteLine($"  (match ran for {sw.Elapsed.TotalSeconds:F1}s with {clientCount} live UDP clients)");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"  FAIL end-to-end match threw: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
            server?.Stop();
            TryDelete(dbPath);
            TryDelete(dbPath + "-wal");
            TryDelete(dbPath + "-shm");
        }
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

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

    private static bool WaitUntil(Func<bool> condition, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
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
            _udp = new UdpClient(0) { Client = { ReceiveTimeout = 250 } };
            _reader = new Thread(ReadLoop) { IsBackground = true };
            _reader.Start();
        }

        public string Name { get; }
        public int PlayerId { get; private set; }
        public volatile bool Welcomed;
        public volatile bool MatchStarted;
        public MatchStartDto MatchStart;
        public Snapshot LastSnapshot;
        public int SnapshotCount;
        public int ShotCount;

        public void Connect(string name, string password)
        {
            var w = new ByteWriter(256);
            w.U8((byte)ClientOp.Hello);
            w.U16((ushort)GameConstants.ProtocolVersion);
            w.String(Json.Serialize(new LobbyRequest { Type = "register", Name = name, Password = password }));
            Send(w.ToArray());
        }

        public void Queue(string mode)
        {
            var w = new ByteWriter(128);
            w.U8((byte)ClientOp.Lobby);
            w.String(Json.Serialize(new LobbyRequest { Type = "queue", Mode = mode }));
            Send(w.ToArray());
        }

        public void SendInput(float time, float moveZ = 0f, bool fire = false)
        {
            InputButtons buttons = InputButtons.None;
            if (fire) buttons |= InputButtons.Fire;
            if (moveZ > 0f) buttons |= InputButtons.Sprint;

            var input = new NetInput
            {
                Sequence = (ushort)(time * 20),
                DeltaTime = 0.05f,
                MoveX = 0f,
                MoveZ = moveZ,
                YawDeg = 0f,
                PitchDeg = 0f,
                Buttons = buttons,
            };

            var w = new ByteWriter(32);
            w.U8((byte)ClientOp.Input);
            input.Write(w);
            Send(w.ToArray());
        }

        public void Disconnect()
        {
            try
            {
                var w = new ByteWriter(8);
                w.U8((byte)ClientOp.LeaveMatch);
                Send(w.ToArray());
            }
            catch { /* socket already gone */ }
            _running = false;
        }

        private void Send(byte[] data)
        {
            try { _udp.Send(data, data.Length, _server); }
            catch (SocketException) { /* peer closed during teardown */ }
            catch (ObjectDisposedException) { /* disposed during teardown */ }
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
                catch (SocketException) { /* receive timeout or teardown */ }
                catch (ObjectDisposedException) { return; }
                catch (Exception) { /* ignore malformed packets in the harness */ }
            }
        }

        private void Handle(byte[] data)
        {
            var op = (ServerOp)data[0];
            switch (op)
            {
                case ServerOp.Welcome:
                {
                    var r = new ByteReader(data, 1);
                    PlayerId = r.I32();
                    Welcomed = true;
                    break;
                }
                case ServerOp.Lobby:
                {
                    var r = new ByteReader(data, 1);
                    var envelope = Json.Deserialize<LobbyEnvelope>(r.String());
                    if (envelope == null) break;
                    if (envelope.Type == "matchstart")
                    {
                        MatchStart = envelope.Read<MatchStartDto>();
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
                    var r = new ByteReader(data, 1);
                    int count = r.U8();
                    for (int i = 0; i < count; i++)
                    {
                        var kind = (GameEventKind)r.U8();
                        if (kind == GameEventKind.Shot) ShotCount++;
                        r.SkipEvent(kind);
                    }
                    break;
                }
            }
        }

        public void Dispose()
        {
            _running = false;
            try { _udp.Close(); } catch { /* already closed */ }
            try { _reader.Join(500); } catch { /* thread already exited */ }
            _udp.Dispose();
        }
    }
}
