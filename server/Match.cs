using System.Numerics;
using FFO.Shared;

namespace FFO.Server;

public enum MatchPhase : byte
{
    Countdown = 0,
    Flight = 1,
    Live = 2,
    Finished = 3,
}

/// <summary>Character + pet bonuses resolved once at match start.</summary>
public struct AbilityMods
{
    public float MoveSpeed;      // additive multiplier
    public float ReloadSpeed;    // fraction faster
    public float HealSpeed;      // fraction faster
    public float ZoneResist;     // fraction of zone damage ignored
    public float FallProtect;    // fraction of fall damage ignored
    public float RegenRate;      // extra hp per second
    public int ArmorOnLand;      // armour granted on landing
    public int ExtraAmmo;        // bonus reserve ammo
}

public sealed class GroundItem
{
    public int Id;
    public PickupKind Kind;
    public byte ItemId;
    public byte Quantity;
    public Vector3 Position;
    public bool Taken;

    public GroundItemNet ToNet() => new()
    {
        Id = Id,
        Kind = (byte)Kind,
        ItemId = ItemId,
        Quantity = Quantity,
        Position = Position,
    };
}

public sealed class VehicleState
{
    public ushort Id;
    public VehicleKind Kind;
    public string SkinId = "";
    public Vector3 Position;
    public float Yaw;
    public float Speed;
    public int Health;
    public int MaxHealth;
    public byte Seats;
    public int DriverId;
    public readonly List<int> Riders = new();
    public float MaxSpeed;
    public float Accel;
    public float TurnRate;
    public uint Color;
    public bool Destroyed;

    public VehicleSnapshot ToNet() => new()
    {
        Id = Id,
        Kind = (byte)Kind,
        Position = Position,
        Yaw = Yaw,
        Health = Q.U8Clamp(Health * 100 / Math.Max(1, MaxHealth)),
        DriverId = DriverId,
        Seats = Seats,
    };
}

public sealed class MatchPlayer
{
    public int Id;
    public Session Session;
    public long AccountId;
    public string Name = "";
    public byte TeamId;

    public Body Body = new() { State = PlayerState.InPlane, Yaw = 0f };
    public int Health = GameConstants.MaxHealth;
    public int Armor;
    public int Helmet;

    public readonly byte[] Weapons = new byte[GameConstants.MaxInventoryWeapons];
    public readonly byte[] Mag = new byte[GameConstants.MaxInventoryWeapons];
    public int ActiveSlot;
    public readonly AmmoPouch Ammo = new();

    public int Medkits = 1;
    public int ArmorKits;
    public int BackpackTier;

    public float FireCooldown;
    public float ReloadTimer;
    public int ReloadSlot = -1;
    public float HealTimer;
    public float SwapCooldown;

    public int Kills;
    public int DamageDealt;
    public float LastDamageAt = -99f;
    public int LastAttackerId;

    public float DownedTimer;
    public float DownedHealth;
    public float ReviveProgress;
    public int ReviverId;

    public ushort VehicleId;
    public bool Driving;

    public string Character = "";
    public string Bundle = "";
    public string Pet = "";
    public string WeaponSkin = "";
    public string VehicleSkin = "";
    public string Parachute = "";
    public string Backpack = "";
    public string Emote = "";
    public string ActiveEmote = "";
    public float EmoteTimer;

    public AbilityMods Mods;
    public InputButtons HeldButtons;
    public uint LastInputSeq;
    public float LastInputAt;
    public float LastMoveX;
    public float LastMoveZ;

    public bool Landed;
    public float LandedAt;
    public int Placement;
    public bool Eliminated;
    public float RegenAccum;
    public float ZoneAccum;
    public float SurvivedAtElimination;
    public readonly HashSet<int> KnownItems = new();

    public bool IsAlive => Body.State != PlayerState.Dead && Body.State != PlayerState.Spectating;
    public bool IsDowned => Body.State == PlayerState.Downed;
    public bool InPlay => IsAlive || IsDowned;
    public bool Airborne => Body.State == PlayerState.Freefall || Body.State == PlayerState.Parachute;

    public WeaponDef Weapon
    {
        get
        {
            byte id = Weapons[Math.Clamp(ActiveSlot, 0, Weapons.Length - 1)];
            return FFO.Shared.Weapons.IsValid(id) ? FFO.Shared.Weapons.Get(id) : default;
        }
    }

    public PlayerSnapshot ToSnapshot()
    {
        byte flags = 0;
        if (IsAlive) flags |= PlayerFlags.Alive;
        if (Body.Crouched) flags |= PlayerFlags.Crouched;
        if (Body.Prone) flags |= PlayerFlags.Prone;
        if ((HeldButtons & InputButtons.Sprint) != 0) flags |= PlayerFlags.Sprinting;
        if ((HeldButtons & InputButtons.Aim) != 0) flags |= PlayerFlags.Aiming;
        if (VehicleId != 0) flags |= PlayerFlags.InVehicle;
        if (ReloadTimer > 0f) flags |= PlayerFlags.Reloading;
        if (Body.State == PlayerState.Parachute) flags |= PlayerFlags.Chute;

        return new PlayerSnapshot
        {
            Id = Id,
            Team = TeamId,
            Position = Body.Position,
            Yaw = Body.Yaw,
            Pitch = Body.Pitch,
            Health = Q.U8Clamp(Health),
            Armor = Q.U8Clamp(Armor),
            State = (byte)Body.State,
            Flags = flags,
            WeaponId = Weapons[Math.Clamp(ActiveSlot, 0, Weapons.Length - 1)],
            Kills = Q.U8Clamp(Kills),
        };
    }

    public MatchPlayerDto ToDto(bool self) => new()
    {
        Id = Id,
        Name = Name,
        Team = TeamId,
        Character = Character,
        Bundle = Bundle,
        Pet = Pet,
        WeaponSkin = WeaponSkin,
        Parachute = Parachute,
        Backpack = Backpack,
        Emote = Emote,
        Self = self,
    };
}

/// <summary>
/// One authoritative battle royale match. Every human player is a connected session;
/// the server owns movement, damage, loot, vehicles and the zone.
/// </summary>
public sealed class Match
{
    public readonly string Id;
    public readonly MatchMode Mode;
    public readonly int Seed;
    public readonly WorldMap Map = WorldMap.Shared;
    public readonly Dictionary<int, MatchPlayer> Players = new();
    public readonly List<VehicleState> Vehicles = new();
    public readonly Dictionary<int, GroundItem> Items = new();
    public readonly ZoneState Zone = new();

    public MatchPhase Phase = MatchPhase.Countdown;
    public float PhaseTimer = GameConstants.MatchStartCountdown;
    public float Elapsed;
    public int TeamsAlive;
    public bool Ended;
    public bool IsCustomRoom;
    public string WinnerName = "";

    public Vector3 PlaneStart;
    public Vector3 PlaneEnd;
    public Vector3 PlanePosition;
    public float PlaneYaw;
    public float PlaneProgress;      // 0..1 along the flight path
    public bool PlaneActive;

    public Action<Session, byte[]> SendTo;
    public Action<Match> OnFinished;

    private readonly List<GameEvent> _events = new();
    private readonly List<GameEvent> _tickEvents = new();
    private readonly List<int> _eliminationOrder = new();
    private readonly Dictionary<int, byte> _teamOf = new();
    private readonly Rng _lootRng;
    private int _nextItemId = 1;
    private float _snapshotAccum;

    public Match(string id, MatchMode mode, int seed, bool customRoom)
    {
        Id = id;
        Mode = mode;
        Seed = seed;
        IsCustomRoom = customRoom;
        _lootRng = new Rng(seed ^ GameConstants.LootSeedBase);

        Map.PlanePath(seed, out PlaneStart, out PlaneEnd);
        PlanePosition = PlaneStart;
        PlaneYaw = MathF.Atan2(PlaneEnd.X - PlaneStart.X, PlaneEnd.Z - PlaneStart.Z) * 180f / MathF.PI;
        PlaneActive = true;

        Zone.Reset(seed, Vector3.Zero);
        BuildLoot();
        BuildVehicles();
    }

    // ------------------------------------------------------------------
    // Setup
    // ------------------------------------------------------------------

    public void AddPlayer(Session session, byte teamId)
    {
        var p = new MatchPlayer
        {
            Id = session.PlayerId,
            Session = session,
            AccountId = session.AccountId,
            Name = session.Name,
            TeamId = teamId,
            Body = new Body
            {
                State = PlayerState.InPlane,
                Position = PlaneStart,
                Yaw = PlaneYaw,
            },
        };

        var loadout = session.Profile?.Loadout ?? new LoadoutDto();
        p.Character = loadout.Character ?? "";
        p.Bundle = loadout.Bundle ?? "";
        p.Pet = loadout.Pet ?? "";
        p.WeaponSkin = loadout.WeaponSkin ?? "";
        p.VehicleSkin = loadout.VehicleSkin ?? "";
        p.Parachute = loadout.Parachute ?? "";
        p.Backpack = loadout.Backpack ?? "";
        p.Emote = loadout.Emote ?? "";
        p.Mods = ResolveMods(p.Character, p.Pet);
        p.Ammo.Set(AmmoType.Light, 60 + p.Mods.ExtraAmmo);
        p.Ammo.Set(AmmoType.Medium, 40 + p.Mods.ExtraAmmo);
        p.Medkits = 1;
        p.LastInputAt = Elapsed;

        Players[p.Id] = p;
        _teamOf[p.Id] = teamId;
        session.Match = this;
        RecomputeTeams();
    }

    private static AbilityMods ResolveMods(string characterId, string petId)
    {
        var mods = new AbilityMods { RegenRate = 1.2f };
        var character = Catalog.Character(characterId);
        var pet = Catalog.Pet(petId);

        void Apply(AbilityKind kind, float value)
        {
            switch (kind)
            {
                case AbilityKind.MoveSpeed: mods.MoveSpeed += value; break;
                case AbilityKind.ReloadSpeed: mods.ReloadSpeed += value; break;
                case AbilityKind.HealSpeed: mods.HealSpeed += value; break;
                case AbilityKind.ZoneResistance: mods.ZoneResist += value; break;
                case AbilityKind.FallProtection: mods.FallProtect += value; break;
                case AbilityKind.HealthRegen: mods.RegenRate += value; break;
                case AbilityKind.ArmorOnLanding: mods.ArmorOnLand += (int)MathF.Round(value); break;
                case AbilityKind.AmmoCapacity: mods.ExtraAmmo += (int)MathF.Round(value); break;
                case AbilityKind.SwapSpeed: mods.ReloadSpeed += value * 0.5f; break;
            }
        }

        if (character != null) Apply(character.Ability, character.AbilityValue);
        if (pet != null) Apply(pet.Ability, pet.AbilityValue);
        return mods;
    }

    private void BuildLoot()
    {
        for (int i = 0; i < Map.LootSpawns.Count; i++)
        {
            LootSpawn spawn = Map.LootSpawns[i];
            var rng = new Rng(Seed ^ (i * 7919) ^ GameConstants.LootSeedBase);
            float roll = rng.NextFloat();
            GroundItem item = new() { Position = spawn.Position + new Vector3(0f, 0.15f, 0f) };

            if (roll < 0.34f)
            {
                byte weaponId = Weapons.FloorLootPool[rng.Range(0, Weapons.FloorLootPool.Length)];
                item.Kind = PickupKind.Weapon;
                item.ItemId = weaponId;
                item.Quantity = (byte)Weapons.Get(weaponId).MagSize;
            }
            else if (roll < 0.60f)
            {
                item.Kind = PickupKind.Ammo;
                var types = new[] { AmmoType.Light, AmmoType.Medium, AmmoType.Heavy, AmmoType.Shell, AmmoType.Sniper };
                item.ItemId = (byte)types[rng.Range(0, types.Length)];
                item.Quantity = (byte)(GameConstants.AmmoPerPickup + rng.Range(0, 20));
            }
            else if (roll < 0.72f)
            {
                item.Kind = PickupKind.Armor;
                item.Quantity = (byte)(rng.Chance(0.35f) ? 50 : 30);
            }
            else if (roll < 0.84f)
            {
                item.Kind = PickupKind.Medkit;
                item.Quantity = 1;
            }
            else if (roll < 0.92f)
            {
                item.Kind = PickupKind.Helmet;
                item.Quantity = (byte)(rng.Chance(0.3f) ? 2 : 1);
            }
            else
            {
                item.Kind = PickupKind.Backpack;
                item.Quantity = (byte)(rng.Chance(0.35f) ? 2 : 1);
            }

            item.Id = _nextItemId++;
            Items[item.Id] = item;
        }
    }

    private void BuildVehicles()
    {
        ushort id = 1;
        for (int i = 0; i < Map.VehicleSpawns.Count; i++)
        {
            VehicleSpawn spawn = Map.VehicleSpawns[i];
            var rng = new Rng(Seed ^ (i * 104729) ^ 0x5EED);
            var def = Catalog.Vehicles[rng.Range(0, Catalog.Vehicles.Count)];
            var kind = def.Kind switch
            {
                "bike" => VehicleKind.Motorcycle,
                "truck" => VehicleKind.MonsterTruck,
                "car" => VehicleKind.Car,
                _ => VehicleKind.Jeep,
            };

            Vehicles.Add(new VehicleState
            {
                Id = id++,
                Kind = kind,
                Position = spawn.Position,
                Yaw = spawn.Yaw,
                Health = def.Health,
                MaxHealth = def.Health,
                Seats = (byte)Math.Clamp(def.Seats, 1, 6),
                MaxSpeed = def.MaxSpeed,
                Accel = def.Acceleration,
                TurnRate = def.TurnRate,
                Color = def.Color,
            });
        }
    }

    public List<MatchPlayerDto> PlayerDtos()
    {
        var list = new List<MatchPlayerDto>(Players.Count);
        foreach (var p in Players.Values) list.Add(p.ToDto(false));
        return list;
    }

    // ------------------------------------------------------------------
    // Input + actions
    // ------------------------------------------------------------------

    public void HandleInput(MatchPlayer player, NetInput input)
    {
        if (player == null || !player.InPlay) return;
        if (input.Seq <= player.LastInputSeq && player.LastInputSeq - input.Seq < 1000) return;
        player.LastInputSeq = input.Seq;
        player.LastInputAt = Elapsed;
        player.HeldButtons = input.Flags;
        player.Body.Yaw = input.YawDeg;
        player.Body.Pitch = Math.Clamp(input.PitchDeg, -85f, 85f);
        player.Body.Crouched = (input.Flags & InputButtons.Crouch) != 0 && !player.Body.Prone;
        player.Body.Prone = (input.Flags & InputButtons.Prone) != 0;
        if (player.Body.Prone) player.Body.Crouched = false;

        if ((input.Flags & InputButtons.Reload) != 0) StartReload(player);
        if ((input.Flags & InputButtons.Heal) != 0) UseMedkit(player);
        if ((input.Flags & InputButtons.Interact) != 0) Interact(player);
        if ((input.Flags & InputButtons.DeployChute) != 0) DeployChute(player);
        if ((input.Flags & InputButtons.VehicleExit) != 0) ExitVehicle(player);
        if ((input.Flags & InputButtons.Fire) != 0) TryFire(player, Geo.Direction(input.YawDeg, player.Body.Pitch));

        player.LastMoveX = input.MoveXF;
        player.LastMoveZ = input.MoveZF;
    }

    public void HandleShoot(MatchPlayer player, Vector3 direction)
    {
        if (player == null || !player.InPlay) return;
        if (direction.LengthSquared() < 0.01f) return;
        TryFire(player, Vector3.Normalize(direction));
    }

    public void HandleAction(MatchPlayer player, ActionKind action, byte arg, Vector3 aim)
    {
        if (player == null) return;
        switch (action)
        {
            case ActionKind.Reload: StartReload(player); break;
            case ActionKind.SwitchWeapon: SwitchWeapon(player, arg); break;
            case ActionKind.Pickup: Interact(player); break;
            case ActionKind.DropWeapon: DropActiveWeapon(player); break;
            case ActionKind.UseMedkit: UseMedkit(player); break;
            case ActionKind.UseArmor: UseArmorKit(player); break;
            case ActionKind.EnterVehicle: EnterVehicle(player, arg); break;
            case ActionKind.ExitVehicle: ExitVehicle(player); break;
            case ActionKind.DeployChute: DeployChute(player); break;
            case ActionKind.Emote: PlayEmote(player, arg); break;
            case ActionKind.JumpFromPlane: JumpFromPlane(player); break;
            case ActionKind.Revive: TryRevive(player); break;
        }
    }

    // ------------------------------------------------------------------
    // Tick
    // ------------------------------------------------------------------

    public void Tick(float dt)
    {
        if (Ended) return;
        Elapsed += dt;

        switch (Phase)
        {
            case MatchPhase.Countdown:
                PhaseTimer -= dt;
                foreach (var p in Players.Values)
                {
                    p.Body.Position = PlanePosition;
                    p.Body.Yaw = PlaneYaw;
                }
                if (PhaseTimer <= 0f)
                {
                    Phase = MatchPhase.Flight;
                    PhaseTimer = 0f;
                    Emit(new GameEvent { Kind = GameEventKind.ZonePhase, Text = "Jump!", Position = PlanePosition });
                }
                break;

            case MatchPhase.Flight:
                UpdatePlane(dt);
                UpdatePlayers(dt);
                if (!PlaneActive) Phase = MatchPhase.Live;
                break;

            case MatchPhase.Live:
                UpdatePlayers(dt);
                UpdateVehicles(dt);
                UpdateZone(dt);
                UpdateTimers(dt);
                CheckWin();
                break;

            case MatchPhase.Finished:
                PhaseTimer -= dt;
                if (PhaseTimer <= 0f && !Ended) Finish();
                break;
        }
    }

    private void UpdatePlane(float dt)
    {
        if (!PlaneActive) return;
        float length = Vector3.Distance(PlaneStart, PlaneEnd);
        PlaneProgress += GameConstants.PlaneSpeed * dt / MathF.Max(1f, length);
        if (PlaneProgress >= 1f)
        {
            PlaneProgress = 1f;
            PlaneActive = false;
            foreach (var p in Players.Values)
            {
                if (p.Body.State == PlayerState.InPlane) JumpFromPlane(p, true);
            }
        }
        PlanePosition = Vector3.Lerp(PlaneStart, PlaneEnd, PlaneProgress);
        PlanePosition.Y = GameConstants.PlaneAltitude;
    }

    private void UpdatePlayers(float dt)
    {
        foreach (var p in Players.Values)
        {
            if (p.Body.State == PlayerState.InPlane)
            {
                p.Body.Position = PlanePosition + new Vector3(0f, -2f, 0f);
                p.Body.Yaw = PlaneYaw;
                continue;
            }
            if (!p.InPlay) continue;

            if (p.VehicleId != 0)
            {
                var vehicle = FindVehicle(p.VehicleId);
                if (vehicle != null)
                {
                    p.Body.Position = SeatPosition(vehicle, p);
                    p.Body.Yaw = vehicle.Yaw;
                    p.Body.State = PlayerState.Grounded;
                    p.Body.Grounded = true;
                }
                continue;
            }

            bool staleInput = Elapsed - p.LastInputAt > 0.5f;
            float moveX = staleInput ? 0f : p.LastMoveX;
            float moveZ = staleInput ? 0f : p.LastMoveZ;
            InputButtons buttons = staleInput ? InputButtons.None : p.HeldButtons;

            if (p.IsDowned)
            {
                p.DownedTimer += dt;
                p.DownedHealth -= 4.5f * dt;
                if (p.DownedHealth <= 0f) Eliminate(p, FindPlayer(p.LastAttackerId));
                continue;
            }

            float speedMul = 1f + p.Mods.MoveSpeed;
            float previousY = p.Body.Position.Y;
            Sim.StepMovement(ref p.Body, Map, moveX, moveZ, buttons, speedMul, dt);

            if (p.Body.LastLandingImpact > 0f)
            {
                float impact = p.Body.LastLandingImpact;
                p.Body.LastLandingImpact = 0f;
                int dmg = (int)MathF.Round(Sim.FallDamage(impact) * (1f - p.Mods.FallProtect));
                if (dmg > 0) Damage(p, null, dmg, HitZone.Legs, Vector3.Zero, 0, false);
            }

            if (p.Body.State == PlayerState.Freefall)
            {
                float ground = Map.HeightAt(p.Body.Position.X, p.Body.Position.Z);
                if (p.Body.Position.Y - ground < GameConstants.AutoDeployHeight) DeployChute(p);
            }

            if (!p.Landed && p.Body.State == PlayerState.Grounded)
            {
                p.Landed = true;
                p.LandedAt = Elapsed;
                if (p.Mods.ArmorOnLand > 0) p.Armor = Math.Min(GameConstants.MaxArmor, p.Armor + p.Mods.ArmorOnLand);
                Emit(new GameEvent
                {
                    Kind = GameEventKind.PlayerLanded,
                    ActorId = p.Id,
                    Position = p.Body.Position,
                    Text = p.Name,
                });
            }

            if (p.Body.Position.Y < GameConstants.WaterLevel - 30f && p.InPlay)
                Damage(p, null, 100, HitZone.Body, Vector3.Zero, 0, false);

            AutoPickupAmmo(p);
            if (p.EmoteTimer > 0f)
            {
                p.EmoteTimer -= dt;
                if (p.EmoteTimer <= 0f) p.ActiveEmote = "";
            }
        }
    }

    private void UpdateVehicles(float dt)
    {
        foreach (var v in Vehicles)
        {
            if (v.Destroyed || v.DriverId == 0) continue;
            var driver = FindPlayer(v.DriverId);
            if (driver == null || driver.VehicleId != v.Id)
            {
                v.DriverId = 0;
                continue;
            }

            float throttle = Math.Clamp(driver.LastMoveZ, -1f, 1f);
            float steer = Math.Clamp(driver.LastMoveX, -1f, 1f);
            v.Speed += throttle * v.Accel * dt;
            v.Speed = Math.Clamp(v.Speed, -v.MaxSpeed * 0.35f, v.MaxSpeed);

            if (MathF.Abs(throttle) < 0.05f)
                v.Speed = Geo.Lerp(v.Speed, 0f, 1f - MathF.Exp(-1.6f * dt));

            float speedFactor = Math.Clamp(MathF.Abs(v.Speed) / MathF.Max(1f, v.MaxSpeed), 0.25f, 1f);
            v.Yaw = Geo.Wrap360(v.Yaw + steer * v.TurnRate * speedFactor * dt * MathF.Sign(v.Speed == 0f ? 1f : v.Speed));

            float rad = v.Yaw * MathF.PI / 180f;
            Vector3 forward = new(MathF.Sin(rad), 0f, -MathF.Cos(rad));
            Vector3 next = v.Position + forward * (v.Speed * dt);

            float radius = v.Kind == VehicleKind.Motorcycle ? 0.9f : 1.9f;
            Vector3 before = next;
            Map.ResolveHorizontal(ref next, radius, 1.4f);
            if (Vector3.DistanceSquared(before, next) > 0.04f && MathF.Abs(v.Speed) > 12f)
            {
                v.Health -= (int)(MathF.Abs(v.Speed) * 0.8f);
                v.Speed *= 0.35f;
            }

            next.Y = Map.HeightAt(next.X, next.Z);
            next = Geo.ClampToMap(next);
            v.Position = next;

            if (v.Health <= 0) DestroyVehicle(v);
        }
    }

    private void UpdateZone(float dt)
    {
        bool newPhase = Zone.Tick(dt, Map);
        if (newPhase)
        {
            Emit(new GameEvent
            {
                Kind = GameEventKind.ZonePhase,
                Position = Zone.Center,
                Amount = Q.U8Clamp(Zone.PhaseIndex),
                Text = "Zone shrinking",
            });
        }

        foreach (var p in Players.Values)
        {
            if (!p.InPlay) continue;
            if (!Zone.IsOutside(p.Body.Position)) continue;
            p.ZoneAccum += Zone.DamagePerSecond * (1f - p.Mods.ZoneResist) * dt;
            int whole = (int)p.ZoneAccum;
            if (whole <= 0) continue;
            p.ZoneAccum -= whole;
            Damage(p, null, whole, HitZone.Body, Vector3.Zero, 0, false);
        }
    }

    private void UpdateTimers(float dt)
    {
        foreach (var p in Players.Values)
        {
            if (p.FireCooldown > 0f) p.FireCooldown -= dt;
            if (p.SwapCooldown > 0f) p.SwapCooldown -= dt;

            if (p.ReloadTimer > 0f)
            {
                p.ReloadTimer -= dt;
                if (p.ReloadTimer <= 0f) CompleteReload(p);
            }

            if (p.HealTimer > 0f)
            {
                p.HealTimer -= dt;
                if (p.HealTimer <= 0f && p.Medkits > 0)
                {
                    p.Medkits--;
                    p.Health = Math.Min(GameConstants.MaxHealth, p.Health + 50);
                    Emit(new GameEvent { Kind = GameEventKind.Pickup, ActorId = p.Id, Position = p.Body.Position, Text = "medkit" });
                }
            }

            if (!p.InPlay) continue;
            if (p.IsDowned)
            {
                if (p.ReviveProgress > 0f)
                {
                    p.ReviveProgress += dt;
                    if (p.ReviveProgress >= GameConstants.ReviveSeconds)
                    {
                        var reviver = FindPlayer(p.ReviverId);
                        p.ReviveProgress = 0f;
                        p.DownedHealth = 0f;
                        p.Body.State = PlayerState.Grounded;
                        p.Health = 45;
                        Emit(new GameEvent
                        {
                            Kind = GameEventKind.Revived,
                            ActorId = reviver?.Id ?? 0,
                            TargetId = p.Id,
                            Position = p.Body.Position,
                            Text = p.Name,
                        });
                    }
                }
                continue;
            }

            if (p.Health < GameConstants.MaxHealth && Elapsed - p.LastDamageAt > GameConstants.HealthRegenDelay)
            {
                p.RegenAccum += (1.5f + p.Mods.RegenRate) * dt;
                int heal = (int)p.RegenAccum;
                if (heal > 0)
                {
                    p.RegenAccum -= heal;
                    p.Health = Math.Min(GameConstants.MaxHealth, p.Health + heal);
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // Combat
    // ------------------------------------------------------------------

    private void TryFire(MatchPlayer player, Vector3 direction)
    {
        if (!player.InPlay || player.IsDowned) return;
        if (player.Body.State != PlayerState.Grounded) return;
        if (player.VehicleId != 0 && !player.Driving) return;
        if (player.FireCooldown > 0f || player.ReloadTimer > 0f || player.SwapCooldown > 0f) return;

        WeaponDef weapon = player.Weapon;
        if (weapon.Id == 0) return;

        int slot = Math.Clamp(player.ActiveSlot, 0, player.Mag.Length - 1);
        if (!weapon.IsMelee)
        {
            if (player.Mag[slot] <= 0)
            {
                StartReload(player);
                return;
            }
            player.Mag[slot]--;
        }

        player.FireCooldown = weapon.SecondsBetweenShots;
        var rng = new Rng((int)(player.Id * 7919 + Elapsed * 1000f));
        Vector3 origin = player.Body.Eye;

        bool moving = MathF.Abs(player.LastMoveX) + MathF.Abs(player.LastMoveZ) > 0.1f;
        float spread = weapon.SpreadDeg + (moving ? weapon.MovingSpreadDeg : 0f);
        if ((player.HeldButtons & InputButtons.Aim) != 0) spread *= 0.55f;

        Emit(new GameEvent
        {
            Kind = GameEventKind.Shot,
            ActorId = player.Id,
            Position = origin,
            Direction = direction,
            WeaponId = weapon.Id,
        });

        int pellets = Math.Max(1, (int)weapon.Pellets);
        for (int i = 0; i < pellets; i++)
        {
            Vector3 dir = weapon.IsMelee ? direction : Sim.ApplySpread(direction, spread, ref rng);
            ResolveBullet(player, weapon, origin, dir, rng);
        }

        if (weapon.IsMelee)
        {
            // Melee swings hit every target in a short arc.
            foreach (var target in Players.Values)
            {
                if (target.Id == player.Id || !target.InPlay) continue;
                if (Vector3.Distance(target.Body.Position, player.Body.Position) > 2.6f) continue;
                Vector3 to = Vector3.Normalize(target.Body.Eye - origin + new Vector3(0.001f));
                if (Vector3.Dot(to, direction) < 0.6f) continue;
                Damage(target, player, weapon.Damage, HitZone.Body, direction, weapon.Id, true);
            }
        }
    }

    private void ResolveBullet(MatchPlayer shooter, WeaponDef weapon, Vector3 origin, Vector3 dir, Rng rng)
    {
        float maxDist = weapon.Range;
        float worldDist = Map.WorldRayDistance(origin, dir, maxDist);
        float bestDist = MathF.Min(worldDist, maxDist);
        MatchPlayer victim = null;
        HitZone zone = HitZone.Body;

        foreach (var target in Players.Values)
        {
            if (target.Id == shooter.Id || !target.InPlay) continue;
            float dist = Vector3.Distance(origin, target.Body.Position);
            if (dist > bestDist + 3f) continue;

            if (Sim.RayHitPlayer(origin, dir, bestDist, target.Body.Position, target.Body.Height,
                    GameConstants.PlayerRadius, out float hitDist, out HitZone hitZone) && hitDist < bestDist)
            {
                bestDist = hitDist;
                victim = target;
                zone = hitZone;
            }
        }

        VehicleState vehicle = null;
        foreach (var v in Vehicles)
        {
            if (v.Destroyed) continue;
            Vector3 center = v.Position + new Vector3(0f, 0.9f, 0f);
            if (Sim.RaySphere(origin, dir, center, 1.7f, out float t) && t < bestDist)
            {
                bestDist = t;
                vehicle = v;
                victim = null;
            }
        }

        Vector3 hitPoint = origin + dir * bestDist;
        if (victim != null)
        {
            float baseDamage = weapon.DamageAtDistance(bestDist) * weapon.ZoneMultiplier(zone);
            if (zone == HitZone.Head && victim.Helmet > 0)
                baseDamage *= victim.Helmet >= 2 ? 0.6f : 0.75f;
            Damage(victim, shooter, baseDamage, zone, dir, weapon.Id, true);
            Emit(new GameEvent
            {
                Kind = GameEventKind.Hit,
                ActorId = shooter.Id,
                TargetId = victim.Id,
                Position = hitPoint,
                Direction = dir,
                WeaponId = weapon.Id,
                Amount = Q.U8Clamp((int)MathF.Round(baseDamage)),
            });
        }
        else if (vehicle != null)
        {
            vehicle.Health -= (int)MathF.Round(weapon.DamageAtDistance(bestDist) * 0.8f);
            if (vehicle.Health <= 0) DestroyVehicle(vehicle);
            Emit(new GameEvent
            {
                Kind = GameEventKind.Hit,
                ActorId = shooter.Id,
                Position = hitPoint,
                Direction = dir,
                WeaponId = weapon.Id,
            });
        }
        else if (bestDist < maxDist)
        {
            Emit(new GameEvent
            {
                Kind = GameEventKind.Hit,
                ActorId = shooter.Id,
                Position = hitPoint,
                Direction = dir,
                WeaponId = weapon.Id,
            });
        }
    }

    private void Damage(MatchPlayer target, MatchPlayer attacker, float amount, HitZone zone,
        Vector3 direction, byte weaponId, bool fromPlayer)
    {
        if (target == null || !target.InPlay || amount <= 0f) return;

        float remaining = amount;
        if (zone != HitZone.Legs)
        {
            int armor = target.Armor;
            remaining = Sim.ApplyArmor(ref armor, remaining);
            target.Armor = armor;
        }

        target.Health -= (int)MathF.Max(1f, MathF.Round(remaining));
        target.LastDamageAt = Elapsed;
        if (attacker != null)
        {
            target.LastAttackerId = attacker.Id;
            attacker.DamageDealt += (int)MathF.Round(amount);
        }

        if (target.Health > 0) return;

        if (attacker != null && attacker != target)
        {
            if (TeamSize > 1 && HasLivingTeammate(target) && !target.IsDowned)
            {
                target.Body.State = PlayerState.Downed;
                target.DownedHealth = 100f;
                target.DownedTimer = 0f;
                target.Health = 0;
                target.ReviveProgress = 0f;
                Emit(new GameEvent
                {
                    Kind = GameEventKind.Downed,
                    ActorId = attacker.Id,
                    TargetId = target.Id,
                    Position = target.Body.Position,
                    Text = target.Name,
                });
                return;
            }
        }

        Eliminate(target, attacker);
    }

    private void Eliminate(MatchPlayer target, MatchPlayer killer)
    {
        if (target.Eliminated) return;
        target.Eliminated = true;
        target.Health = 0;
        target.Body.State = PlayerState.Dead;
        target.SurvivedAtElimination = Elapsed;

        if (target.VehicleId != 0) ExitVehicle(target, true);
        DropAllWeapons(target);

        if (killer != null && killer.Id != target.Id && killer.TeamId != target.TeamId) killer.Kills++;

        _eliminationOrder.Add(target.Id);
        RecomputeTeams();
        target.Placement = TeamsAlive + 1;

        Emit(new GameEvent
        {
            Kind = GameEventKind.Kill,
            ActorId = killer?.Id ?? 0,
            TargetId = target.Id,
            Position = target.Body.Position,
            WeaponId = killer?.Weapons[killer.ActiveSlot] ?? (byte)0,
            Text = target.Name,
        });
    }

    public void CheckWin()
    {
        if (Ended) return;
        RecomputeTeams();
        if (TeamsAlive <= 1 && Phase == MatchPhase.Live)
        {
            Phase = MatchPhase.Finished;
            PhaseTimer = GameConstants.PostMatchSeconds;
            foreach (var p in Players.Values)
            {
                if (p.InPlay)
                {
                    p.Placement = 1;
                    WinnerName = p.Name;
                }
            }
        }
    }

    private void RecomputeTeams()
    {
        var alive = new HashSet<byte>();
        foreach (var p in Players.Values)
            if (p.InPlay) alive.Add(p.TeamId);
        TeamsAlive = alive.Count;
    }

    private bool HasLivingTeammate(MatchPlayer player)
    {
        foreach (var other in Players.Values)
        {
            if (other.Id == player.Id) continue;
            if (other.TeamId != player.TeamId) continue;
            if (other.IsAlive && !other.Eliminated) return true;
        }
        return false;
    }

    private int TeamSize => MatchModes.TeamSize(Mode);

    // ------------------------------------------------------------------
    // Inventory actions
    // ------------------------------------------------------------------

    private void StartReload(MatchPlayer player)
    {
        if (!player.InPlay || player.IsDowned) return;
        WeaponDef weapon = player.Weapon;
        if (weapon.Id == 0 || weapon.IsMelee) return;
        if (player.ReloadTimer > 0f) return;

        int slot = Math.Clamp(player.ActiveSlot, 0, player.Mag.Length - 1);
        if (player.Mag[slot] >= weapon.MagSize) return;
        if (player.Ammo.Get(weapon.Ammo) <= 0) return;

        player.ReloadTimer = weapon.ReloadSeconds * (1f - Math.Clamp(player.Mods.ReloadSpeed, 0f, 0.6f));
        player.ReloadSlot = slot;
    }

    private void CompleteReload(MatchPlayer player)
    {
        int slot = player.ReloadSlot;
        player.ReloadSlot = -1;
        if (slot < 0 || slot >= player.Weapons.Length) return;
        byte id = player.Weapons[slot];
        if (!Weapons.IsValid(id)) return;

        WeaponDef weapon = Weapons.Get(id);
        int need = weapon.MagSize - player.Mag[slot];
        if (need <= 0) return;
        int have = player.Ammo.Get(weapon.Ammo);
        int take = Math.Min(need, have);
        player.Mag[slot] += (byte)take;
        player.Ammo.TryConsume(weapon.Ammo, take);
    }

    private void SwitchWeapon(MatchPlayer player, byte slot)
    {
        if (!player.InPlay) return;
        if (slot >= player.Weapons.Length) return;
        if (player.Weapons[slot] == 0 || slot == player.ActiveSlot) return;
        player.ActiveSlot = slot;
        player.ReloadTimer = 0f;
        player.ReloadSlot = -1;
        player.SwapCooldown = 0.35f * (1f - Math.Clamp(player.Mods.ReloadSpeed, 0f, 0.5f));
    }

    private void DropActiveWeapon(MatchPlayer player)
    {
        int slot = Math.Clamp(player.ActiveSlot, 0, player.Weapons.Length - 1);
        byte id = player.Weapons[slot];
        if (id == 0) return;

        SpawnItem(new GroundItem
        {
            Kind = PickupKind.Weapon,
            ItemId = id,
            Quantity = player.Mag[slot],
            Position = player.Body.Position + new Vector3(0f, 0.2f, 0f),
        });
        player.Weapons[slot] = 0;
        player.Mag[slot] = 0;
    }

    private void DropAllWeapons(MatchPlayer player)
    {
        for (int i = 0; i < player.Weapons.Length; i++)
        {
            if (player.Weapons[i] == 0) continue;
            SpawnItem(new GroundItem
            {
                Kind = PickupKind.Weapon,
                ItemId = player.Weapons[i],
                Quantity = player.Mag[i],
                Position = player.Body.Position + new Vector3(0.4f, 0.2f, 0.4f),
            });
            player.Weapons[i] = 0;
            player.Mag[i] = 0;
        }
    }

    private void UseMedkit(MatchPlayer player)
    {
        if (!player.InPlay || player.IsDowned) return;
        if (player.Medkits <= 0 || player.Health >= GameConstants.MaxHealth) return;
        if (player.HealTimer > 0f) return;
        player.HealTimer = 3.5f * (1f - Math.Clamp(player.Mods.HealSpeed, 0f, 0.6f));
    }

    private void UseArmorKit(MatchPlayer player)
    {
        if (!player.InPlay || player.IsDowned) return;
        if (player.ArmorKits <= 0 || player.Armor >= GameConstants.MaxArmor) return;
        player.ArmorKits--;
        player.Armor = Math.Min(GameConstants.MaxArmor, player.Armor + 50);
    }

    private void Interact(MatchPlayer player)
    {
        if (!player.InPlay || player.IsDowned) return;

        // Revive a downed team-mate first.
        foreach (var mate in Players.Values)
        {
            if (mate.Id == player.Id || mate.TeamId != player.TeamId || !mate.IsDowned) continue;
            if (Vector3.Distance(mate.Body.Position, player.Body.Position) > 3f) continue;
            mate.ReviverId = player.Id;
            if (mate.ReviveProgress <= 0f) mate.ReviveProgress = 0.01f;
            return;
        }

        GroundItem nearest = null;
        float bestDist = 3f;
        foreach (var item in Items.Values)
        {
            if (item.Taken) continue;
            float dist = Vector3.Distance(item.Position, player.Body.Position);
            if (dist < bestDist)
            {
                bestDist = dist;
                nearest = item;
            }
        }
        if (nearest != null) Pickup(player, nearest);
    }

    private void AutoPickupAmmo(MatchPlayer player)
    {
        foreach (var item in Items.Values)
        {
            if (item.Taken || item.Kind != PickupKind.Ammo) continue;
            if (Vector3.Distance(item.Position, player.Body.Position) > 1.9f) continue;
            player.Ammo.Add((AmmoType)item.ItemId, item.Quantity);
            item.Taken = true;
            Emit(new GameEvent { Kind = GameEventKind.Pickup, ActorId = player.Id, Position = item.Position, Text = "ammo" });
        }
    }

    private void Pickup(MatchPlayer player, GroundItem item)
    {
        if (item.Taken) return;

        switch (item.Kind)
        {
            case PickupKind.Weapon:
            {
                int slot = -1;
                for (int i = 0; i < player.Weapons.Length; i++)
                {
                    if (player.Weapons[i] == 0) { slot = i; break; }
                }
                if (slot < 0) slot = player.ActiveSlot;
                if (player.Weapons[slot] != 0) DropActiveWeapon(player);
                player.Weapons[slot] = item.ItemId;
                player.Mag[slot] = item.Quantity;
                if (Weapons.IsValid(item.ItemId))
                {
                    var def = Weapons.Get(item.ItemId);
                    if (player.Ammo.Get(def.Ammo) == 0) player.Ammo.Add(def.Ammo, def.ReserveStart);
                }
                player.ActiveSlot = slot;
                player.ReloadTimer = 0f;
                break;
            }
            case PickupKind.Ammo:
                player.Ammo.Add((AmmoType)item.ItemId, item.Quantity);
                break;
            case PickupKind.Armor:
                player.Armor = Math.Min(GameConstants.MaxArmor, player.Armor + item.Quantity);
                player.ArmorKits = Math.Min(3, player.ArmorKits + 1);
                break;
            case PickupKind.Medkit:
                player.Medkits = Math.Min(5, player.Medkits + item.Quantity);
                break;
            case PickupKind.Helmet:
                player.Helmet = Math.Max(player.Helmet, item.Quantity);
                break;
            case PickupKind.Backpack:
                player.BackpackTier = Math.Max(player.BackpackTier, item.Quantity);
                break;
        }

        item.Taken = true;
        Emit(new GameEvent
        {
            Kind = GameEventKind.Pickup,
            ActorId = player.Id,
            Position = item.Position,
            Text = item.Kind.ToString().ToLowerInvariant(),
        });
    }

    private void SpawnItem(GroundItem item)
    {
        item.Id = _nextItemId++;
        Items[item.Id] = item;
    }

    // ------------------------------------------------------------------
    // Vehicles, parachute, emotes
    // ------------------------------------------------------------------

    public void JumpFromPlane(MatchPlayer player, bool automatic = false)
    {
        if (player == null || player.Body.State != PlayerState.InPlane) return;
        player.Body.State = PlayerState.Freefall;
        player.Body.Position = PlanePosition + new Vector3(0f, -2f, 0f);
        float rad = PlaneYaw * MathF.PI / 180f;
        player.Body.Velocity = new Vector3(MathF.Sin(rad) * 8f, -2f, -MathF.Cos(rad) * 8f);
        player.Body.Grounded = false;
        if (automatic) DeployChute(player);
    }

    private void DeployChute(MatchPlayer player)
    {
        if (player.Body.State != PlayerState.Freefall) return;
        float ground = Map.HeightAt(player.Body.Position.X, player.Body.Position.Z);
        if (player.Body.Position.Y - ground < 3f) return;
        player.Body.State = PlayerState.Parachute;
    }

    private void EnterVehicle(MatchPlayer player, byte requestedIndex)
    {
        if (!player.InPlay || player.IsDowned || player.VehicleId != 0) return;

        VehicleState best = null;
        float bestDist = GameConstants.VehicleInteractRange;
        foreach (var v in Vehicles)
        {
            if (v.Destroyed || v.Riders.Count >= v.Seats) continue;
            float dist = Vector3.Distance(v.Position, player.Body.Position);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = v;
            }
        }

        if (best == null) return;
        best.Riders.Add(player.Id);
        player.VehicleId = best.Id;
        player.Driving = best.DriverId == 0;
        if (player.Driving) best.DriverId = player.Id;
        player.Body.State = PlayerState.Grounded;

        Emit(new GameEvent
        {
            Kind = GameEventKind.VehicleEnter,
            ActorId = player.Id,
            Position = best.Position,
            Amount = Q.U8Clamp(best.Id),
        });
    }

    private void ExitVehicle(MatchPlayer player, bool forced = false)
    {
        if (player.VehicleId == 0) return;
        var vehicle = FindVehicle(player.VehicleId);
        if (vehicle != null)
        {
            vehicle.Riders.Remove(player.Id);
            if (vehicle.DriverId == player.Id)
            {
                vehicle.DriverId = vehicle.Riders.Count > 0 ? vehicle.Riders[0] : 0;
                vehicle.Speed = 0f;
            }
            player.Body.Position = vehicle.Position + new Vector3(1.8f, 0.4f, 1.8f);
            player.Body.Position.Y = Map.HeightAt(player.Body.Position.X, player.Body.Position.Z);
        }

        player.VehicleId = 0;
        player.Driving = false;
        player.Body.State = forced ? PlayerState.Dead : PlayerState.Grounded;
        player.Body.Grounded = true;

        Emit(new GameEvent
        {
            Kind = GameEventKind.VehicleExit,
            ActorId = player.Id,
            Position = player.Body.Position,
        });
    }

    private void DestroyVehicle(VehicleState vehicle)
    {
        if (vehicle.Destroyed) return;
        vehicle.Destroyed = true;
        vehicle.Health = 0;

        foreach (int riderId in vehicle.Riders.ToArray())
        {
            var rider = FindPlayer(riderId);
            if (rider == null) continue;
            ExitVehicle(rider, true);
            Damage(rider, null, 45, HitZone.Body, Vector3.Zero, 0, false);
        }
        vehicle.Riders.Clear();
        vehicle.DriverId = 0;

        Emit(new GameEvent
        {
            Kind = GameEventKind.VehicleDestroyed,
            Position = vehicle.Position,
            Amount = Q.U8Clamp(vehicle.Id),
        });
    }

    private void PlayEmote(MatchPlayer player, byte index)
    {
        if (player == null) return;
        string id = player.Emote;
        if (string.IsNullOrEmpty(id)) return;
        player.ActiveEmote = id;
        player.EmoteTimer = 4f;
        Emit(new GameEvent
        {
            Kind = GameEventKind.Emote,
            ActorId = player.Id,
            Position = player.Body.Position,
            Text = id,
        });
    }

    private void TryRevive(MatchPlayer player) => Interact(player);

    private Vector3 SeatPosition(VehicleState vehicle, MatchPlayer player)
    {
        int index = Math.Max(0, vehicle.Riders.IndexOf(player.Id));
        float side = index % 2 == 0 ? 0.7f : -0.7f;
        float back = 0.6f * (index / 2);
        float rad = vehicle.Yaw * MathF.PI / 180f;
        Vector3 right = new(MathF.Cos(rad), 0f, MathF.Sin(rad));
        Vector3 forward = new(MathF.Sin(rad), 0f, -MathF.Cos(rad));
        Vector3 pos = vehicle.Position + right * side - forward * back;
        pos.Y = vehicle.Position.Y + 0.9f;
        return pos;
    }

    private VehicleState FindVehicle(ushort id)
    {
        foreach (var v in Vehicles) if (v.Id == id) return v;
        return null;
    }

    public MatchPlayer FindPlayer(int id) => Players.TryGetValue(id, out var p) ? p : null;

    // ------------------------------------------------------------------
    // Networking
    // ------------------------------------------------------------------

    public void BroadcastSnapshot(float dt)
    {
        _snapshotAccum += dt;
        float interval = 1f / GameConstants.SnapshotRate;
        if (_snapshotAccum < interval) return;
        _snapshotAccum = 0f;

        if (_tickEvents.Count > 0)
        {
            byte[] eventPacket = EventCodec.Encode((uint)Elapsed, _tickEvents);
            foreach (var p in Players.Values) SendTo?.Invoke(p.Session, eventPacket);
            _tickEvents.Clear();
        }

        foreach (var viewer in Players.Values)
        {
            if (viewer.Session == null) continue;
            SendTo?.Invoke(viewer.Session, BuildSnapshot(viewer).Encode());
        }
    }

    public Snapshot BuildSnapshot(MatchPlayer viewer)
    {
        var snap = new Snapshot
        {
            Tick = (uint)(Elapsed * GameConstants.TickRate),
            ServerTimeMs = (uint)(Elapsed * 1000f),
            Self = viewer.ToSnapshot(),
            AlivePlayers = Q.U8Clamp(Players.Values.Count(p => p.InPlay)),
            TeamAlive = Q.U8Clamp(Players.Values.Count(p => p.TeamId == viewer.TeamId && p.InPlay)),
            AmmoReserve = (ushort)Math.Clamp(viewer.Ammo.Get(viewer.Weapon.Ammo), 0, 65535),
            Medkits = Q.U8Clamp(viewer.Medkits),
            ArmorKits = Q.U8Clamp(viewer.ArmorKits),
        };

        snap.Zone.Center = Zone.Center;
        snap.Zone.Radius = Zone.Radius;
        snap.Zone.NextCenter = Zone.Shrinking ? Zone.TargetCenter : Zone.Center;
        snap.Zone.NextRadius = Zone.Shrinking ? Zone.TargetRadius : Zone.Radius;
        snap.Zone.Phase = Q.U8Clamp(Zone.PhaseIndex);
        snap.Zone.Shrinking = Zone.Shrinking;
        snap.Zone.SecondsLeft = Zone.SecondsUntilNextShrink();

        snap.Plane.Position = PlanePosition;
        snap.Plane.Yaw = PlaneYaw;
        snap.Plane.Active = PlaneActive && Phase == MatchPhase.Flight;
        snap.Plane.CanJump = Phase == MatchPhase.Flight;

        foreach (var other in Players.Values)
        {
            if (other.Id == viewer.Id) continue;
            if (!other.InPlay) continue;
            bool teammate = other.TeamId == viewer.TeamId;
            if (!teammate && Vector3.Distance(other.Body.Position, viewer.Body.Position) > 260f) continue;
            if (snap.Others.Count >= 63) break;
            snap.Others.Add(other.ToSnapshot());
        }

        foreach (var v in Vehicles)
        {
            if (v.Destroyed) continue;
            if (Vector3.Distance(v.Position, viewer.Body.Position) > 300f) continue;
            if (snap.Vehicles.Count >= 31) break;
            snap.Vehicles.Add(v.ToNet());
        }

        // Interest-managed loot delta so late joiners and fast movers stay correct.
        var visible = new HashSet<int>();
        foreach (var item in Items.Values)
        {
            if (item.Taken) continue;
            if (Vector3.Distance(item.Position, viewer.Body.Position) > 80f) continue;
            visible.Add(item.Id);
            if (!viewer.KnownItems.Contains(item.Id) && snap.NewItems.Count < 15)
                snap.NewItems.Add(item.ToNet());
        }

        foreach (int known in viewer.KnownItems)
        {
            if (visible.Contains(known)) continue;
            if (snap.RemovedItems.Count >= 20) break;
            snap.RemovedItems.Add(known);
        }

        viewer.KnownItems.Clear();
        foreach (int id in visible) viewer.KnownItems.Add(id);

        return snap;
    }

    private void Emit(GameEvent evt)
    {
        _events.Add(evt);
        _tickEvents.Add(evt);
        if (_tickEvents.Count > 60) _tickEvents.RemoveRange(0, 20);
    }

    // ------------------------------------------------------------------
    // Results
    // ------------------------------------------------------------------

    private void Finish()
    {
        if (Ended) return;
        Ended = true;

        RecomputeTeams();
        foreach (var p in Players.Values)
        {
            if (p.Placement <= 0)
                p.Placement = p.InPlay ? 1 : TeamsAlive + 1;
        }

        var winner = Players.Values.FirstOrDefault(p => p.Placement == 1);
        WinnerName = winner?.Name ?? "";

        OnFinished?.Invoke(this);
    }

    public MatchResultDto BuildResult(MatchPlayer player)
    {
        int placement = player.Placement > 0 ? player.Placement : Players.Count;
        int total = Players.Count;
        int points = Ranks.MatchPoints(placement, total, player.Kills, Mode);
        int coins = 25 + player.Kills * 20 + Math.Max(0, (total - placement)) * 3;

        return new MatchResultDto
        {
            MatchId = Id,
            Mode = MatchModes.Label(Mode),
            Placement = placement,
            TotalPlayers = total,
            Kills = player.Kills,
            Damage = player.DamageDealt,
            PointsDelta = points,
            CoinsEarned = coins,
            WinnerName = WinnerName,
            Victory = placement == 1,
            SurvivedSeconds = (int)(player.SurvivedAtElimination > 0 ? player.SurvivedAtElimination : Elapsed),
        };
    }

    public List<LobbyMemberDto> Standings()
    {
        var list = new List<LobbyMemberDto>();
        foreach (var p in Players.Values.OrderBy(p => p.Placement <= 0 ? 99 : p.Placement).ThenByDescending(p => p.Kills))
        {
            list.Add(new LobbyMemberDto
            {
                PlayerId = (ushort)Math.Clamp(p.Id, 0, 65535),
                AccountId = p.AccountId,
                Name = p.Name,
                TeamId = p.TeamId,
                Ready = p.InPlay,
                Character = p.Character,
                Bundle = p.Bundle,
                Pet = p.Pet,
            });
        }
        return list;
    }

    public void RemovePlayer(int playerId)
    {
        var p = FindPlayer(playerId);
        if (p == null) return;
        if (p.InPlay) Eliminate(p, null);
        Players.Remove(playerId);
        if (p.Session != null) p.Session.Match = null;
    }
}
