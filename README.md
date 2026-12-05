# Old Free Fire Online

An original, fan-inspired 2018-style battle royale built from scratch in **C# (.NET 8)** with a
**Godot 4.4** client and a dedicated **authoritative UDP server**. Real human players only — the
server has no bot code at all, and a match only starts with real connected clients.

> This is an independent fan project. It is **not** affiliated with, endorsed by or containing
> assets from Garena Free Fire. All models, textures, catalogs, characters and code in this
> repository are original and procedurally generated.

---

## What is implemented

| Requirement | Where it lives |
| --- | --- |
| 50 real players per match, no bots | `server/Matchmaking.cs`, `server/Match.cs` (capacity = `MaxPlayersPerMatch = 50`) |
| Real-time multiplayer | `shared/Net.cs` binary codec over UDP, 20 Hz simulation, 10 Hz snapshots |
| Online matchmaking (Solo / Duo / Squad) | `server/Matchmaking.cs` queues, `QueueFillSeconds` fill window, `MinPlayersToStart` |
| Custom rooms | `server/Rooms.cs` + `LobbyRequest` room ops (`room_create`, `room_join`, `room_start`, …) |
| Accounts + persistence | `server/Accounts.cs` (SQLite `players.db`), `shared/Dtos.cs` |
| Rank system | `shared/Ranks.cs` (Bronze → Heroic, points, progress) |
| Character system | `shared/Catalog.cs` characters, abilities, selection in `LobbyUI` |
| Bundle / outfit collection | `shared/Catalog.cs` bundles with rarity, price, head/shirt/pants/shoes, preview |
| Weapon system | `shared/Weapons.cs` AR / SMG / shotgun / sniper / pistol / melee, recoil, reload, ammo |
| Weapon, character, bundle, pet, vehicle skins | catalogs in `shared/Catalog.cs`, equip via `LoadoutDto` |
| Vehicles | `server/Vehicles.cs` + `shared/Sim.cs` driving physics, health, passengers, `VehicleKind` |
| Pets | `shared/Catalog.cs` pets with abilities + follow behaviour in `game/scripts/Avatar.cs` |
| Bermuda-inspired map | `shared/WorldMap.cs` deterministic island (zones, buildings, roads, bridges, trees, loot, vehicle spawns) |
| Airplane drop + parachute | `shared/Sim.cs` plane path, freefall, `ParachuteDeployHeight`, canopy rendering |
| Safe zone / shrinking zone | `shared/Zone.cs` phase schedule, published in every snapshot |
| Shooting, damage, knock-down, revive | `server/Match.cs`, `shared/Sim.cs`, hit-scan + projectile events |
| Loot, medkits, armour | `shared/WorldMap.cs` loot spawns, `GroundItemNet`, `AmmoReserve`/`Medkits`/`ArmorKits` |
| 3D character lobby | `game/scripts/Boot.cs` (rotating stage, character/vehicle/pet display) |
| Friends, party invites, chat | `server/GameServer.cs` lobby ops, `FriendDto`, `LobbyMemberDto` |
| PC + mobile controls | `game/scripts/MatchView.cs` (WASD/mouse), `game/scripts/TouchControls.cs` (joystick + buttons) |
| Low-end mobile graphics | `game/project.godot` (mobile renderer, no MSAA, ETC2/ASTC, 1024 shadow map) |
| Original assets | every mesh is generated in code (`game/scripts/WorldBuilder.cs`, `Avatar.cs`) |

---

## Repository layout

```
shared/     protocol codec, DTOs, constants, weapons, catalogs, ranks, map, sim, zone
server/     authoritative UDP server: sessions, matchmaking, rooms, matches, vehicles, SQLite accounts
game/       Godot 4.4 C# client: lobby UI, 3D world builder, avatars, HUD, touch controls
tests/      headless integration suite (89 checks, incl. a 50-client live UDP match)
docs/       architecture and build guides
```

`shared/` is compiled into **both** the server and the client, so movement, weapons, the map and the
protocol can never drift apart.

---

## Quick start

Want to play rather than build? See **[docs/HOW_TO_PLAY.md](docs/HOW_TO_PLAY.md)** — download the CI
artifacts, start the server, and you are in the lobby in about three minutes.

### 1. Dedicated server

```bash
dotnet run --project server/Server.csproj
```

```
Listening on UDP 0.0.0.0:27015
Accounts database: .../data/players.db
Match capacity: 50 humans (no bots)
```

* Listens on UDP **27015** (override with `FFO_PORT`).
* Accounts/stats persist in SQLite; set `FFO_DATA_DIR` to choose where `players.db` lives.
* Open UDP 27015 on your firewall / port-forward it so players outside your LAN can join.

### 2. Client (Godot 4.4 with .NET)

```bash
# open the project in the Godot 4.4 .NET editor and press F5
godot --path game            # or: Godot_v4.4-stable_mono --path game
```

In the login screen enter the server host (`127.0.0.1` for local play) and port, then
**Register** a username (3–16 chars) and password (6+ chars). Registration, login, inventory,
currency, rank and match history are all stored server-side.

### 3. Play with 50 humans

Everyone logs in, picks Solo/Duo/Squad, and presses **Play**. When 50 players are queued the match
starts immediately; otherwise the queue fills for up to 60 s and then starts with everyone present
(minimum 2). All clients receive the same match id, map seed, plane path and zone schedule.

---

## Controls

**PC**

| Action | Key |
| --- | --- |
| Move | `W A S D` |
| Look / aim | mouse (click to capture, `Esc` releases) |
| Fire / aim down sights | left click / right click |
| Jump (and leave plane, open parachute) | `Space` |
| Sprint | `Shift` |
| Crouch / prone | `Ctrl` / `Z` |
| Reload | `R` |
| Pick up loot / interact | `F` |
| Use medkit / armour plate | `H` |
| Enter / exit vehicle | `E` / `Q` |
| Weapon slots | `1` `2` `3` |
| Map / scoreboard | `Tab` |

**Mobile** — left virtual joystick for movement, right-side drag to look, and dedicated fire, jump,
crouch, prone, reload, heal, interact, parachute, sprint and vehicle-exit buttons. Touch layout is
scaled from the viewport in `TouchControls.cs`, so it works on phones and tablets.

---

## Verification

```bash
dotnet build server/Server.csproj
dotnet build game/FreeFireOnline.csproj      # client scripts compile against Godot 4.4
dotnet run  --project tests/Tests.csproj     # 89 checks
```

The suite boots a real server on a loopback UDP port, registers and logs in 50 distinct accounts and
drives a full match: match start packet, all 50 players alive, per-client self visibility, snapshot
flow, zone publication, server-authoritative movement, combat input and disconnect handling.

Status: server, shared library and client scripts compile and the integration suite passes on Linux.
The Godot client cannot be launched in this sandbox (no Godot binary here), so runtime gameplay is
unverified. Package builds are automated instead: `.github/workflows/build.yml` exports the Windows
executable and the Android APK as CI artifacts on every push, and `./scripts/export.sh all` does the
same locally with an installed Godot 4.4 .NET editor — see `docs/BUILD.md`.

---

## Documentation

* [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — server/client design and the wire protocol
* [`docs/BUILD.md`](docs/BUILD.md) — Android APK and Windows PC builds, CI artifacts, export presets, hosting

## License / originality

Original source code and procedurally generated art. Fan-inspired homage only; no Garena assets,
names, logos or data are used.
