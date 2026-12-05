using System.Collections.Generic;
using FFO.Shared;
using Godot;
using NVec3 = System.Numerics.Vector3;

namespace FFO.Client;

/// <summary>
/// Turns the shared, server-authored <see cref="WorldMap"/> into low-poly 3D geometry.
/// Everything is merged into a handful of meshes so it stays cheap on low-end Android.
/// </summary>
public static class WorldBuilder
{
    private const int TerrainCells = 64;

    public static Node3D Build()
    {
        var root = new Node3D { Name = "BermudaMap" };
        var map = WorldMap.Shared;

        root.AddChild(BuildTerrain(map));
        root.AddChild(BuildWater());
        root.AddChild(BuildRoads(map));
        root.AddChild(BuildBuildings(map));
        root.AddChild(BuildTrees(map));
        return root;
    }

    private static StandardMaterial3D LitMaterial()
    {
        return new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.95f,
            Metallic = 0f,
        };
    }

    // ------------------------------------------------------------------ terrain

    private static MeshInstance3D BuildTerrain(WorldMap map)
    {
        float half = GameConstants.MapHalfSize;
        float step = half * 2f / TerrainCells;

        var heights = new float[TerrainCells + 1, TerrainCells + 1];
        var normals = new Vector3[TerrainCells + 1, TerrainCells + 1];
        var colors = new Color[TerrainCells + 1, TerrainCells + 1];

        for (int i = 0; i <= TerrainCells; i++)
        {
            float x = -half + i * step;
            for (int j = 0; j <= TerrainCells; j++)
            {
                float z = -half + j * step;
                float h = map.HeightAt(x, z);
                heights[i, j] = h;
                normals[i, j] = NormalAt(x, z);
                colors[i, j] = TerrainColor(h, normals[i, j].Y);
            }
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetMaterial(LitMaterial());

        for (int i = 0; i < TerrainCells; i++)
        {
            float x0 = -half + i * step;
            float x1 = x0 + step;
            for (int j = 0; j < TerrainCells; j++)
            {
                float z0 = -half + j * step;
                float z1 = z0 + step;

                Vector3 a = new(x0, heights[i, j], z0);
                Vector3 b = new(x1, heights[i + 1, j], z0);
                Vector3 c = new(x1, heights[i + 1, j + 1], z1);
                Vector3 d = new(x0, heights[i, j + 1], z1);

                AddTri(st, a, b, c, colors[i, j], colors[i + 1, j], colors[i + 1, j + 1],
                    normals[i, j], normals[i + 1, j], normals[i + 1, j + 1]);
                AddTri(st, a, c, d, colors[i, j], colors[i + 1, j + 1], colors[i, j + 1],
                    normals[i, j], normals[i + 1, j + 1], normals[i, j + 1]);
            }
        }

        var mesh = st.Commit();
        var instance = new MeshInstance3D { Name = "Terrain", Mesh = mesh };

        var body = new StaticBody3D { Name = "TerrainBody" };
        var shape = new CollisionShape3D { Shape = mesh.CreateTrimeshShape() };
        body.AddChild(shape);
        instance.AddChild(body);

        return instance;
    }

    private static Vector3 NormalAt(float x, float z)
    {
        const float e = 2.5f;
        var map = WorldMap.Shared;
        float hl = map.HeightAt(x - e, z);
        float hr = map.HeightAt(x + e, z);
        float hb = map.HeightAt(x, z - e);
        float hf = map.HeightAt(x, z + e);
        return new Vector3(hl - hr, 2f * e, hb - hf).Normalized();
    }

    private static Color TerrainColor(float height, float slope)
    {
        Color sand = new(0.80f, 0.73f, 0.50f);
        Color shore = new(0.72f, 0.68f, 0.44f);
        Color grass = new(0.34f, 0.55f, 0.26f);
        Color darkGrass = new(0.24f, 0.42f, 0.21f);
        Color rock = new(0.44f, 0.42f, 0.38f);
        Color snow = new(0.88f, 0.89f, 0.92f);

        Color c;
        if (height < 1.4f) c = sand;
        else if (height < 6f) c = shore.Lerp(grass, (height - 1.4f) / 4.6f);
        else if (height < 46f) c = grass.Lerp(darkGrass, Mathf.Clamp((height - 6f) / 40f, 0f, 1f) * 0.65f);
        else if (height < 82f) c = grass.Lerp(rock, (height - 46f) / 36f);
        else c = rock.Lerp(snow, Mathf.Clamp((height - 82f) / 30f, 0f, 1f));

        // Steep faces show bare rock, like the classic island cliffs.
        if (slope < 0.72f) c = c.Lerp(rock, Mathf.Clamp((0.72f - slope) * 2.4f, 0f, 0.85f));
        return c;
    }

    // -------------------------------------------------------------------- water

    private static MeshInstance3D BuildWater()
    {
        float size = GameConstants.MapHalfSize * 2.4f;
        var plane = new PlaneMesh { Size = new Vector2(size, size) };
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.11f, 0.42f, 0.58f, 0.78f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.15f,
            Metallic = 0.25f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel,
        };
        plane.Material = mat;

        var water = new MeshInstance3D
        {
            Name = "Water",
            Mesh = plane,
            Position = new Vector3(0, GameConstants.WaterLevel, 0),
        };
        return water;
    }

    // -------------------------------------------------------------------- roads

    private static MeshInstance3D BuildRoads(WorldMap map)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetMaterial(LitMaterial());

        Color asphalt = new(0.27f, 0.26f, 0.25f);
        Color line = new(0.62f, 0.58f, 0.35f);

        foreach (var road in map.Roads)
        {
            Vector3 a = Conv.G(road.A);
            Vector3 b = Conv.G(road.B);
            float length = a.DistanceTo(b);
            if (length < 1f) continue;

            int segments = Mathf.Max(1, Mathf.RoundToInt(length / 18f));
            Vector3 dir = (b - a) / length;
            Vector3 side = new Vector3(-dir.Z, 0, dir.X) * (road.Width * 0.5f);

            for (int s = 0; s < segments; s++)
            {
                Vector3 p0 = a + dir * (length * s / segments);
                Vector3 p1 = a + dir * (length * (s + 1) / segments);
                p0.Y = map.HeightAt(p0.X, p0.Z) + 0.12f;
                p1.Y = map.HeightAt(p1.X, p1.Z) + 0.12f;

                AddQuadFlat(st,
                    p0 - side, p0 + side, p1 + side, p1 - side, asphalt);

                // Centre marking.
                Vector3 mid = side * 0.06f;
                AddQuadFlat(st,
                    p0 - mid, p0 + mid, p1 + mid, p1 - mid, line, 0.02f);
            }
        }

        return new MeshInstance3D { Name = "Roads", Mesh = st.Commit() };
    }

    // ---------------------------------------------------------------- buildings

    private static MeshInstance3D BuildBuildings(WorldMap map)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetMaterial(LitMaterial());

        var body = new StaticBody3D { Name = "BuildingCollision" };

        foreach (var b in map.Buildings)
        {
            Color wall = Conv.Col(b.WallColor);
            Color roof = Conv.Col(b.RoofColor);

            foreach (var solid in b.Solids)
            {
                Vector3 center = Conv.G((solid.Min + solid.Max) * 0.5f);
                Vector3 size = Conv.G(solid.Max - solid.Min);
                AddBox(st, center, size, wall);

                body.AddChild(new CollisionShape3D
                {
                    Shape = new BoxShape3D { Size = size },
                    Position = center,
                });
            }

            // A slightly oversized roof slab gives the houses their classic silhouette.
            Vector3 roofCenter = Conv.G(b.Center) + new Vector3(0, b.Height + 0.2f, 0);
            Vector3 roofSize = new(b.Width + 0.8f, 0.45f, b.Depth + 0.8f);
            AddBox(st, roofCenter, roofSize, roof);
        }

        var instance = new MeshInstance3D { Name = "Buildings", Mesh = st.Commit() };
        instance.AddChild(body);
        return instance;
    }

    // -------------------------------------------------------------------- trees

    private static MeshInstance3D BuildTrees(WorldMap map)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetMaterial(LitMaterial());

        Color trunk = new(0.32f, 0.22f, 0.14f);

        foreach (var tree in map.Trees)
        {
            Vector3 basePos = Conv.G(tree.Position);
            float s = Mathf.Max(0.5f, tree.Scale);
            Color leaves = Conv.Col(tree.Color);

            AddBox(st, basePos + new Vector3(0, 1.9f * s, 0),
                new Vector3(0.55f * s, 3.8f * s, 0.55f * s), trunk);

            // Three stacked blocks read as a low-poly canopy from a distance.
            AddBox(st, basePos + new Vector3(0, 4.6f * s, 0),
                new Vector3(3.6f * s, 2.2f * s, 3.6f * s), leaves);
            AddBox(st, basePos + new Vector3(0, 6.3f * s, 0),
                new Vector3(2.6f * s, 1.8f * s, 2.6f * s), leaves.Darkened(0.08f));
            AddBox(st, basePos + new Vector3(0, 7.7f * s, 0),
                new Vector3(1.5f * s, 1.4f * s, 1.5f * s), leaves.Darkened(0.16f));
        }

        return new MeshInstance3D { Name = "Trees", Mesh = st.Commit() };
    }

    // ------------------------------------------------------------- mesh helpers

    private static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c,
        Color ca, Color cb, Color cc, Vector3 na, Vector3 nb, Vector3 nc)
    {
        st.SetColor(ca); st.SetNormal(na); st.AddVertex(a);
        st.SetColor(cb); st.SetNormal(nb); st.AddVertex(b);
        st.SetColor(cc); st.SetNormal(nc); st.AddVertex(c);
    }

    private static void AddQuadFlat(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Color color, float lift = 0f)
    {
        Vector3 n = new Vector3(0, 1, 0);
        a.Y += lift; b.Y += lift; c.Y += lift; d.Y += lift;
        AddTri(st, a, b, c, color, color, color, n, n, n);
        AddTri(st, a, c, d, color, color, color, n, n, n);
    }

    /// <summary>Adds an axis-aligned box with outward-facing normals and vertex colours.</summary>
    public static void AddBox(SurfaceTool st, Vector3 center, Vector3 size, Color color)
    {
        Vector3 h = size * 0.5f;
        Color side = color;
        Color top = color.Lightened(0.08f);
        Color bottom = color.Darkened(0.2f);

        // +X and -X
        Quad(st, center + new Vector3(h.X, 0, 0), new Vector3(0, 0, -1), new Vector3(0, 1, 0), h.Z, h.Y, side);
        Quad(st, center + new Vector3(-h.X, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 1, 0), h.Z, h.Y, side);
        // +Z and -Z
        Quad(st, center + new Vector3(0, 0, h.Z), new Vector3(1, 0, 0), new Vector3(0, 1, 0), h.X, h.Y, side);
        Quad(st, center + new Vector3(0, 0, -h.Z), new Vector3(-1, 0, 0), new Vector3(0, 1, 0), h.X, h.Y, side);
        // +Y and -Y
        Quad(st, center + new Vector3(0, h.Y, 0), new Vector3(1, 0, 0), new Vector3(0, 0, -1), h.X, h.Z, top);
        Quad(st, center + new Vector3(0, -h.Y, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1), h.X, h.Z, bottom);
    }

    private static void Quad(SurfaceTool st, Vector3 faceCenter, Vector3 right, Vector3 up,
        float halfRight, float halfUp, Color color)
    {
        Vector3 n = right.Cross(up).Normalized();
        Vector3 r = right * halfRight;
        Vector3 u = up * halfUp;

        Vector3 a = faceCenter - r - u;
        Vector3 b = faceCenter + r - u;
        Vector3 c = faceCenter + r + u;
        Vector3 d = faceCenter - r + u;

        AddTri(st, a, b, c, color, color, color, n, n, n);
        AddTri(st, a, c, d, color, color, color, n, n, n);
    }

    /// <summary>Approximate ground height used for placing the player and camera.</summary>
    public static float GroundAt(float x, float z) => WorldMap.Shared.HeightAt(x, z);

    /// <summary>All loot spawn points, used by the client for pickup hints.</summary>
    public static List<LootSpawn> LootPoints() => WorldMap.Shared.LootSpawns;
}
