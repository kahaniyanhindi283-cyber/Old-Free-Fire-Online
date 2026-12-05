namespace FFO.Shared;

public enum ItemRarity
{
    Common = 0,
    Rare = 1,
    Epic = 2,
    Legendary = 3,
}

public enum AbilityKind
{
    None = 0,
    MoveSpeed = 1,
    HealthRegen = 2,
    ReloadSpeed = 3,
    ArmorOnLanding = 4,
    AmmoCapacity = 5,
    HealSpeed = 6,
    JumpHeight = 7,
    ZoneResistance = 8,
    SwapSpeed = 9,
    SwimSpeed = 10,
    FallProtection = 11,
    LootSpeed = 12,
    VehicleRepair = 13,
}

public static class RarityInfo
{
    public static string Label(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Rare => "Rare",
        ItemRarity.Epic => "Epic",
        ItemRarity.Legendary => "Legendary",
        _ => "Common",
    };

    public static uint Color(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Rare => 0x4FA3D1FF,
        ItemRarity.Epic => 0xB45FD1FF,
        ItemRarity.Legendary => 0xF0B429FF,
        _ => 0xB8C2CCFF,
    };
}

public sealed class CharacterDef
{
    public string Id;
    public string Name;
    public ItemRarity Rarity;
    public string AbilityName;
    public string AbilityDesc;
    public AbilityKind Ability;
    public float AbilityValue;
    public uint SkinColor;
    public uint ShirtColor;
    public uint PantsColor;
    public uint HairColor;
    public int Price;
    public string Currency = "coins";
    public bool Starter;
}

public sealed class BundleDef
{
    public string Id;
    public string Name;
    public ItemRarity Rarity;
    public uint HeadColor;
    public uint ShirtColor;
    public uint PantsColor;
    public uint ShoesColor;
    public int Price;
    public string Currency = "coins";
    public bool Starter;
}

public sealed class PetDef
{
    public string Id;
    public string Name;
    public ItemRarity Rarity;
    public string AbilityName;
    public string AbilityDesc;
    public AbilityKind Ability;
    public float AbilityValue;
    public uint BodyColor;
    public uint AccentColor;
    public int Price;
    public string Currency = "coins";
    public bool Starter;
}

public sealed class VehicleDef
{
    public string Id;
    public string Name;
    public string Kind;          // "jeep" | "car" | "bike" | "truck"
    public float MaxSpeed;
    public float Acceleration;
    public float TurnRate;
    public int Health;
    public int Seats;
    public uint Color;
    public int Price;
    public string Currency = "coins";
}

public sealed class SkinDef
{
    public string Id;
    public string Name;
    public string TargetId;      // weapon id or vehicle kind
    public ItemRarity Rarity;
    public uint Color;
    public int Price;
    public string Currency = "coins";
}

public sealed class CosmeticDef
{
    public string Id;
    public string Name;
    public string Category;      // "emote" | "backpack" | "parachute" | "profile"
    public ItemRarity Rarity;
    public uint Color;
    public int Price;
    public string Currency = "coins";
    public bool Starter;
}

public sealed class LootBoxDef
{
    public string Id;
    public string Name;
    public ItemRarity Rarity;
    public int Price;
    public string Currency = "diamonds";
    public string[] Pool;
}

/// <summary>
/// Every cosmetic and vehicle in the game. All names, colours and abilities are
/// original creations for this fan-inspired project.
/// </summary>
public static class Catalog
{
    public static readonly List<CharacterDef> Characters = new()
    {
        new CharacterDef { Id = "char_kade", Name = "Kade", Rarity = ItemRarity.Common, AbilityName = "Trailblazer",
            AbilityDesc = "+5% movement speed", Ability = AbilityKind.MoveSpeed, AbilityValue = 0.05f,
            SkinColor = 0xE0B08AFF, ShirtColor = 0x3E5C4BFF, PantsColor = 0x2C3A46FF, HairColor = 0x241C18FF, Starter = true },
        new CharacterDef { Id = "char_nova", Name = "Nova", Rarity = ItemRarity.Common, AbilityName = "Field Medic",
            AbilityDesc = "+12% healing speed", Ability = AbilityKind.HealSpeed, AbilityValue = 0.12f,
            SkinColor = 0xC98D68FF, ShirtColor = 0x7A3E3EFF, PantsColor = 0x35404AFF, HairColor = 0x1B1512FF, Starter = true },
        new CharacterDef { Id = "char_riva", Name = "Riva", Rarity = ItemRarity.Rare, AbilityName = "Quick Hands",
            AbilityDesc = "-15% reload time", Ability = AbilityKind.ReloadSpeed, AbilityValue = 0.15f,
            SkinColor = 0xB87A55FF, ShirtColor = 0x2F4858FF, PantsColor = 0x22303AFF, HairColor = 0x3A2418FF, Price = 3200 },
        new CharacterDef { Id = "char_bruno", Name = "Bruno", Rarity = ItemRarity.Rare, AbilityName = "Iron Lungs",
            AbilityDesc = "+8% sprint speed", Ability = AbilityKind.MoveSpeed, AbilityValue = 0.08f,
            SkinColor = 0x8E5A3AFF, ShirtColor = 0x4A2F2AFF, PantsColor = 0x2A2622FF, HairColor = 0x120E0CFF, Price = 3600 },
        new CharacterDef { Id = "char_tala", Name = "Tala", Rarity = ItemRarity.Rare, AbilityName = "Scavenger",
            AbilityDesc = "+20% ammo capacity", Ability = AbilityKind.AmmoCapacity, AbilityValue = 0.2f,
            SkinColor = 0xD6A57EFF, ShirtColor = 0x3A6B5AFF, PantsColor = 0x2B3A33FF, HairColor = 0x2A1B12FF, Price = 4200 },
        new CharacterDef { Id = "char_kepler", Name = "Kepler", Rarity = ItemRarity.Epic, AbilityName = "Drop Shield",
            AbilityDesc = "Gain 30 armor on landing", Ability = AbilityKind.ArmorOnLanding, AbilityValue = 30f,
            SkinColor = 0xE8C39EFF, ShirtColor = 0x394B6BFF, PantsColor = 0x232B3AFF, HairColor = 0x6B4A2AFF, Price = 6000 },
        new CharacterDef { Id = "char_mireya", Name = "Mireya", Rarity = ItemRarity.Epic, AbilityName = "Second Wind",
            AbilityDesc = "+0.6 HP/s regeneration", Ability = AbilityKind.HealthRegen, AbilityValue = 0.6f,
            SkinColor = 0xC08662FF, ShirtColor = 0x6B2F4AFF, PantsColor = 0x30222EFF, HairColor = 0x1A1014FF, Price = 6400 },
        new CharacterDef { Id = "char_otto", Name = "Otto", Rarity = ItemRarity.Epic, AbilityName = "Sure Grip",
            AbilityDesc = "-25% fall damage", Ability = AbilityKind.FallProtection, AbilityValue = 0.25f,
            SkinColor = 0xD9B08CFF, ShirtColor = 0x4F5B33FF, PantsColor = 0x2E3522FF, HairColor = 0x3B2A1AFF, Price = 6800 },
        new CharacterDef { Id = "char_sable", Name = "Sable", Rarity = ItemRarity.Legendary, AbilityName = "Nightfall",
            AbilityDesc = "+10% movement speed, -10% zone damage", Ability = AbilityKind.ZoneResistance, AbilityValue = 0.1f,
            SkinColor = 0x8A5F45FF, ShirtColor = 0x1E1E28FF, PantsColor = 0x14141CFF, HairColor = 0x0D0D12FF, Price = 90, Currency = "diamonds" },
        new CharacterDef { Id = "char_yara", Name = "Yara", Rarity = ItemRarity.Legendary, AbilityName = "Tidecaller",
            AbilityDesc = "+25% swim speed, +0.4 HP/s in water", Ability = AbilityKind.SwimSpeed, AbilityValue = 0.25f,
            SkinColor = 0xA9714EFF, ShirtColor = 0x1F5566FF, PantsColor = 0x173B47FF, HairColor = 0x2B1A12FF, Price = 110, Currency = "diamonds" },
        new CharacterDef { Id = "char_juno", Name = "Juno", Rarity = ItemRarity.Legendary, AbilityName = "Loot Sense",
            AbilityDesc = "+30% pickup speed", Ability = AbilityKind.LootSpeed, AbilityValue = 0.3f,
            SkinColor = 0xEBC6A4FF, ShirtColor = 0x6E5A2AFF, PantsColor = 0x3A3020FF, HairColor = 0x8A6A3AFF, Price = 120, Currency = "diamonds" },
        new CharacterDef { Id = "char_vex", Name = "Vex", Rarity = ItemRarity.Legendary, AbilityName = "Wrenchhand",
            AbilityDesc = "+40% vehicle repair speed", Ability = AbilityKind.VehicleRepair, AbilityValue = 0.4f,
            SkinColor = 0x9A6A4CFF, ShirtColor = 0x5A2E2EFF, PantsColor = 0x2A2020FF, HairColor = 0x14100EFF, Price = 140, Currency = "diamonds" },
    };

    public static readonly List<BundleDef> Bundles = new()
    {
        new BundleDef { Id = "bundle_recruit", Name = "Field Recruit", Rarity = ItemRarity.Common, Starter = true,
            HeadColor = 0x3E5C4BFF, ShirtColor = 0x3E5C4BFF, PantsColor = 0x2C3A46FF, ShoesColor = 0x1E252CFF },
        new BundleDef { Id = "bundle_medic", Name = "Field Medic", Rarity = ItemRarity.Common, Starter = true,
            HeadColor = 0xD8D8D8FF, ShirtColor = 0x7A3E3EFF, PantsColor = 0x35404AFF, ShoesColor = 0x22282EFF },
        new BundleDef { Id = "bundle_desert", Name = "Desert Runner", Rarity = ItemRarity.Common, Price = 1800,
            HeadColor = 0xC2A26BFF, ShirtColor = 0xB89A6AFF, PantsColor = 0x8A7346FF, ShoesColor = 0x4A3B22FF },
        new BundleDef { Id = "bundle_urban", Name = "Urban Scout", Rarity = ItemRarity.Common, Price = 2200,
            HeadColor = 0x4A4F58FF, ShirtColor = 0x5A6068FF, PantsColor = 0x2F3439FF, ShoesColor = 0x1C2024FF },
        new BundleDef { Id = "bundle_jungle", Name = "Jungle Ghost", Rarity = ItemRarity.Rare, Price = 4200,
            HeadColor = 0x35523AFF, ShirtColor = 0x2C4A32FF, PantsColor = 0x223A28FF, ShoesColor = 0x18251AFF },
        new BundleDef { Id = "bundle_swat", Name = "Tactical Ops", Rarity = ItemRarity.Rare, Price = 4800,
            HeadColor = 0x2B3038FF, ShirtColor = 0x333A44FF, PantsColor = 0x242A32FF, ShoesColor = 0x14181DFF },
        new BundleDef { Id = "bundle_rider", Name = "Highway Rider", Rarity = ItemRarity.Rare, Price = 5200,
            HeadColor = 0x1A1A1AFF, ShirtColor = 0x7A2E2EFF, PantsColor = 0x1F2228FF, ShoesColor = 0x101214FF },
        new BundleDef { Id = "bundle_coast", Name = "Coastal Guard", Rarity = ItemRarity.Rare, Price = 5600,
            HeadColor = 0xD9C8A8FF, ShirtColor = 0x2E6B8AFF, PantsColor = 0x1F4A5EFF, ShoesColor = 0x14262EFF },
        new BundleDef { Id = "bundle_ember", Name = "Ember Vanguard", Rarity = ItemRarity.Epic, Price = 7800,
            HeadColor = 0x3A201AFF, ShirtColor = 0xA8412AFF, PantsColor = 0x2A1A18FF, ShoesColor = 0x1A100EFF },
        new BundleDef { Id = "bundle_glacier", Name = "Glacier Wolf", Rarity = ItemRarity.Epic, Price = 8200,
            HeadColor = 0xDCE8F0FF, ShirtColor = 0x8FB8D1FF, PantsColor = 0x4A6B80FF, ShoesColor = 0x2A3A44FF },
        new BundleDef { Id = "bundle_void", Name = "Void Circuit", Rarity = ItemRarity.Epic, Price = 8600,
            HeadColor = 0x1A1424FF, ShirtColor = 0x3A2A5AFF, PantsColor = 0x241A38FF, ShoesColor = 0x14101EFF },
        new BundleDef { Id = "bundle_gold", Name = "Golden Ace", Rarity = ItemRarity.Epic, Price = 9500,
            HeadColor = 0xF0C24AFF, ShirtColor = 0xD9A32EFF, PantsColor = 0x6B4A18FF, ShoesColor = 0x3A2810FF },
        new BundleDef { Id = "bundle_reaper", Name = "Night Reaper", Rarity = ItemRarity.Legendary, Price = 120, Currency = "diamonds",
            HeadColor = 0x0F0F14FF, ShirtColor = 0x1C1C26FF, PantsColor = 0x101018FF, ShoesColor = 0x08080CFF },
        new BundleDef { Id = "bundle_phoenix", Name = "Phoenix Flame", Rarity = ItemRarity.Legendary, Price = 140, Currency = "diamonds",
            HeadColor = 0xF07A2AFF, ShirtColor = 0xE04A2AFF, PantsColor = 0x6B2418FF, ShoesColor = 0x3A140EFF },
        new BundleDef { Id = "bundle_cryo", Name = "Cryo Sentinel", Rarity = ItemRarity.Legendary, Price = 150, Currency = "diamonds",
            HeadColor = 0x9AE8F0FF, ShirtColor = 0x3AA8C2FF, PantsColor = 0x1F5E70FF, ShoesColor = 0x143A44FF },
        new BundleDef { Id = "bundle_classic", Name = "Classic 2018", Rarity = ItemRarity.Legendary, Price = 180, Currency = "diamonds",
            HeadColor = 0xC23B3BFF, ShirtColor = 0x2B5FA8FF, PantsColor = 0x1F3A5EFF, ShoesColor = 0x141F2EFF },
    };

    public static readonly List<PetDef> Pets = new()
    {
        new PetDef { Id = "pet_fox", Name = "Cinder Fox", Rarity = ItemRarity.Common, AbilityName = "Warm Paws",
            AbilityDesc = "+0.3 HP/s regeneration", Ability = AbilityKind.HealthRegen, AbilityValue = 0.3f,
            BodyColor = 0xD97A3AFF, AccentColor = 0xFFE0C0FF, Starter = true },
        new PetDef { Id = "pet_crow", Name = "Dusk Crow", Rarity = ItemRarity.Rare, AbilityName = "Sharp Eye",
            AbilityDesc = "+10% pickup speed", Ability = AbilityKind.LootSpeed, AbilityValue = 0.1f,
            BodyColor = 0x2A2A34FF, AccentColor = 0x6A6A7AFF, Price = 2600 },
        new PetDef { Id = "pet_hound", Name = "Rust Hound", Rarity = ItemRarity.Rare, AbilityName = "Long Stride",
            AbilityDesc = "+3% movement speed", Ability = AbilityKind.MoveSpeed, AbilityValue = 0.03f,
            BodyColor = 0x8A6A4AFF, AccentColor = 0x4A3424FF, Price = 3000 },
        new PetDef { Id = "pet_otter", Name = "River Otter", Rarity = ItemRarity.Rare, AbilityName = "Waterborne",
            AbilityDesc = "+15% swim speed", Ability = AbilityKind.SwimSpeed, AbilityValue = 0.15f,
            BodyColor = 0x6B4A32FF, AccentColor = 0xC2A27AFF, Price = 3200 },
        new PetDef { Id = "pet_owl", Name = "Frost Owl", Rarity = ItemRarity.Epic, AbilityName = "Steady Aim",
            AbilityDesc = "-10% reload time", Ability = AbilityKind.ReloadSpeed, AbilityValue = 0.1f,
            BodyColor = 0xDCE8F0FF, AccentColor = 0x8FA8C2FF, Price = 5400 },
        new PetDef { Id = "pet_boar", Name = "Iron Boar", Rarity = ItemRarity.Epic, AbilityName = "Thick Hide",
            AbilityDesc = "-20% fall damage", Ability = AbilityKind.FallProtection, AbilityValue = 0.2f,
            BodyColor = 0x5A4A3AFF, AccentColor = 0x2E241CFF, Price = 5800 },
        new PetDef { Id = "pet_wisp", Name = "Ember Wisp", Rarity = ItemRarity.Epic, AbilityName = "Kindled",
            AbilityDesc = "+0.8 HP/s regeneration", Ability = AbilityKind.HealthRegen, AbilityValue = 0.8f,
            BodyColor = 0xF0A040FF, AccentColor = 0xFFE8A0FF, Price = 6200 },
        new PetDef { Id = "pet_drake", Name = "Ash Drake", Rarity = ItemRarity.Legendary, AbilityName = "Drake Blood",
            AbilityDesc = "+40 armor on landing", Ability = AbilityKind.ArmorOnLanding, AbilityValue = 40f,
            BodyColor = 0x3A2A3AFF, AccentColor = 0xC23B3BFF, Price = 130, Currency = "diamonds" },
        new PetDef { Id = "pet_lion", Name = "Sun Lion", Rarity = ItemRarity.Legendary, AbilityName = "Pride",
            AbilityDesc = "+7% movement speed", Ability = AbilityKind.MoveSpeed, AbilityValue = 0.07f,
            BodyColor = 0xE0A83AFF, AccentColor = 0x8A5A18FF, Price = 150, Currency = "diamonds" },
        new PetDef { Id = "pet_serpent", Name = "Void Serpent", Rarity = ItemRarity.Legendary, AbilityName = "Venom Ward",
            AbilityDesc = "-25% zone damage", Ability = AbilityKind.ZoneResistance, AbilityValue = 0.25f,
            BodyColor = 0x2A3A2AFF, AccentColor = 0x6AC28AFF, Price = 160, Currency = "diamonds" },
    };

    public static readonly List<VehicleDef> Vehicles = new()
    {
        new VehicleDef { Id = "veh_jeep", Name = "Trail Jeep", Kind = "jeep", MaxSpeed = 24f, Acceleration = 9f, TurnRate = 70f, Health = 320, Seats = 4, Color = 0x4F6B4AFF, Price = 0 },
        new VehicleDef { Id = "veh_car", Name = "City Hatch", Kind = "car", MaxSpeed = 29f, Acceleration = 11f, TurnRate = 80f, Health = 260, Seats = 4, Color = 0xB23A3AFF, Price = 4200 },
        new VehicleDef { Id = "veh_bike", Name = "Dirt Bike", Kind = "bike", MaxSpeed = 32f, Acceleration = 14f, TurnRate = 110f, Health = 160, Seats = 2, Color = 0x2E3A44FF, Price = 3600 },
        new VehicleDef { Id = "veh_truck", Name = "Monster Truck", Kind = "truck", MaxSpeed = 21f, Acceleration = 7f, TurnRate = 55f, Health = 460, Seats = 4, Color = 0x6B5A2AFF, Price = 6400 },
    };

    public static readonly List<SkinDef> WeaponSkins = new()
    {
        new SkinDef { Id = "wskin_viper_ember", Name = "Viper Ember", TargetId = "viper_ar", Rarity = ItemRarity.Rare, Color = 0xE0602AFF, Price = 1400 },
        new SkinDef { Id = "wskin_viper_frost", Name = "Viper Frost", TargetId = "viper_ar", Rarity = ItemRarity.Epic, Color = 0x6AC2E0FF, Price = 3200 },
        new SkinDef { Id = "wskin_viper_gold", Name = "Viper Gold", TargetId = "viper_ar", Rarity = ItemRarity.Legendary, Color = 0xF0C24AFF, Price = 90, Currency = "diamonds" },
        new SkinDef { Id = "wskin_hornet_urban", Name = "Hornet Urban", TargetId = "hornet_smg", Rarity = ItemRarity.Rare, Color = 0x5A6068FF, Price = 1200 },
        new SkinDef { Id = "wskin_hornet_toxic", Name = "Hornet Toxic", TargetId = "hornet_smg", Rarity = ItemRarity.Epic, Color = 0x8AE04AFF, Price = 3000 },
        new SkinDef { Id = "wskin_breaker_rust", Name = "Breaker Rust", TargetId = "breaker_sg", Rarity = ItemRarity.Rare, Color = 0x8A5A2AFF, Price = 1300 },
        new SkinDef { Id = "wskin_breaker_obsidian", Name = "Breaker Obsidian", TargetId = "breaker_sg", Rarity = ItemRarity.Legendary, Color = 0x1A1A22FF, Price = 100, Currency = "diamonds" },
        new SkinDef { Id = "wskin_lancer_desert", Name = "Lancer Desert", TargetId = "lancer_dmr", Rarity = ItemRarity.Rare, Color = 0xC2A26BFF, Price = 1500 },
        new SkinDef { Id = "wskin_lancer_night", Name = "Lancer Night", TargetId = "lancer_dmr", Rarity = ItemRarity.Epic, Color = 0x2A2E3AFF, Price = 3400 },
        new SkinDef { Id = "wskin_talon_ivory", Name = "Talon Ivory", TargetId = "talon_sr", Rarity = ItemRarity.Epic, Color = 0xE8E0D0FF, Price = 3800 },
        new SkinDef { Id = "wskin_talon_crimson", Name = "Talon Crimson", TargetId = "talon_sr", Rarity = ItemRarity.Legendary, Color = 0xB22A2AFF, Price = 110, Currency = "diamonds" },
        new SkinDef { Id = "wskin_sidewinder_chrome", Name = "Sidewinder Chrome", TargetId = "sidewinder_pistol", Rarity = ItemRarity.Rare, Color = 0xC8D0D8FF, Price = 900 },
        new SkinDef { Id = "wskin_sidewinder_rose", Name = "Sidewinder Rose", TargetId = "sidewinder_pistol", Rarity = ItemRarity.Epic, Color = 0xE07A9AFF, Price = 2400 },
        new SkinDef { Id = "wskin_pike_steel", Name = "Pike Steel", TargetId = "pike_melee", Rarity = ItemRarity.Common, Color = 0xA8B0B8FF, Price = 600 },
        new SkinDef { Id = "wskin_pike_blood", Name = "Pike Blood", TargetId = "pike_melee", Rarity = ItemRarity.Rare, Color = 0x8A2A2AFF, Price = 1100 },
        new SkinDef { Id = "wskin_striker_forest", Name = "Striker Forest", TargetId = "striker_lmg", Rarity = ItemRarity.Epic, Color = 0x3A6B4AFF, Price = 3600 },
    };

    public static readonly List<SkinDef> VehicleSkins = new()
    {
        new SkinDef { Id = "vskin_jeep_desert", Name = "Jeep Desert", TargetId = "jeep", Rarity = ItemRarity.Rare, Color = 0xC2A26BFF, Price = 1600 },
        new SkinDef { Id = "vskin_jeep_urban", Name = "Jeep Urban", TargetId = "jeep", Rarity = ItemRarity.Epic, Color = 0x4A4F58FF, Price = 3200 },
        new SkinDef { Id = "vskin_car_gold", Name = "Hatch Gold", TargetId = "car", Rarity = ItemRarity.Legendary, Color = 0xF0C24AFF, Price = 100, Currency = "diamonds" },
        new SkinDef { Id = "vskin_car_mint", Name = "Hatch Mint", TargetId = "car", Rarity = ItemRarity.Rare, Color = 0x7AD1A8FF, Price = 1500 },
        new SkinDef { Id = "vskin_bike_flame", Name = "Bike Flame", TargetId = "bike", Rarity = ItemRarity.Epic, Color = 0xE0602AFF, Price = 3000 },
        new SkinDef { Id = "vskin_bike_night", Name = "Bike Night", TargetId = "bike", Rarity = ItemRarity.Rare, Color = 0x1E1E28FF, Price = 1400 },
        new SkinDef { Id = "vskin_truck_camo", Name = "Truck Camo", TargetId = "truck", Rarity = ItemRarity.Epic, Color = 0x4A5B3AFF, Price = 3600 },
        new SkinDef { Id = "vskin_truck_rust", Name = "Truck Rust", TargetId = "truck", Rarity = ItemRarity.Rare, Color = 0x8A5A2AFF, Price = 1800 },
        new SkinDef { Id = "vskin_jeep_snow", Name = "Jeep Snow", TargetId = "jeep", Rarity = ItemRarity.Epic, Color = 0xDCE8F0FF, Price = 3400 },
        new SkinDef { Id = "vskin_car_shadow", Name = "Hatch Shadow", TargetId = "car", Rarity = ItemRarity.Legendary, Color = 0x101018FF, Price = 120, Currency = "diamonds" },
    };

    public static readonly List<CosmeticDef> Emotes = new()
    {
        new CosmeticDef { Id = "emote_wave", Name = "Wave", Category = "emote", Rarity = ItemRarity.Common, Color = 0xFFFFFFFF, Starter = true },
        new CosmeticDef { Id = "emote_salute", Name = "Salute", Category = "emote", Rarity = ItemRarity.Common, Color = 0xFFFFFFFF, Price = 700 },
        new CosmeticDef { Id = "emote_dance", Name = "Victory Dance", Category = "emote", Rarity = ItemRarity.Rare, Color = 0xFFFFFFFF, Price = 1600 },
        new CosmeticDef { Id = "emote_taunt", Name = "Come On", Category = "emote", Rarity = ItemRarity.Rare, Color = 0xFFFFFFFF, Price = 1800 },
        new CosmeticDef { Id = "emote_pushup", Name = "Push Ups", Category = "emote", Rarity = ItemRarity.Epic, Color = 0xFFFFFFFF, Price = 2800 },
        new CosmeticDef { Id = "emote_spin", Name = "Gun Spin", Category = "emote", Rarity = ItemRarity.Epic, Color = 0xFFFFFFFF, Price = 3000 },
        new CosmeticDef { Id = "emote_robot", Name = "Robot", Category = "emote", Rarity = ItemRarity.Epic, Color = 0xFFFFFFFF, Price = 3200 },
        new CosmeticDef { Id = "emote_cheer", Name = "Crowd Cheer", Category = "emote", Rarity = ItemRarity.Rare, Color = 0xFFFFFFFF, Price = 1900 },
        new CosmeticDef { Id = "emote_facepalm", Name = "Facepalm", Category = "emote", Rarity = ItemRarity.Common, Color = 0xFFFFFFFF, Price = 800 },
        new CosmeticDef { Id = "emote_throne", Name = "Golden Throne", Category = "emote", Rarity = ItemRarity.Legendary, Color = 0xF0C24AFF, Price = 90, Currency = "diamonds" },
        new CosmeticDef { Id = "emote_fireworks", Name = "Fireworks", Category = "emote", Rarity = ItemRarity.Legendary, Color = 0xE0602AFF, Price = 100, Currency = "diamonds" },
        new CosmeticDef { Id = "emote_bow", Name = "Take a Bow", Category = "emote", Rarity = ItemRarity.Rare, Color = 0xFFFFFFFF, Price = 1700 },
    };

    public static readonly List<CosmeticDef> Backpacks = new()
    {
        new CosmeticDef { Id = "bp_scout", Name = "Scout Pack", Category = "backpack", Rarity = ItemRarity.Common, Color = 0x3E5C4BFF, Starter = true },
        new CosmeticDef { Id = "bp_field", Name = "Field Rucksack", Category = "backpack", Rarity = ItemRarity.Common, Color = 0x6B5A3AFF, Price = 900 },
        new CosmeticDef { Id = "bp_tactical", Name = "Tactical Pack", Category = "backpack", Rarity = ItemRarity.Rare, Color = 0x2E3A44FF, Price = 1900 },
        new CosmeticDef { Id = "bp_medic", Name = "Medic Satchel", Category = "backpack", Rarity = ItemRarity.Rare, Color = 0xD8D8D8FF, Price = 2100 },
        new CosmeticDef { Id = "bp_glacier", Name = "Glacier Pack", Category = "backpack", Rarity = ItemRarity.Epic, Color = 0x8FB8D1FF, Price = 3300 },
        new CosmeticDef { Id = "bp_ember", Name = "Ember Pack", Category = "backpack", Rarity = ItemRarity.Epic, Color = 0xA8412AFF, Price = 3500 },
        new CosmeticDef { Id = "bp_dragon", Name = "Dragon Wing Pack", Category = "backpack", Rarity = ItemRarity.Legendary, Color = 0xB22A2AFF, Price = 95, Currency = "diamonds" },
        new CosmeticDef { Id = "bp_void", Name = "Void Capsule", Category = "backpack", Rarity = ItemRarity.Legendary, Color = 0x3A2A5AFF, Price = 105, Currency = "diamonds" },
    };

    public static readonly List<CosmeticDef> Parachutes = new()
    {
        new CosmeticDef { Id = "para_classic", Name = "Classic Chute", Category = "parachute", Rarity = ItemRarity.Common, Color = 0x3E5C4BFF, Starter = true },
        new CosmeticDef { Id = "para_desert", Name = "Desert Chute", Category = "parachute", Rarity = ItemRarity.Common, Color = 0xC2A26BFF, Price = 1000 },
        new CosmeticDef { Id = "para_ocean", Name = "Ocean Chute", Category = "parachute", Rarity = ItemRarity.Rare, Color = 0x2E6B8AFF, Price = 2200 },
        new CosmeticDef { Id = "para_flame", Name = "Flame Chute", Category = "parachute", Rarity = ItemRarity.Epic, Color = 0xE0602AFF, Price = 3600 },
        new CosmeticDef { Id = "para_gold", Name = "Golden Chute", Category = "parachute", Rarity = ItemRarity.Legendary, Color = 0xF0C24AFF, Price = 85, Currency = "diamonds" },
        new CosmeticDef { Id = "para_void", Name = "Void Chute", Category = "parachute", Rarity = ItemRarity.Legendary, Color = 0x3A2A5AFF, Price = 95, Currency = "diamonds" },
    };

    public static readonly List<LootBoxDef> LootBoxes = new()
    {
        new LootBoxDef { Id = "box_bronze", Name = "Bronze Crate", Rarity = ItemRarity.Common, Price = 30,
            Pool = new[] { "bundle_desert", "bundle_urban", "emote_salute", "bp_field", "wskin_pike_steel", "para_desert" } },
        new LootBoxDef { Id = "box_silver", Name = "Silver Crate", Rarity = ItemRarity.Rare, Price = 60,
            Pool = new[] { "bundle_jungle", "bundle_swat", "bundle_rider", "bp_tactical", "bp_medic", "para_ocean", "wskin_viper_ember", "emote_dance" } },
        new LootBoxDef { Id = "box_gold", Name = "Gold Crate", Rarity = ItemRarity.Epic, Price = 120,
            Pool = new[] { "bundle_ember", "bundle_glacier", "bundle_void", "bundle_gold", "bp_glacier", "bp_ember", "para_flame", "wskin_viper_frost", "wskin_talon_ivory", "emote_pushup" } },
        new LootBoxDef { Id = "box_mythic", Name = "Mythic Crate", Rarity = ItemRarity.Legendary, Price = 240,
            Pool = new[] { "bundle_reaper", "bundle_phoenix", "bundle_cryo", "bundle_classic", "bp_dragon", "bp_void", "para_gold", "para_void", "wskin_viper_gold", "wskin_talon_crimson", "emote_throne" } },
        new LootBoxDef { Id = "box_weapon", Name = "Armory Crate", Rarity = ItemRarity.Rare, Price = 70,
            Pool = new[] { "wskin_viper_ember", "wskin_hornet_urban", "wskin_breaker_rust", "wskin_lancer_desert", "wskin_sidewinder_chrome", "wskin_striker_forest", "wskin_viper_frost" } },
        new LootBoxDef { Id = "box_vehicle", Name = "Garage Crate", Rarity = ItemRarity.Epic, Price = 90,
            Pool = new[] { "vskin_jeep_desert", "vskin_jeep_urban", "vskin_car_mint", "vskin_bike_night", "vskin_truck_rust", "vskin_bike_flame" } },
    };

    public static readonly string[] Categories =
    {
        "character", "bundle", "pet", "vehicle", "weapon_skin", "vehicle_skin", "emote", "backpack", "parachute",
    };

    public static IEnumerable<string> AllIds()
    {
        foreach (var c in Characters) yield return c.Id;
        foreach (var b in Bundles) yield return b.Id;
        foreach (var p in Pets) yield return p.Id;
        foreach (var v in Vehicles) yield return v.Id;
        foreach (var s in WeaponSkins) yield return s.Id;
        foreach (var s in VehicleSkins) yield return s.Id;
        foreach (var e in Emotes) yield return e.Id;
        foreach (var b in Backpacks) yield return b.Id;
        foreach (var p in Parachutes) yield return p.Id;
    }

    public static IEnumerable<string> StarterIds()
    {
        foreach (var c in Characters) if (c.Starter) yield return c.Id;
        foreach (var b in Bundles) if (b.Starter) yield return b.Id;
        foreach (var p in Pets) if (p.Starter) yield return p.Id;
        foreach (var v in Vehicles) if (v.Price == 0) yield return v.Id;
        foreach (var e in Emotes) if (e.Starter) yield return e.Id;
        foreach (var b in Backpacks) if (b.Starter) yield return b.Id;
        foreach (var p in Parachutes) if (p.Starter) yield return p.Id;
    }

    public static CharacterDef Character(string id) => Characters.FirstOrDefault(c => c.Id == id);
    public static BundleDef Bundle(string id) => Bundles.FirstOrDefault(c => c.Id == id);
    public static PetDef Pet(string id) => Pets.FirstOrDefault(c => c.Id == id);
    public static VehicleDef Vehicle(string id) => Vehicles.FirstOrDefault(c => c.Id == id);
    public static SkinDef WeaponSkin(string id) => WeaponSkins.FirstOrDefault(c => c.Id == id);
    public static SkinDef VehicleSkin(string id) => VehicleSkins.FirstOrDefault(c => c.Id == id);
    public static CosmeticDef Cosmetic(string id) => Emotes.Concat(Backpacks).Concat(Parachutes).FirstOrDefault(c => c.Id == id);
    public static LootBoxDef LootBox(string id) => LootBoxes.FirstOrDefault(c => c.Id == id);

    public static SkinDef WeaponSkinFor(string weaponId, string skinId)
    {
        var skin = WeaponSkin(skinId);
        return skin != null && skin.TargetId == weaponId ? skin : null;
    }

    public static SkinDef VehicleSkinFor(string kind, string skinId)
    {
        var skin = VehicleSkin(skinId);
        return skin != null && skin.TargetId == kind ? skin : null;
    }

    public static VehicleDef VehicleByKind(string kind) => Vehicles.FirstOrDefault(v => v.Kind == kind) ?? Vehicles[0];

    public static string CategoryOf(string id)
    {
        if (Character(id) != null) return "character";
        if (Bundle(id) != null) return "bundle";
        if (Pet(id) != null) return "pet";
        if (Vehicle(id) != null) return "vehicle";
        if (WeaponSkin(id) != null) return "weapon_skin";
        if (VehicleSkin(id) != null) return "vehicle_skin";
        var cosmetic = Cosmetic(id);
        return cosmetic?.Category ?? "unknown";
    }

    public static string NameOf(string id) =>
        Character(id)?.Name ?? Bundle(id)?.Name ?? Pet(id)?.Name ?? Vehicle(id)?.Name ??
        WeaponSkin(id)?.Name ?? VehicleSkin(id)?.Name ?? Cosmetic(id)?.Name ?? LootBox(id)?.Name ?? id;

    public static ItemRarity RarityOf(string id) =>
        Character(id)?.Rarity ?? Bundle(id)?.Rarity ?? Pet(id)?.Rarity ?? VehicleSkin(id)?.Rarity ??
        WeaponSkin(id)?.Rarity ?? Cosmetic(id)?.Rarity ?? ItemRarity.Common;

    /// <summary>Price + currency of a shop item, or null when the item is not sold directly.</summary>
    public static (int Price, string Currency)? PriceOf(string id)
    {
        var c = Character(id);
        if (c != null && c.Price > 0) return (c.Price, c.Currency);
        var b = Bundle(id);
        if (b != null && b.Price > 0) return (b.Price, b.Currency);
        var p = Pet(id);
        if (p != null && p.Price > 0) return (p.Price, p.Currency);
        var v = Vehicle(id);
        if (v != null && v.Price > 0) return (v.Price, v.Currency);
        var ws = WeaponSkin(id);
        if (ws != null) return (ws.Price, ws.Currency);
        var vs = VehicleSkin(id);
        if (vs != null) return (vs.Price, vs.Currency);
        var cosmetic = Cosmetic(id);
        if (cosmetic != null && cosmetic.Price > 0) return (cosmetic.Price, cosmetic.Currency);
        var box = LootBox(id);
        if (box != null) return (box.Price, box.Currency);
        return null;
    }

    /// <summary>Every item available in the in-game store, newest/highest rarity first.</summary>
    public static List<string> StoreIds()
    {
        var ids = new List<string>();
        foreach (var c in Characters) if (c.Price > 0) ids.Add(c.Id);
        foreach (var b in Bundles) if (b.Price > 0) ids.Add(b.Id);
        foreach (var p in Pets) if (p.Price > 0) ids.Add(p.Id);
        foreach (var v in Vehicles) if (v.Price > 0) ids.Add(v.Id);
        foreach (var s in WeaponSkins) ids.Add(s.Id);
        foreach (var s in VehicleSkins) ids.Add(s.Id);
        foreach (var e in Emotes) if (e.Price > 0) ids.Add(e.Id);
        foreach (var b in Backpacks) if (b.Price > 0) ids.Add(b.Id);
        foreach (var p in Parachutes) if (p.Price > 0) ids.Add(p.Id);
        foreach (var b in LootBoxes) ids.Add(b.Id);
        return ids;
    }

    /// <summary>Friendly display name for any catalog item id.</summary>
    public static string DisplayName(string id) => NameOf(id);

    /// <summary>Flat shop listing with resolved price/rarity/category for the store UI.</summary>
    public static List<StoreEntry> StoreEntries()
    {
        var entries = new List<StoreEntry>();
        foreach (string id in StoreIds())
        {
            var price = PriceOf(id);
            if (price == null) continue;
            var box = LootBox(id);
            string description = box != null
                ? "Loot crate — one guaranteed reward from its pool"
                : CategoryDescription(CategoryOf(id));
            entries.Add(new StoreEntry
            {
                Id = id,
                Name = NameOf(id),
                Category = CategoryOf(id),
                Rarity = RarityInfo.Label(RarityOf(id)),
                Price = price.Value.Price,
                Currency = price.Value.Currency,
                Description = description,
                Color = RarityInfo.Color(RarityOf(id)),
            });
        }
        return entries;
    }

    private static string CategoryDescription(string category) => category switch
    {
        "character" => "Playable character with a unique ability",
        "bundle" => "Full outfit set: head, shirt, pants and shoes",
        "pet" => "Companion that follows you into battle",
        "vehicle" => "Unlocks this vehicle body in the garage",
        "weapon_skin" => "Cosmetic finish for a specific weapon",
        "vehicle_skin" => "Paint job for a specific vehicle",
        "emote" => "Lobby emote",
        "backpack" => "Cosmetic backpack",
        "parachute" => "Parachute canopy pattern",
        _ => "Cosmetic item",
    };
}

/// <summary>Row shown in the in-game store.</summary>
public sealed class StoreEntry
{
    public string Id;
    public string Name;
    public string Category;
    public string Rarity;
    public int Price;
    public string Currency;
    public string Description;
    public uint Color;
}
