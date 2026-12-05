# Architecture

## Topology

```
              ┌──────────────────────────────────────────────┐
   Android ──▶│  Godot 4.4 C# client (game/)                 │
   Windows ──▶│  LobbyUI · MatchView · Hud · TouchControls   │
              └───────────────┬──────────────────────────────┘
                              │  UDP 27015 (binary codec, shared/Net.cs)
              ┌───────────────▼──────────────────────────────┐
              │  Authoritative server (server/)              │
              │  GameServer · Matchmaking · Rooms · Match    │
              │  Vehicles · Accounts (SQLite players.db)     │
              └───────────────┬──────────────────────────────┘
                              │  referenced by both sides
                    ┌─────────▼──────────┐
                    │  shared/           │
                    │  constants, DTOs,  │
                    │  weapons, map,     │
                    │  sim, zone, ranks  │
                    └────────────────────┘
```

`shared/` is the contract. The server and the client link the same assembly, so movement speeds,
weapon stats, the island layout and the packet layout cannot diverge.

## Authoritative simulation

* The server runs a fixed **20 Hz** tick (`GameConstants.TickRate`) and broadcasts snapshots at
  **10 Hz** (`SnapshotRate`).
* Clients never decide their own position, damage, loot or zone state. They send an input packet
  (movement axes, yaw/pitch, button bits, action requests) and render what the server returns.
* The client interpolates remote players between snapshots (`game/scripts/Avatar.cs`) and drives the
  camera locally for responsiveness; the server clamps speed, validates actions and resolves hits.
* **No bot code exists.** A match contains exactly the human sessions that queued, so `AlivePlayers`
  in a snapshot equals the number of connected humans still alive.

## Server modules

| File | Responsibility |
| --- | --- |
| `server/Program.cs` | entry point, data directory, SQLite bootstrap, graceful shutdown |
| `server/ServerConfig.cs` | environment-driven configuration (port, capacity, data dir) |
| `server/GameServer.cs` | UDP socket loop, session table, handshake, opcode dispatch, lobby operations |
| `server/Accounts.cs` | registration/login, profiles, currency, inventory, loadout, match history (SQLite) |
| `server/Matchmaking.cs` | Solo/Duo/Squad queues, fill window, team assembly, match allocation |
| `server/Rooms.cs` | custom rooms: create, join by code, ready, host start, leave |
| `server/Match.cs` | per-match simulation: players, shooting, damage, knock-down/revive, loot, zone, scoring |
| `server/Vehicles.cs` | vehicle spawning and driving authority |

## Match lifecycle

1. **Queue** — client sends a `LobbyRequest` with the mode; server assigns a team slot.
2. **Match start** — when 50 humans are present (or the 60 s fill window expires with ≥ 2 players),
   the server emits one `MatchStartDto` to every participant: match id, shared map seed, plane path,
   player roster and team assignments.
3. **Plane** — the aircraft crosses the island at `PlaneAltitude`; players jump when they choose.
4. **Freefall → parachute** — auto-deploy near `AutoDeployHeight`, canopy control until landing.
5. **Ground game** — movement, looting, vehicles, weapons, knock-downs, revives, zone damage.
6. **Zone** — phases shrink on a fixed schedule published in every snapshot (`shared/Zone.cs`).
7. **Result** — last team standing; the server writes match history, rank points and currency.

## Wire protocol

* **Transport:** UDP, one datagram per message, hard cap `MaxPacketSize = 1400` bytes.
* **Handshake:** client sends `Hello` with `GameConstants.ProtocolVersion`; mismatched versions are
  rejected before a session exists. A session token identifies the player afterwards.
* **Framing:** one opcode byte (`ClientOp` / `ServerOp`) followed by a payload written by
  `ByteWriter` and read by `ByteReader` (`shared/Net.cs`). Integers are little-endian and sized
  explicitly, so packets are compact enough for mobile data.
* **Control payloads** (login, lobby, rooms, store, collection) are UTF-8 JSON inside a binary
  envelope (`LobbyEnvelope`), because they are infrequent and need to evolve freely.
* **Real-time payloads** (input, snapshots, game events) are pure binary: quantised positions,
  angles and flags, a delta list of new/removed ground items, and a bounded vehicle/player list.
* **Liveness:** the client pings; the server drops sessions silent for `SessionTimeoutMs` (10 s) and
  notifies the remaining players so the HUD removes them.

## Client modules

| File | Responsibility |
| --- | --- |
| `game/scripts/Boot.cs` | entry scene, 3D lobby stage, match hand-off, network pump |
| `game/scripts/LobbyUI.cs` | login/register, queue, characters, bundles, store, collection, friends, party, rooms, chat, results |
| `game/scripts/MatchView.cs` | island build, camera, input sampling, avatars, vehicles, zone ring, plane |
| `game/scripts/WorldBuilder.cs` | procedural low-poly terrain, buildings, roads, bridges, trees, loot props |
| `game/scripts/Avatar.cs` | blocky 2018-style characters, animation, pet follow, nameplates |
| `game/scripts/Hud.cs` | health/armour, ammo, inventory, zone timer, kill feed, minimap, scoreboard |
| `game/scripts/TouchControls.cs` | joystick and action buttons for phones/tablets |
| `game/scripts/Net.cs` | `GameClient`: socket, codec, event dispatch to the UI |
| `game/scripts/Conv.cs` | shared↔Godot vector/colour conversion helpers |

The client is renderer-light on purpose: mobile renderer, no MSAA, 1024 shadow map, ETC2/ASTC
textures, and every mesh generated in code (no imported art pipeline required).

## Persistence

`players.db` (SQLite, created on first run in `FFO_DATA_DIR` or `./data`):

* **accounts** — username, credential hash, created timestamp
* **profiles** — currency, rank points, matches/wins/kills, selected character/pet/vehicle
* **inventory** — owned characters, bundles, weapon skins, vehicles, pets, emotes
* **loadout** — equipped character, outfit parts, weapon skins, backpack, parachute
* **friends / history** — friend graph and per-match results

## Extending the game

* New weapon → add a `WeaponDef` in `shared/Weapons.cs` (both sides pick it up automatically).
* New character / bundle / pet / vehicle → add the catalog entry in `shared/Catalog.cs` and the
  matching palette in `Avatar.cs` / `WorldBuilder.cs`.
* New map features → extend `shared/WorldMap.cs`; the client rebuilds from the same seed.
* New packet → add an opcode to `shared/Net.cs`, then handle it in `server/GameServer.cs` and
  `game/scripts/Net.cs`.
