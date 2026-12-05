namespace FFO.Shared;

public enum MatchMode : byte
{
    Solo = 0,
    Duo = 1,
    Squad = 2,
}

public static class MatchModes
{
    public static string Label(MatchMode mode) => mode switch
    {
        MatchMode.Duo => "Duo",
        MatchMode.Squad => "Squad",
        _ => "Solo",
    };

    public static int TeamSize(MatchMode mode) => mode switch
    {
        MatchMode.Duo => GameConstants.TeamSizeDuo,
        MatchMode.Squad => GameConstants.TeamSizeSquad,
        _ => GameConstants.TeamSizeSolo,
    };
}

/// <summary>Lifecycle of a player inside one match.</summary>
public enum PlayerState : byte
{
    InPlane = 0,
    Freefall = 1,
    Parachute = 2,
    Grounded = 3,
    Downed = 4,
    Dead = 5,
    Spectating = 6,
}

public enum WeaponClass : byte
{
    Pistol = 0,
    Smg = 1,
    Rifle = 2,
    Shotgun = 3,
    Sniper = 4,
    Lmg = 5,
    Melee = 6,
}

public enum AmmoType : byte
{
    None = 0,
    Light = 1,
    Medium = 2,
    Heavy = 3,
    Shell = 4,
    Sniper = 5,
}

public enum PickupKind : byte
{
    Weapon = 0,
    Ammo = 1,
    Armor = 2,
    Medkit = 3,
    Helmet = 4,
    Backpack = 5,
}

public enum VehicleKind : byte
{
    Jeep = 0,
    Car = 1,
    Motorcycle = 2,
    MonsterTruck = 3,
}

public enum Rarity : byte
{
    Common = 0,
    Uncommon = 1,
    Rare = 2,
    Epic = 3,
    Legendary = 4,
}

public enum ItemCategory : byte
{
    Character = 0,
    Bundle = 1,
    WeaponSkin = 2,
    VehicleSkin = 3,
    Pet = 4,
    Emote = 5,
    Backpack = 6,
    Parachute = 7,
    LootBox = 8,
}

/// <summary>Held input for one tick. Produced by the client, applied by the server.</summary>
[Flags]
public enum InputButtons : ushort
{
    None = 0,
    Jump = 1 << 0,
    Crouch = 1 << 1,
    Prone = 1 << 2,
    Sprint = 1 << 3,
    Aim = 1 << 4,
    Fire = 1 << 5,
    Reload = 1 << 6,
    Interact = 1 << 7,
    DeployChute = 1 << 8,
    VehicleExit = 1 << 9,
    Heal = 1 << 10,
}

public enum HitZone : byte
{
    Body = 0,
    Head = 1,
    Legs = 2,
}

public static class PlayerFlags
{
    public const byte Alive = 1 << 0;
    public const byte Crouched = 1 << 1;
    public const byte Prone = 1 << 2;
    public const byte Sprinting = 1 << 3;
    public const byte Aiming = 1 << 4;
    public const byte InVehicle = 1 << 5;
    public const byte Reloading = 1 << 6;
    public const byte Chute = 1 << 7;
}

public static class ErrorCodes
{
    public const byte None = 0;
    public const byte BadVersion = 1;
    public const byte BadCredentials = 2;
    public const byte NameTaken = 3;
    public const byte NotAuthenticated = 4;
    public const byte AlreadyInQueue = 5;
    public const byte RoomNotFound = 6;
    public const byte RoomFull = 7;
    public const byte NotRoomHost = 8;
    public const byte NotEnoughPlayers = 9;
    public const byte RateLimited = 10;
    public const byte InsufficientFunds = 11;
    public const byte AlreadyOwned = 12;
    public const byte ServerFull = 13;
    public const byte InvalidRequest = 14;
}
