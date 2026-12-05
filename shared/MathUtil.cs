using System.Numerics;

namespace FFO.Shared;

/// <summary>Deterministic xorshift RNG so the server and every client derive the same world.</summary>
public struct Rng
{
    private uint _a, _b, _c, _d;

    public Rng(int seed)
    {
        unchecked
        {
            uint s = (uint)seed;
            _a = s * 2654435761u + 1u;
            _b = _a * 2246822519u + 7u;
            _c = _b * 3266489917u + 13u;
            _d = _c * 668265263u + 29u;
            if (_a == 0 && _b == 0 && _c == 0 && _d == 0) _a = 1;
        }
        for (int i = 0; i < 4; i++) NextUInt();
    }

    public uint NextUInt()
    {
        unchecked
        {
            uint t = _d;
            uint s = _a;
            _d = _c;
            _c = _b;
            _b = s;
            t ^= t << 11;
            t ^= t >> 8;
            _a = t ^ s ^ (s >> 19);
            return _a;
        }
    }

    public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

    public float Range(float min, float max) => min + NextFloat() * (max - min);

    public int Range(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive) return minInclusive;
        return minInclusive + (int)(NextUInt() % (uint)(maxExclusive - minInclusive));
    }

    public bool Chance(float probability) => NextFloat() < probability;

    public T Pick<T>(IReadOnlyList<T> list) => list[Range(0, list.Count)];
}

/// <summary>Value noise + fBm used for the island heightmap. Identical on client and server.</summary>
public static class ValueNoise
{
    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u;
            h += (uint)y * 668265263u;
            h ^= (uint)seed * 1274126177u;
            h ^= h >> 13;
            h *= 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    public static float Noise2(float x, float y, int seed)
    {
        int xi = (int)MathF.Floor(x);
        int yi = (int)MathF.Floor(y);
        float xf = Smooth(x - xi);
        float yf = Smooth(y - yi);
        float a = Hash(xi, yi, seed);
        float b = Hash(xi + 1, yi, seed);
        float c = Hash(xi, yi + 1, seed);
        float d = Hash(xi + 1, yi + 1, seed);
        float top = a + (b - a) * xf;
        float bottom = c + (d - c) * xf;
        return top + (bottom - top) * yf;
    }

    public static float Fbm(float x, float y, int seed, int octaves = 4)
    {
        float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += Noise2(x * freq, y * freq, seed + i * 977) * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2.03f;
        }
        return norm > 0f ? sum / norm : 0f;
    }
}

/// <summary>Network quantization helpers. Keeps snapshots small for mobile data.</summary>
public static class Q
{
    public const float PosScale = 16f;      // 6.25 cm
    public const float ZoneScale = 2f;      // 0.5 m

    public static short Pos(float v)
    {
        float s = MathF.Round(v * PosScale);
        if (s > short.MaxValue) s = short.MaxValue;
        if (s < short.MinValue) s = short.MinValue;
        return (short)s;
    }

    public static float UnPos(short v) => v / PosScale;

    public static ushort Zone(float v)
    {
        float s = MathF.Round(v * ZoneScale);
        if (s < 0f) s = 0f;
        if (s > ushort.MaxValue) s = ushort.MaxValue;
        return (ushort)s;
    }

    public static float UnZone(ushort v) => v / ZoneScale;

    public static sbyte Angle8(float degrees)
    {
        float d = degrees % 360f;
        if (d < 0f) d += 360f;
        int v = (int)MathF.Round(d / 360f * 256f) & 0xFF;
        return (sbyte)(v > 127 ? v - 256 : v);
    }

    public static float UnAngle8(sbyte v) => (v < 0 ? v + 256 : v) * (360f / 256f);

    public static sbyte Pitch8(float degrees)
    {
        float d = Math.Clamp(degrees, -90f, 90f);
        return (sbyte)MathF.Round(d / 90f * 127f);
    }

    public static float UnPitch8(sbyte v) => v / 127f * 90f;

    public static byte U8Clamp(int v) => (byte)Math.Clamp(v, 0, 255);
}

/// <summary>Axis-aligned box used for buildings, bridges and terrain props.</summary>
public readonly struct Aabb
{
    public readonly Vector3 Min;
    public readonly Vector3 Max;

    public Aabb(Vector3 min, Vector3 max)
    {
        Min = min;
        Max = max;
    }

    public static Aabb FromCenterSize(Vector3 center, Vector3 size) =>
        new(center - size * 0.5f, center + size * 0.5f);

    public Vector3 Center => (Min + Max) * 0.5f;
    public Vector3 Size => Max - Min;

    public bool Contains(Vector3 p) =>
        p.X >= Min.X && p.X <= Max.X &&
        p.Y >= Min.Y && p.Y <= Max.Y &&
        p.Z >= Min.Z && p.Z <= Max.Z;

    public bool OverlapsXZ(Vector3 p, float radius) =>
        p.X >= Min.X - radius && p.X <= Max.X + radius &&
        p.Z >= Min.Z - radius && p.Z <= Max.Z + radius;

    /// <summary>Slab-method ray/box intersection. Returns distance along the ray or -1.</summary>
    public float RayDistance(Vector3 origin, Vector3 dir, float maxDist)
    {
        float tmin = 0f, tmax = maxDist;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = axis == 0 ? origin.X : axis == 1 ? origin.Y : origin.Z;
            float d = axis == 0 ? dir.X : axis == 1 ? dir.Y : dir.Z;
            float mn = axis == 0 ? Min.X : axis == 1 ? Min.Y : Min.Z;
            float mx = axis == 0 ? Max.X : axis == 1 ? Max.Y : Max.Z;
            if (MathF.Abs(d) < 1e-6f)
            {
                if (o < mn || o > mx) return -1f;
                continue;
            }
            float t1 = (mn - o) / d;
            float t2 = (mx - o) / d;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tmin = MathF.Max(tmin, t1);
            tmax = MathF.Min(tmax, t2);
            if (tmin > tmax) return -1f;
        }
        return tmin;
    }
}

public static class Geo
{
    public static Vector3 Direction(float yawDeg, float pitchDeg)
    {
        float yaw = yawDeg * MathF.PI / 180f;
        float pitch = pitchDeg * MathF.PI / 180f;
        float cp = MathF.Cos(pitch);
        return new Vector3(MathF.Sin(yaw) * cp, -MathF.Sin(pitch), -MathF.Cos(yaw) * cp);
    }

    public static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    public static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0f, 1f);

    public static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0 + 1e-6f), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public static Vector3 ClampToMap(Vector3 p)
    {
        p.X = Math.Clamp(p.X, -GameConstants.MapHalfSize, GameConstants.MapHalfSize);
        p.Z = Math.Clamp(p.Z, -GameConstants.MapHalfSize, GameConstants.MapHalfSize);
        return p;
    }

    /// <summary>Wraps a signed degree angle into [0, 360).</summary>
    public static float Wrap360(float deg)
    {
        float d = deg % 360f;
        return d < 0f ? d + 360f : d;
    }

    /// <summary>Shortest signed difference from a to b in degrees.</summary>
    public static float DeltaAngle(float a, float b)
    {
        float d = Wrap360(b - a);
        if (d > 180f) d -= 360f;
        return d;
    }

    public static float MoveTowards(float current, float target, float maxDelta)
    {
        float diff = target - current;
        if (MathF.Abs(diff) <= maxDelta) return target;
        return current + MathF.Sign(diff) * maxDelta;
    }

    public static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);
}
