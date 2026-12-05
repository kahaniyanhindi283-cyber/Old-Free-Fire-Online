using System.Numerics;

namespace FFO.Shared;

/// <summary>One stage of the shrinking play area.</summary>
public sealed class ZonePhase
{
    public readonly float WaitSeconds;
    public readonly float ShrinkSeconds;
    public readonly float RadiusFactor;
    public readonly int DamagePerSecond;

    public ZonePhase(float waitSeconds, float shrinkSeconds, float radiusFactor, int dps)
    {
        WaitSeconds = waitSeconds;
        ShrinkSeconds = shrinkSeconds;
        RadiusFactor = radiusFactor;
        DamagePerSecond = dps;
    }
}

/// <summary>Authoritative safe zone state. The client only renders what the server sends.</summary>
public sealed class ZoneState
{
    public static readonly ZonePhase[] Phases =
    {
        new(75f, 45f, 0.60f, 1),
        new(55f, 40f, 0.58f, 2),
        new(45f, 35f, 0.56f, 3),
        new(40f, 30f, 0.55f, 5),
        new(35f, 25f, 0.52f, 7),
        new(30f, 22f, 0.50f, 10),
        new(25f, 18f, 0.45f, 12),
        new(20f, 15f, 0.00f, 15),
    };

    public const float InitialRadius = 1150f;

    public int PhaseIndex { get; private set; }
    public Vector3 Center { get; private set; }
    public Vector3 TargetCenter;
    public float Radius { get; private set; }
    public float TargetRadius { get; private set; }
    public float PhaseTimer { get; private set; }     // seconds into the current phase
    public bool Shrinking { get; private set; }
    public int DamagePerSecond => Phases[Math.Min(PhaseIndex, Phases.Length - 1)].DamagePerSecond;
    public bool Finished => PhaseIndex >= Phases.Length;

    private Vector3 _startCenter;
    private float _startRadius;

    public void Reset(int seed, Vector3 mapCenter)
    {
        PhaseIndex = 0;
        Center = mapCenter;
        TargetCenter = mapCenter;
        Radius = InitialRadius;
        TargetRadius = InitialRadius;
        PhaseTimer = 0f;
        Shrinking = false;
        _startCenter = mapCenter;
        _startRadius = InitialRadius;
        _rng = new Rng(seed ^ 0x20A1E);
    }

    private Rng _rng;

    /// <summary>Advances the zone clock. Returns true when a new phase started (for HUD events).</summary>
    public bool Tick(float dt, WorldMap map)
    {
        if (Finished) return false;
        ZonePhase phase = Phases[PhaseIndex];
        PhaseTimer += dt;

        if (!Shrinking)
        {
            if (PhaseTimer >= phase.WaitSeconds)
            {
                Shrinking = true;
                _startCenter = Center;
                _startRadius = Radius;
                TargetRadius = MathF.Max(35f, Radius * phase.RadiusFactor);

                // New centre inside the current circle so the safe area stays reachable.
                float maxOffset = MathF.Max(0f, Radius - TargetRadius);
                float angle = _rng.Range(0f, MathF.Tau);
                float dist = _rng.Range(0f, maxOffset);
                Vector3 target = Center + new Vector3(MathF.Cos(angle) * dist, 0f, MathF.Sin(angle) * dist);
                target.Y = map.HeightAt(target.X, target.Z);
                TargetCenter = target;
                PhaseTimer = 0f;
            }
            return false;
        }

        float t = Math.Clamp(PhaseTimer / MathF.Max(0.01f, phase.ShrinkSeconds), 0f, 1f);
        Center = Vector3.Lerp(_startCenter, TargetCenter, t);
        Radius = Geo.Lerp(_startRadius, TargetRadius, t);

        if (t >= 1f)
        {
            Center = TargetCenter;
            Radius = TargetRadius;
            PhaseIndex++;
            PhaseTimer = 0f;
            Shrinking = false;
            return true;
        }
        return false;
    }

    public float SecondsUntilNextShrink()
    {
        if (Finished) return 0f;
        ZonePhase phase = Phases[PhaseIndex];
        if (Shrinking) return MathF.Max(0f, phase.ShrinkSeconds - PhaseTimer);
        return MathF.Max(0f, phase.WaitSeconds - PhaseTimer);
    }

    public bool IsOutside(Vector3 p) =>
        Geo.HorizontalDistance(p, Center) > Radius;

    /// <summary>0 at the edge, 1 at the centre (used for the minimap and danger tint).</summary>
    public float SafetyFactor(Vector3 p)
    {
        float d = Geo.HorizontalDistance(p, Center);
        return Math.Clamp(1f - d / MathF.Max(1f, Radius), 0f, 1f);
    }
}
