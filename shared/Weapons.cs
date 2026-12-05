namespace FFO.Shared;

/// <summary>
/// Weapon definition. All names are original to this project.
/// Damage/ballistics are tuned for a 100 HP, 2018-era arcade battle royale feel.
/// </summary>
public readonly struct WeaponDef
{
    public readonly byte Id;
    public readonly string Name;
    public readonly WeaponClass Class;
    public readonly AmmoType Ammo;
    public readonly int Damage;
    public readonly float HeadMultiplier;
    public readonly float LegMultiplier;
    public readonly float RoundsPerMinute;
    public readonly int MagSize;
    public readonly int ReserveStart;
    public readonly float ReloadSeconds;
    public readonly float SpreadDeg;
    public readonly float MovingSpreadDeg;
    public readonly float Range;
    public readonly byte Pellets;
    public readonly float RecoilPerShot;
    public readonly bool Automatic;
    public readonly float FalloffStart;
    public readonly float MinDamageFactor;

    public WeaponDef(byte id, string name, WeaponClass cls, AmmoType ammo, int damage,
        float headMultiplier, float legMultiplier, float rpm, int magSize, int reserveStart,
        float reloadSeconds, float spreadDeg, float movingSpreadDeg, float range, byte pellets,
        float recoilPerShot, bool automatic, float falloffStart = 60f, float minDamageFactor = 0.55f)
    {
        Id = id;
        Name = name;
        Class = cls;
        Ammo = ammo;
        Damage = damage;
        HeadMultiplier = headMultiplier;
        LegMultiplier = legMultiplier;
        RoundsPerMinute = rpm;
        MagSize = magSize;
        ReserveStart = reserveStart;
        ReloadSeconds = reloadSeconds;
        SpreadDeg = spreadDeg;
        MovingSpreadDeg = movingSpreadDeg;
        Range = range;
        Pellets = pellets;
        RecoilPerShot = recoilPerShot;
        Automatic = automatic;
        FalloffStart = falloffStart;
        MinDamageFactor = minDamageFactor;
    }

    public float SecondsBetweenShots => 60f / RoundsPerMinute;

    public bool IsMelee => Class == WeaponClass.Melee;

    /// <summary>Damage after distance falloff, before hit-zone multipliers.</summary>
    public float DamageAtDistance(float distance)
    {
        if (distance <= FalloffStart) return Damage;
        float t = (distance - FalloffStart) / MathF.Max(1f, Range - FalloffStart);
        float factor = Geo.Lerp(1f, MinDamageFactor, t);
        return Damage * factor;
    }

    public float ZoneMultiplier(HitZone zone) => zone switch
    {
        HitZone.Head => HeadMultiplier,
        HitZone.Legs => LegMultiplier,
        _ => 1f,
    };
}

public static class Weapons
{
    /// <summary>Index == Id - 1. Ids are stable across client/server builds.</summary>
    public static readonly WeaponDef[] All =
    {
        new(1, "Hawk-9", WeaponClass.Pistol, AmmoType.Light, 24, 2.0f, 0.9f, 320f, 15, 45, 1.4f, 1.2f, 2.4f, 60f, 1, 0.5f, false),
        new(2, "Viper-45", WeaponClass.Smg, AmmoType.Light, 17, 1.8f, 0.9f, 780f, 30, 90, 1.8f, 1.9f, 3.2f, 55f, 1, 0.35f, true),
        new(3, "Ranger-16", WeaponClass.Rifle, AmmoType.Medium, 27, 2.2f, 0.85f, 600f, 30, 90, 2.1f, 1.1f, 2.8f, 180f, 1, 0.6f, true, 70f, 0.6f),
        new(4, "Titan-762", WeaponClass.Rifle, AmmoType.Heavy, 34, 2.3f, 0.85f, 460f, 20, 60, 2.4f, 1.0f, 2.6f, 210f, 1, 0.85f, true, 80f, 0.65f),
        new(5, "Ghost-12", WeaponClass.Shotgun, AmmoType.Shell, 14, 1.6f, 0.9f, 90f, 6, 24, 2.6f, 5.5f, 6.5f, 26f, 8, 1.2f, false, 12f, 0.25f),
        new(6, "Longbow-98", WeaponClass.Sniper, AmmoType.Sniper, 88, 2.5f, 0.8f, 42f, 5, 20, 3.2f, 0.35f, 4.5f, 320f, 1, 2.2f, false, 200f, 0.85f),
        new(7, "Warden-50", WeaponClass.Lmg, AmmoType.Heavy, 25, 1.8f, 0.85f, 620f, 60, 120, 3.6f, 2.4f, 3.6f, 170f, 1, 0.5f, true, 65f, 0.6f),
        new(8, "Machete", WeaponClass.Melee, AmmoType.None, 46, 1.4f, 0.9f, 110f, 0, 0, 0f, 0f, 0f, 2.6f, 1, 0f, false, 2.6f, 1f),
        new(9, "Skorpion-9", WeaponClass.Smg, AmmoType.Light, 14, 1.7f, 0.9f, 900f, 25, 75, 1.6f, 2.4f, 3.8f, 48f, 1, 0.28f, true),
        new(10, "Falcon-AR", WeaponClass.Rifle, AmmoType.Medium, 23, 2.0f, 0.85f, 700f, 30, 90, 1.9f, 1.4f, 3.0f, 165f, 1, 0.45f, true, 65f, 0.6f),
        new(11, "Breaker-870", WeaponClass.Shotgun, AmmoType.Shell, 11, 1.5f, 0.9f, 130f, 8, 32, 3.0f, 4.6f, 5.6f, 22f, 6, 1.0f, false, 10f, 0.25f),
        new(12, "Verdict-338", WeaponClass.Sniper, AmmoType.Sniper, 74, 2.4f, 0.8f, 60f, 8, 24, 2.8f, 0.6f, 4.0f, 260f, 1, 1.6f, false, 170f, 0.85f),
    };

    public static int Count => All.Length;

    public static WeaponDef Get(byte id)
    {
        if (id < 1 || id > All.Length) return All[0];
        return All[id - 1];
    }

    public static bool IsValid(byte id) => id >= 1 && id <= All.Length;

    public static readonly byte[] FloorLootPool = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };

    public static readonly byte[] RareLootPool = { 3, 4, 6, 7, 10, 12 };

    public static string AmmoName(AmmoType type) => type switch
    {
        AmmoType.Light => "Light",
        AmmoType.Medium => "Medium",
        AmmoType.Heavy => "Heavy",
        AmmoType.Shell => "Shells",
        AmmoType.Sniper => "Sniper",
        _ => "None",
    };
}

/// <summary>Per-player ammo pouches, keyed by ammo type.</summary>
public sealed class AmmoPouch
{
    private readonly int[] _reserve = new int[6];

    public int Get(AmmoType type) => type == AmmoType.None ? 0 : _reserve[(int)type];

    public void Set(AmmoType type, int value)
    {
        if (type == AmmoType.None) return;
        _reserve[(int)type] = Math.Max(0, value);
    }

    public void Add(AmmoType type, int amount)
    {
        if (type == AmmoType.None) return;
        _reserve[(int)type] = Math.Max(0, _reserve[(int)type] + amount);
    }

    public bool TryConsume(AmmoType type, int amount)
    {
        if (type == AmmoType.None) return true;
        if (_reserve[(int)type] < amount) return false;
        _reserve[(int)type] -= amount;
        return true;
    }
}
