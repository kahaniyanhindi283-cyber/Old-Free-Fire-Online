using System.Numerics;

namespace FFO.Shared;

/// <summary>Physics body for one player, shared by client prediction and the server.</summary>
public struct Body
{
    public Vector3 Position;      // feet position
    public Vector3 Velocity;
    public float Yaw;
    public float Pitch;
    public PlayerState State;
    public bool Crouched;
    public bool Prone;
    public bool Grounded;

    /// <summary>Downward speed recorded on the tick the body touched ground (server reads it for fall damage).</summary>
    public float LastLandingImpact;

    public float Height => Prone ? GameConstants.ProneHeight
        : Crouched ? GameConstants.CrouchHeight
        : GameConstants.PlayerHeight;

    public float EyeHeight => Prone ? 0.45f : Crouched ? 1.0f : 1.62f;

    public Vector3 Eye => new(Position.X, Position.Y + EyeHeight, Position.Z);
}

/// <summary>
/// Deterministic movement + hit maths. Runs on the server for authority and on the
/// client for prediction, so both must stay identical.
/// </summary>
public static class Sim
{
    public const float WalkAcceleration = 34f;
    public const float AirAcceleration = 9f;
    public const float GroundFriction = 12f;

    public static float MoveSpeed(Body body, InputButtons buttons, float speedMultiplier)
    {
        if (body.Prone) return GameConstants.ProneSpeed * speedMultiplier;
        if (body.Crouched) return GameConstants.CrouchSpeed * speedMultiplier;
        if ((buttons & InputButtons.Aim) != 0) return GameConstants.AimSpeed * speedMultiplier;
        if ((buttons & InputButtons.Sprint) != 0) return GameConstants.SprintSpeed * speedMultiplier;
        return GameConstants.WalkSpeed * speedMultiplier;
    }

    /// <summary>
    /// Advances one player body by dt. <paramref name="moveX"/> is right and
    /// <paramref name="moveZ"/> is forward, both in [-1, 1], relative to the body yaw.
    /// </summary>
    public static void StepMovement(ref Body body, WorldMap map, float moveX, float moveZ,
        InputButtons buttons, float speedMultiplier, float dt)
    {
        moveX = Math.Clamp(moveX, -1f, 1f);
        moveZ = Math.Clamp(moveZ, -1f, 1f);
        float inputMag = MathF.Sqrt(moveX * moveX + moveZ * moveZ);
        if (inputMag > 1f)
        {
            moveX /= inputMag;
            moveZ /= inputMag;
            inputMag = 1f;
        }

        float yawRad = body.Yaw * MathF.PI / 180f;
        Vector3 forward = new(MathF.Sin(yawRad), 0f, -MathF.Cos(yawRad));
        Vector3 right = new(MathF.Cos(yawRad), 0f, MathF.Sin(yawRad));
        Vector3 wish = forward * moveZ + right * moveX;

        float ground = map.HeightAt(body.Position.X, body.Position.Z);
        bool inWater = ground < GameConstants.WaterLevel - 0.4f;

        switch (body.State)
        {
            case PlayerState.Freefall:
                body.Velocity.Y = MathF.Max(body.Velocity.Y - GameConstants.FreeFallGravity * dt,
                    -GameConstants.FreeFallMaxSpeed);
                body.Velocity.X = Geo.Lerp(body.Velocity.X, wish.X * 22f, 1f - MathF.Exp(-2.2f * dt));
                body.Velocity.Z = Geo.Lerp(body.Velocity.Z, wish.Z * 22f, 1f - MathF.Exp(-2.2f * dt));
                Integrate(ref body, map, dt);
                return;

            case PlayerState.Parachute:
                body.Velocity.Y = Geo.Lerp(body.Velocity.Y, -GameConstants.ParachuteFallSpeed, 1f - MathF.Exp(-4f * dt));
                body.Velocity.X = Geo.Lerp(body.Velocity.X, wish.X * GameConstants.ParachuteForwardSpeed, 1f - MathF.Exp(-2.5f * dt));
                body.Velocity.Z = Geo.Lerp(body.Velocity.Z, wish.Z * GameConstants.ParachuteForwardSpeed, 1f - MathF.Exp(-2.5f * dt));
                Integrate(ref body, map, dt);
                if (body.Grounded) Land(ref body);
                return;
        }

        // Grounded / swimming movement
        float speed = inWater ? GameConstants.SwimSpeed : MoveSpeed(body, buttons, speedMultiplier);
        if (body.Crouched && !inWater) speed = MathF.Min(speed, GameConstants.CrouchSpeed);
        if (body.Prone) speed = GameConstants.ProneSpeed;

        Vector3 target = wish * (speed * MathF.Min(1f, inputMag + 0.0001f));
        if (inputMag < 0.01f) target = Vector3.Zero;

        float accel = body.Grounded ? WalkAcceleration : AirAcceleration;
        float blend = 1f - MathF.Exp(-accel * 0.14f * dt);
        body.Velocity.X = Geo.Lerp(body.Velocity.X, target.X, blend);
        body.Velocity.Z = Geo.Lerp(body.Velocity.Z, target.Z, blend);

        if (body.Grounded && inputMag < 0.01f)
        {
            float friction = 1f - MathF.Exp(-GroundFriction * dt);
            body.Velocity.X = Geo.Lerp(body.Velocity.X, 0f, friction);
            body.Velocity.Z = Geo.Lerp(body.Velocity.Z, 0f, friction);
        }

        if (inWater)
        {
            body.Velocity.Y = Geo.Lerp(body.Velocity.Y, 0f, 1f - MathF.Exp(-8f * dt));
        }
        else
        {
            body.Velocity.Y -= GameConstants.Gravity * dt;
            if ((buttons & InputButtons.Jump) != 0 && body.Grounded && !body.Prone)
            {
                body.Velocity.Y = GameConstants.JumpVelocity * (body.Crouched ? 0.8f : 1f);
                body.Grounded = false;
            }
        }

        Integrate(ref body, map, dt);

        if (inWater && body.Position.Y < GameConstants.WaterLevel - 0.35f)
        {
            body.Position.Y = GameConstants.WaterLevel - 0.35f;
            body.Velocity.Y = MathF.Max(0f, body.Velocity.Y);
        }

        if (body.Grounded) Land(ref body);
    }

    private static void Land(ref Body body)
    {
        if (body.State == PlayerState.Freefall || body.State == PlayerState.Parachute)
        {
            body.State = PlayerState.Grounded;
            body.Velocity.Y = 0f;
        }
    }

    private static void Integrate(ref Body body, WorldMap map, float dt)
    {
        Vector3 prev = body.Position;
        Vector3 next = prev + body.Velocity * dt;

        map.ResolveHorizontal(ref next, GameConstants.PlayerRadius, body.Height);

        // Swept ground query from the previous (higher) position so fast falls cannot tunnel.
        float maxGroundY = MathF.Max(prev.Y, next.Y) + GameConstants.MaxStepHeight;
        float groundY = map.GroundHeightAt(next.X, next.Z, maxGroundY, GameConstants.PlayerRadius);

        if (next.Y <= groundY)
        {
            float impact = -body.Velocity.Y;
            next.Y = groundY;
            if (body.Velocity.Y < 0f) body.Velocity.Y = 0f;
            body.Grounded = true;
            if (impact > 17f && body.State == PlayerState.Grounded)
            {
                // Handled by the server as fall damage via LastLandingImpact.
                body.LastLandingImpact = impact;
            }
        }
        else
        {
            body.Grounded = false;
        }

        next = Geo.ClampToMap(next);
        body.Position = next;
    }

    /// <summary>Ray vs player capsule. Returns true on a hit and reports distance and hit zone.</summary>
    public static bool RayHitPlayer(Vector3 origin, Vector3 dir, float maxDist,
        Vector3 feet, float height, float radius, out float distance, out HitZone zone)
    {
        distance = float.MaxValue;
        zone = HitZone.Body;
        bool hit = false;

        // Head sphere
        Vector3 head = new(feet.X, feet.Y + height - 0.22f, feet.Z);
        if (RaySphere(origin, dir, head, 0.26f, out float headT) && headT <= maxDist)
        {
            distance = headT;
            zone = HitZone.Head;
            hit = true;
        }

        // Vertical cylinder for torso + legs
        float top = feet.Y + height - 0.42f;
        float bottom = feet.Y + 0.05f;
        float t = RayCylinderXZ(origin, dir, new Vector2(feet.X, feet.Z), radius + 0.08f, maxDist);
        if (t >= 0f && t <= maxDist)
        {
            float y = origin.Y + dir.Y * t;
            if (y >= bottom && y <= top)
            {
                if (t < distance)
                {
                    distance = t;
                    zone = y < feet.Y + 0.85f ? HitZone.Legs : HitZone.Body;
                    hit = true;
                }
            }
        }

        return hit;
    }

    public static bool RaySphere(Vector3 origin, Vector3 dir, Vector3 center, float radius, out float t)
    {
        Vector3 oc = origin - center;
        float b = Vector3.Dot(oc, dir);
        float c = Vector3.Dot(oc, oc) - radius * radius;
        float disc = b * b - c;
        if (disc < 0f)
        {
            t = -1f;
            return false;
        }
        float sq = MathF.Sqrt(disc);
        t = -b - sq;
        if (t < 0f) t = -b + sq;
        return t >= 0f;
    }

    /// <summary>2D (XZ) ray vs circle. Returns distance along the ray or -1.</summary>
    public static float RayCylinderXZ(Vector3 origin, Vector3 dir, Vector2 center, float radius, float maxDist)
    {
        Vector2 o = new(origin.X, origin.Z);
        Vector2 d = new(dir.X, dir.Z);
        float a = Vector2.Dot(d, d);
        if (a < 1e-6f) return -1f;
        Vector2 oc = o - center;
        float b = Vector2.Dot(oc, d);
        float c = Vector2.Dot(oc, oc) - radius * radius;
        float disc = b * b - a * c;
        if (disc < 0f) return -1f;
        float sq = MathF.Sqrt(disc);
        float t1 = (-b - sq) / a;
        float t2 = (-b + sq) / a;
        float t = t1 >= 0f ? t1 : t2;
        if (t < 0f || t > maxDist) return -1f;
        return t;
    }

    /// <summary>Armor soaks 60% of incoming damage until it breaks.</summary>
    public static float ApplyArmor(ref int armor, float damage)
    {
        if (armor <= 0) return damage;
        float absorbed = MathF.Min(armor, damage * 0.6f);
        armor = (int)MathF.Max(0f, armor - absorbed);
        return damage - absorbed;
    }

    public static int FallDamage(float impactSpeed)
    {
        if (impactSpeed < 17f) return 0;
        return (int)MathF.Round((impactSpeed - 17f) * 4.5f);
    }

    /// <summary>Spreads a direction by a cone angle in degrees (deterministic given the rng).</summary>
    public static Vector3 ApplySpread(Vector3 dir, float spreadDeg, ref Rng rng)
    {
        if (spreadDeg <= 0.001f) return dir;
        float yaw = MathF.Atan2(dir.X, -dir.Z);
        float pitch = MathF.Asin(Math.Clamp(-dir.Y, -1f, 1f));
        float spreadRad = spreadDeg * MathF.PI / 180f;
        float angle = rng.Range(0f, MathF.Tau);
        float radius = MathF.Sqrt(rng.NextFloat()) * spreadRad;
        yaw += MathF.Cos(angle) * radius;
        pitch += MathF.Sin(angle) * radius;
        float cp = MathF.Cos(pitch);
        return new Vector3(MathF.Sin(yaw) * cp, -MathF.Sin(pitch), -MathF.Cos(yaw) * cp);
    }
}
