using System.Numerics;

namespace FFO.Shared;

public enum ZoneKind
{
    Town = 0,
    Village = 1,
    Industrial = 2,
    Military = 3,
    Coast = 4,
    Rural = 5,
    Landmark = 6,
}

public enum BuildingKind
{
    House = 0,
    Shop = 1,
    Warehouse = 2,
    Tower = 3,
    Shack = 4,
    Barn = 5,
    Hangar = 6,
    Ruin = 7,
}

/// <summary>A named landmark area on the island (used for the map, HUD and loot density).</summary>
public sealed class Zone
{
    public int Id;
    public string Name = "";
    public Vector3 Center;
    public float Radius;
    public ZoneKind Kind;
}

public sealed class Building
{
    public int Id;
    public BuildingKind Kind;
    public Vector3 Center;      // floor centre
    public float Width;
    public float Depth;
    public float Height;
    public uint WallColor;
    public uint RoofColor;
    public Vector3 Door;
    public List<Aabb> Solids = new();
}

public sealed class Tree
{
    public Vector3 Position;    // base of trunk
    public float Scale;
    public uint Color;
}

public sealed class Road
{
    public Vector3 A;
    public Vector3 B;
    public float Width;
}

public struct LootSpawn
{
    public Vector3 Position;
    public bool Indoor;
}

public struct VehicleSpawn
{
    public Vector3 Position;
    public float Yaw;
    public VehicleKind Kind;
}

/// <summary>
/// The single Bermuda-inspired island. Generated deterministically from a fixed seed so the
/// dedicated server and every client agree on geometry, collision and loot positions.
/// All landmark names and layouts are original to this project.
/// </summary>
public sealed class WorldMap
{
    public const int IslandSeed = 20180;
    private const float PeakX = -330f;
    private const float PeakZ = -250f;

    // Lazily created so the palette/geometry static fields below are initialised first.
    private static WorldMap _shared;
    public static WorldMap Shared => _shared ??= new WorldMap();

    public readonly List<Zone> Zones = new();
    public readonly List<Building> Buildings = new();
    public readonly List<Tree> Trees = new();
    public readonly List<Road> Roads = new();
    public readonly List<LootSpawn> LootSpawns = new();
    public readonly List<VehicleSpawn> VehicleSpawns = new();

    private readonly List<Aabb> _solids = new();
    private readonly Dictionary<long, List<int>> _grid = new();
    private const float CellSize = 64f;

    private WorldMap()
    {
        BuildZones();
        BuildRoads();
        BuildBuildings();
        BuildBridges();
        BuildProps();
        BuildTrees();
        BuildLootSpawns();
        BuildVehicleSpawns();
    }

    // ------------------------------------------------------------------
    // Terrain
    // ------------------------------------------------------------------

    /// <summary>Island height in metres. Water level is 0.</summary>
    public float HeightAt(float x, float z)
    {
        float nx = x / GameConstants.MapHalfSize;
        float nz = z / GameConstants.MapHalfSize;
        float d = MathF.Sqrt(nx * nx + nz * nz);
        float land = Geo.SmoothStep(1.02f, 0.68f, d);

        float hills = ValueNoise.Fbm(x * 0.0021f + 11.3f, z * 0.0021f - 4.7f, IslandSeed, 4);
        float detail = ValueNoise.Fbm(x * 0.013f, z * 0.013f, IslandSeed + 91, 2);
        float baseH = 3.5f + hills * 46f + detail * 3.2f;

        float dx = x - PeakX;
        float dz = z - PeakZ;
        float peak = MathF.Exp(-(dx * dx + dz * dz) / (2f * 240f * 240f)) * 92f;

        float h = (baseH + peak) * land;
        h -= (1f - land) * 30f;
        return h;
    }

    public bool IsUnderwater(Vector3 p) => HeightAt(p.X, p.Z) < GameConstants.WaterLevel - 0.4f;

    /// <summary>Highest walkable surface at (x,z) that is not above <paramref name="maxY"/>.</summary>
    public float GroundHeightAt(float x, float z, float maxY, float radius)
    {
        float best = HeightAt(x, z);
        float reach = radius + 0.15f;
        ForEachSolidNear(x, z, reach, s =>
        {
            if (s.Max.Y > maxY) return;
            if (x < s.Min.X - reach || x > s.Max.X + reach) return;
            if (z < s.Min.Z - reach || z > s.Max.Z + reach) return;
            if (s.Max.Y > best) best = s.Max.Y;
        });
        return best;
    }

    /// <summary>Pushes a vertical capsule out of walls it cannot step over.</summary>
    public void ResolveHorizontal(ref Vector3 pos, float radius, float bodyHeight)
    {
        float feet = pos.Y;
        Vector3 p = pos;
        ForEachSolidNear(p.X, p.Z, radius + 1f, s =>
        {
            if (s.Max.Y <= feet + GameConstants.MaxStepHeight) return;   // low enough to step onto
            if (s.Min.Y >= feet + bodyHeight) return;                     // above the head
            float cx = Math.Clamp(p.X, s.Min.X, s.Max.X);
            float cz = Math.Clamp(p.Z, s.Min.Z, s.Max.Z);
            float dx = p.X - cx;
            float dz = p.Z - cz;
            float dist2 = dx * dx + dz * dz;
            if (dist2 >= radius * radius) return;
            if (dist2 > 1e-5f)
            {
                float dist = MathF.Sqrt(dist2);
                float push = radius - dist;
                p.X += dx / dist * push;
                p.Z += dz / dist * push;
            }
            else
            {
                // Centre inside the box: push out along the shallowest axis.
                float left = p.X - s.Min.X;
                float right = s.Max.X - p.X;
                float back = p.Z - s.Min.Z;
                float front = s.Max.Z - p.Z;
                float min = MathF.Min(MathF.Min(left, right), MathF.Min(back, front));
                if (min == left) p.X = s.Min.X - radius;
                else if (min == right) p.X = s.Max.X + radius;
                else if (min == back) p.Z = s.Min.Z - radius;
                else p.Z = s.Max.Z + radius;
            }
        });
        pos = p;
    }

    /// <summary>True when the straight segment is clear of terrain and buildings.</summary>
    public bool SegmentClear(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float length = delta.Length();
        if (length < 0.01f) return true;
        Vector3 dir = delta / length;

        const float step = 2f;
        for (float t = step; t < length; t += step)
        {
            Vector3 p = from + dir * t;
            if (p.Y < HeightAt(p.X, p.Z) + 0.15f) return false;
        }

        bool blocked = false;
        float midX = (from.X + to.X) * 0.5f;
        float midZ = (from.Z + to.Z) * 0.5f;
        float span = length * 0.5f + 4f;
        ForEachSolidNear(midX, midZ, span, s =>
        {
            if (blocked) return;
            float d = s.RayDistance(from, dir, length);
            if (d >= 0f) blocked = true;
        });
        return !blocked;
    }

    /// <summary>Distance to the first world obstruction along a ray, or -1.</summary>
    public float WorldRayDistance(Vector3 origin, Vector3 dir, float maxDist)
    {
        float best = -1f;
        float midX = origin.X + dir.X * maxDist * 0.5f;
        float midZ = origin.Z + dir.Z * maxDist * 0.5f;
        ForEachSolidNear(midX, midZ, maxDist * 0.5f + 4f, s =>
        {
            float d = s.RayDistance(origin, dir, maxDist);
            if (d >= 0f && (best < 0f || d < best)) best = d;
        });

        // Terrain: march until the ray dips below the surface.
        const float step = 2.5f;
        for (float t = step; t < maxDist; t += step)
        {
            Vector3 p = origin + dir * t;
            if (p.Y < HeightAt(p.X, p.Z))
            {
                if (best < 0f || t < best) best = t;
                break;
            }
        }
        return best;
    }

    private void AddSolid(Aabb box)
    {
        int index = _solids.Count;
        _solids.Add(box);
        int minX = (int)MathF.Floor(box.Min.X / CellSize);
        int maxX = (int)MathF.Floor(box.Max.X / CellSize);
        int minZ = (int)MathF.Floor(box.Min.Z / CellSize);
        int maxZ = (int)MathF.Floor(box.Max.Z / CellSize);
        for (int cx = minX; cx <= maxX; cx++)
        {
            for (int cz = minZ; cz <= maxZ; cz++)
            {
                long key = ((long)cx << 32) ^ (uint)cz;
                if (!_grid.TryGetValue(key, out List<int> list))
                {
                    list = new List<int>(8);
                    _grid[key] = list;
                }
                list.Add(index);
            }
        }
    }

    private void ForEachSolidNear(float x, float z, float radius, Action<Aabb> action)
    {
        int minX = (int)MathF.Floor((x - radius) / CellSize);
        int maxX = (int)MathF.Floor((x + radius) / CellSize);
        int minZ = (int)MathF.Floor((z - radius) / CellSize);
        int maxZ = (int)MathF.Floor((z + radius) / CellSize);
        for (int cx = minX; cx <= maxX; cx++)
        {
            for (int cz = minZ; cz <= maxZ; cz++)
            {
                long key = ((long)cx << 32) ^ (uint)cz;
                if (!_grid.TryGetValue(key, out List<int> list)) continue;
                for (int i = 0; i < list.Count; i++) action(_solids[list[i]]);
            }
        }
    }

    public int SolidCount => _solids.Count;

    // ------------------------------------------------------------------
    // Layout generation
    // ------------------------------------------------------------------

    private void BuildZones()
    {
        AddZone("Sunset Bay", -560f, 660f, 120f, ZoneKind.Coast);
        AddZone("Clocktower Plaza", -170f, 400f, 105f, ZoneKind.Town);
        AddZone("Rimwood Village", 330f, 650f, 115f, ZoneKind.Village);
        AddZone("Ironworks", 640f, 250f, 120f, ZoneKind.Industrial);
        AddZone("Old Mill", 210f, 40f, 95f, ZoneKind.Rural);
        AddZone("Greenfield", 620f, -330f, 130f, ZoneKind.Rural);
        AddZone("Falcon Airfield", -430f, -190f, 140f, ZoneKind.Military);
        AddZone("Observatory Hill", -720f, -600f, 95f, ZoneKind.Landmark);
        AddZone("Shipyard Docks", 540f, -720f, 120f, ZoneKind.Coast);
        AddZone("Anglers Creek", -60f, -540f, 110f, ZoneKind.Village);
        AddZone("Cathedral Ruins", 130f, -280f, 90f, ZoneKind.Landmark);
        AddZone("Radio Tower", -350f, 70f, 80f, ZoneKind.Landmark);
    }

    private void AddZone(string name, float x, float z, float radius, ZoneKind kind)
    {
        Zones.Add(new Zone
        {
            Id = Zones.Count,
            Name = name,
            Center = new Vector3(x, HeightAt(x, z), z),
            Radius = radius,
            Kind = kind,
        });
    }

    private void BuildRoads()
    {
        int[,] links =
        {
            { 0, 1 }, { 1, 2 }, { 1, 3 }, { 1, 4 }, { 3, 5 }, { 4, 5 },
            { 1, 6 }, { 6, 7 }, { 5, 8 }, { 4, 9 }, { 4, 10 }, { 1, 11 },
        };
        for (int i = 0; i < links.GetLength(0); i++)
        {
            Zone a = Zones[links[i, 0]];
            Zone b = Zones[links[i, 1]];
            Roads.Add(new Road { A = a.Center, B = b.Center, Width = 7.5f });
        }
    }

    private void BuildBuildings()
    {
        int id = 0;
        for (int i = 0; i < Zones.Count; i++)
        {
            Zone zone = Zones[i];
            Rng rng = new Rng(IslandSeed + zone.Id * 7919);
            int count = zone.Kind switch
            {
                ZoneKind.Town => 11,
                ZoneKind.Village => 8,
                ZoneKind.Industrial => 5,
                ZoneKind.Military => 6,
                ZoneKind.Coast => 7,
                ZoneKind.Rural => 5,
                _ => 3,
            };

            for (int b = 0; b < count; b++)
            {
                float angle = rng.Range(0f, MathF.Tau);
                float dist = rng.Range(16f, MathF.Max(30f, zone.Radius - 18f));
                float x = zone.Center.X + MathF.Cos(angle) * dist;
                float z = zone.Center.Z + MathF.Sin(angle) * dist;
                if (HeightAt(x, z) < 2.2f) continue;
                if (OverlapsExisting(x, z, 16f)) continue;

                BuildingKind kind = zone.Kind switch
                {
                    ZoneKind.Industrial => rng.Chance(0.6f) ? BuildingKind.Warehouse : BuildingKind.Shop,
                    ZoneKind.Military => rng.Chance(0.5f) ? BuildingKind.Hangar : BuildingKind.Tower,
                    ZoneKind.Landmark => BuildingKind.Ruin,
                    ZoneKind.Coast => rng.Chance(0.5f) ? BuildingKind.Shack : BuildingKind.House,
                    ZoneKind.Rural => rng.Chance(0.5f) ? BuildingKind.Barn : BuildingKind.House,
                    _ => rng.Chance(0.35f) ? BuildingKind.Shop : BuildingKind.House,
                };

                (float w, float d, float h) = kind switch
                {
                    BuildingKind.Warehouse => (rng.Range(16f, 22f), rng.Range(12f, 16f), 7.5f),
                    BuildingKind.Hangar => (rng.Range(22f, 28f), rng.Range(16f, 20f), 9f),
                    BuildingKind.Tower => (9f, 9f, rng.Range(12f, 16f)),
                    BuildingKind.Shop => (rng.Range(10f, 13f), rng.Range(9f, 11f), 4.4f),
                    BuildingKind.Barn => (rng.Range(14f, 18f), rng.Range(10f, 13f), 6.5f),
                    BuildingKind.Shack => (rng.Range(6f, 8f), rng.Range(6f, 8f), 3.2f),
                    BuildingKind.Ruin => (rng.Range(12f, 16f), rng.Range(12f, 16f), 6f),
                    _ => (rng.Range(9f, 12f), rng.Range(8f, 11f), 4.2f),
                };

                Buildings.Add(MakeBuilding(id++, new Vector3(x, HeightAt(x, z), z), w, d, h, kind, rng));
            }
        }
    }

    private bool OverlapsExisting(float x, float z, float radius)
    {
        for (int i = 0; i < Buildings.Count; i++)
        {
            Building b = Buildings[i];
            float dx = b.Center.X - x;
            float dz = b.Center.Z - z;
            float reach = radius + MathF.Max(b.Width, b.Depth) * 0.6f;
            if (dx * dx + dz * dz < reach * reach) return true;
        }
        return false;
    }

    private Building MakeBuilding(int id, Vector3 center, float width, float depth, float height,
        BuildingKind kind, Rng rng)
    {
        var b = new Building
        {
            Id = id,
            Kind = kind,
            Center = center,
            Width = width,
            Depth = depth,
            Height = height,
            WallColor = WallPalette[rng.Range(0, WallPalette.Length)],
            RoofColor = RoofPalette[rng.Range(0, RoofPalette.Length)],
        };

        float halfW = width * 0.5f;
        float halfD = depth * 0.5f;
        float floorY = center.Y;
        float wallThickness = 0.4f;
        float doorWidth = 2.4f;

        // Floor slab
        b.Solids.Add(Aabb.FromCenterSize(
            new Vector3(center.X, floorY - 0.15f, center.Z),
            new Vector3(width, 0.3f, depth)));

        // Walls: door on the -Z side unless this is a ruin.
        int doorSide = rng.Range(0, 4);
        bool hasDoor = kind != BuildingKind.Ruin || rng.Chance(0.5f);

        void Wall(float cx, float cz, float w, float d)
        {
            if (w <= 0.05f || d <= 0.05f) return;
            b.Solids.Add(Aabb.FromCenterSize(
                new Vector3(center.X + cx, floorY + height * 0.5f, center.Z + cz),
                new Vector3(w, height, d)));
        }

        // North (-Z) and South (+Z)
        for (int side = 0; side < 2; side++)
        {
            float sign = side == 0 ? -1f : 1f;
            float cz = sign * (halfD - wallThickness * 0.5f);
            if (hasDoor && doorSide == side)
            {
                float seg = (width - doorWidth) * 0.5f;
                Wall(-(doorWidth * 0.5f + seg * 0.5f), cz, seg, wallThickness);
                Wall(doorWidth * 0.5f + seg * 0.5f, cz, seg, wallThickness);
                b.Door = new Vector3(center.X, floorY, center.Z + cz);
            }
            else
            {
                Wall(0f, cz, width, wallThickness);
            }
        }

        // West (-X) and East (+X)
        for (int side = 2; side < 4; side++)
        {
            float sign = side == 2 ? -1f : 1f;
            float cx = sign * (halfW - wallThickness * 0.5f);
            if (hasDoor && doorSide == side)
            {
                float seg = (depth - doorWidth) * 0.5f;
                Wall(cx, -(doorWidth * 0.5f + seg * 0.5f), wallThickness, seg);
                Wall(cx, doorWidth * 0.5f + seg * 0.5f, wallThickness, seg);
                b.Door = new Vector3(center.X + cx, floorY, center.Z);
            }
            else
            {
                Wall(cx, 0f, wallThickness, depth);
            }
        }

        // Roof slab (players can land on it)
        b.Solids.Add(Aabb.FromCenterSize(
            new Vector3(center.X, floorY + height + 0.15f, center.Z),
            new Vector3(width + 0.6f, 0.3f, depth + 0.6f)));

        foreach (Aabb solid in b.Solids) AddSolid(solid);
        return b;
    }

    private static readonly uint[] WallPalette =
    {
        0xD9C7A7, 0xC2B49A, 0xE3D8C0, 0xB9A98C, 0xCFC3AE, 0xA8B4A0,
    };

    private static readonly uint[] RoofPalette =
    {
        0x8C4A3C, 0x6E7F8D, 0x9B5A44, 0x5C6B70, 0x7A6A55,
    };

    private void BuildBridges()
    {
        // Two crossings where roads meet water.
        AddBridge(new Vector3(-120f, 0f, 520f), 34f, 9f, 12f);
        AddBridge(new Vector3(430f, 0f, -520f), 30f, 9f, 12f);
    }

    private void AddBridge(Vector3 center, float length, float width, float deckHeight)
    {
        float y = MathF.Max(HeightAt(center.X, center.Z), GameConstants.WaterLevel) + deckHeight;
        Vector3 c = new Vector3(center.X, y, center.Z);
        Aabb deck = Aabb.FromCenterSize(c, new Vector3(width, 0.6f, length));
        AddSolid(deck);
        // Railings
        AddSolid(Aabb.FromCenterSize(c + new Vector3(-width * 0.5f, 0.6f, 0f), new Vector3(0.3f, 1.2f, length)));
        AddSolid(Aabb.FromCenterSize(c + new Vector3(width * 0.5f, 0.6f, 0f), new Vector3(0.3f, 1.2f, length)));
        // Ramps at both ends so players can walk up
        for (int i = 0; i < 2; i++)
        {
            float sign = i == 0 ? -1f : 1f;
            AddSolid(Aabb.FromCenterSize(
                c + new Vector3(0f, -deckHeight * 0.25f, sign * (length * 0.5f + 6f)),
                new Vector3(width, deckHeight * 0.5f, 14f)));
        }
    }

    private void BuildProps()
    {
        Rng rng = new Rng(IslandSeed + 4242);
        for (int i = 0; i < Buildings.Count; i++)
        {
            Building b = Buildings[i];
            int crates = rng.Range(0, 4);
            for (int c = 0; c < crates; c++)
            {
                float ox = rng.Range(-b.Width * 0.45f, b.Width * 0.45f);
                float oz = rng.Range(-b.Depth * 0.45f, b.Depth * 0.45f);
                float size = rng.Range(1.1f, 1.8f);
                Vector3 pos = new Vector3(b.Center.X + ox, b.Center.Y + size * 0.5f, b.Center.Z + oz);
                AddSolid(Aabb.FromCenterSize(pos, new Vector3(size, size, size)));
            }
        }

        // Rock clusters for cover across the island
        for (int i = 0; i < 140; i++)
        {
            float x = rng.Range(-900f, 900f);
            float z = rng.Range(-900f, 900f);
            float h = HeightAt(x, z);
            if (h < 1.5f) continue;
            float size = rng.Range(1.6f, 4.2f);
            AddSolid(Aabb.FromCenterSize(new Vector3(x, h + size * 0.35f, z),
                new Vector3(size, size * 0.9f, size * rng.Range(0.7f, 1.3f))));
        }
    }

    private void BuildTrees()
    {
        Rng rng = new Rng(IslandSeed + 777);
        int attempts = 2600;
        for (int i = 0; i < attempts && Trees.Count < 460; i++)
        {
            float x = rng.Range(-980f, 980f);
            float z = rng.Range(-980f, 980f);
            float h = HeightAt(x, z);
            if (h < 1.8f) continue;
            if (OverlapsExisting(x, z, 7f)) continue;
            Trees.Add(new Tree
            {
                Position = new Vector3(x, h, z),
                Scale = rng.Range(0.85f, 1.5f),
                Color = rng.Chance(0.25f) ? 0x3F6B3Au : 0x4C7C41u,
            });
        }
    }

    private void BuildLootSpawns()
    {
        Rng rng = new Rng(IslandSeed + 2024);
        for (int i = 0; i < Buildings.Count; i++)
        {
            Building b = Buildings[i];
            int items = rng.Range(2, 5);
            for (int k = 0; k < items; k++)
            {
                float ox = rng.Range(-b.Width * 0.4f, b.Width * 0.4f);
                float oz = rng.Range(-b.Depth * 0.4f, b.Depth * 0.4f);
                LootSpawns.Add(new LootSpawn
                {
                    Position = new Vector3(b.Center.X + ox, b.Center.Y + 0.35f, b.Center.Z + oz),
                    Indoor = true,
                });
            }
        }

        for (int i = 0; i < Zones.Count; i++)
        {
            Zone zone = Zones[i];
            for (int k = 0; k < 12; k++)
            {
                float angle = rng.Range(0f, MathF.Tau);
                float dist = rng.Range(10f, zone.Radius);
                float x = zone.Center.X + MathF.Cos(angle) * dist;
                float z = zone.Center.Z + MathF.Sin(angle) * dist;
                float h = HeightAt(x, z);
                if (h < 1.5f) continue;
                LootSpawns.Add(new LootSpawn
                {
                    Position = new Vector3(x, h + 0.35f, z),
                    Indoor = false,
                });
            }
        }
    }

    private void BuildVehicleSpawns()
    {
        Rng rng = new Rng(IslandSeed + 31337);
        VehicleKind[] kinds =
        {
            VehicleKind.Jeep, VehicleKind.Car, VehicleKind.Motorcycle,
            VehicleKind.MonsterTruck, VehicleKind.Jeep, VehicleKind.Car,
        };

        for (int i = 0; i < Roads.Count; i++)
        {
            Road road = Roads[i];
            for (int k = 1; k <= 2; k++)
            {
                float t = k / 3f;
                Vector3 p = Vector3.Lerp(road.A, road.B, t);
                p.X += rng.Range(-9f, 9f);
                p.Z += rng.Range(-9f, 9f);
                float h = HeightAt(p.X, p.Z);
                if (h < 1.5f) continue;
                VehicleSpawns.Add(new VehicleSpawn
                {
                    Position = new Vector3(p.X, h, p.Z),
                    Yaw = rng.Range(0f, 360f),
                    Kind = kinds[rng.Range(0, kinds.Length)],
                });
            }
        }
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    /// <summary>Random straight flight path across the island for the drop plane.</summary>
    public void PlanePath(int seed, out Vector3 start, out Vector3 end)
    {
        Rng rng = new Rng(seed ^ 0x5EED);
        float angle = rng.Range(0f, MathF.Tau);
        float offset = rng.Range(-320f, 320f);
        Vector3 dir = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
        Vector3 side = new Vector3(-dir.Z, 0f, dir.X);
        Vector3 mid = side * offset;
        float reach = GameConstants.MapHalfSize * 1.25f;
        start = mid - dir * reach;
        end = mid + dir * reach;
        start.Y = GameConstants.PlaneAltitude;
        end.Y = GameConstants.PlaneAltitude;
    }

    /// <summary>A random reachable land point (used for loot boxes and zone centres).</summary>
    public Vector3 RandomLandPoint(Rng rng)
    {
        for (int i = 0; i < 200; i++)
        {
            float x = rng.Range(-900f, 900f);
            float z = rng.Range(-900f, 900f);
            float h = HeightAt(x, z);
            if (h > 2f) return new Vector3(x, h, z);
        }
        return new Vector3(0f, HeightAt(0f, 0f), 0f);
    }

    public Zone NearestZone(Vector3 p)
    {
        Zone best = Zones[0];
        float bestDist = float.MaxValue;
        for (int i = 0; i < Zones.Count; i++)
        {
            float d = Geo.HorizontalDistance(Zones[i].Center, p);
            if (d < bestDist)
            {
                bestDist = d;
                best = Zones[i];
            }
        }
        return best;
    }
}
