namespace FFO.Shared;

/// <summary>
/// Tunables shared by the authoritative server and the Godot client.
/// Both sides must use the exact same numbers so client prediction stays in sync.
/// </summary>
public static class GameConstants
{
    public const int ProtocolVersion = 1;

    // --- Networking -------------------------------------------------------
    public const int TickRate = 20;                     // authoritative simulation ticks / second
    public const float TickDelta = 1f / TickRate;
    public const int SnapshotRate = 10;                 // snapshots / second sent to clients
    public const int MaxPacketSize = 1400;
    public const int SessionTimeoutMs = 10000;
    public const float SessionTimeoutSeconds = SessionTimeoutMs / 1000f;
    public const int QueueTimeoutMs = 180000;

    // --- Match rules ------------------------------------------------------
    public const int MaxPlayersPerMatch = 50;
    public const int TeamSizeSolo = 1;
    public const int TeamSizeDuo = 2;
    public const int TeamSizeSquad = 4;
    /// <summary>How long the queue waits for a full 50-player lobby before starting with who is present.</summary>
    public const float QueueFillSeconds = 60f;
    /// <summary>Minimum humans required before a lobby may start early.</summary>
    public const int MinPlayersToStart = 2;
    public const float MatchStartCountdown = 6f;
    public const float PostMatchSeconds = 15f;

    // --- World ------------------------------------------------------------
    public const float MapHalfSize = 1024f;             // world spans [-1024, 1024] on X and Z
    public const float WaterLevel = 0f;
    public const float PlaneAltitude = 420f;
    public const float PlaneSpeed = 105f;
    public const float AutoDeployHeight = 90f;
    public const float ParachuteDeployHeight = 140f;

    // --- Player movement --------------------------------------------------
    public const float PlayerRadius = 0.42f;
    public const float PlayerHeight = 1.8f;
    public const float CrouchHeight = 1.15f;
    public const float ProneHeight = 0.55f;
    public const float WalkSpeed = 5.2f;
    public const float SprintSpeed = 7.1f;
    public const float CrouchSpeed = 2.6f;
    public const float ProneSpeed = 1.2f;
    public const float AimSpeed = 3.2f;
    public const float JumpVelocity = 5.6f;
    public const float Gravity = 19.6f;
    public const float FreeFallGravity = 26f;
    public const float FreeFallMaxSpeed = 62f;
    public const float ParachuteFallSpeed = 7.5f;
    public const float ParachuteForwardSpeed = 13f;
    public const float MaxStepHeight = 0.55f;
    public const float SwimSpeed = 2.4f;

    // --- Health -----------------------------------------------------------
    public const int MaxHealth = 100;
    public const int MaxArmor = 100;
    public const float HealthRegenDelay = 6f;
    public const float ReviveSeconds = 5f;

    // --- Inventory --------------------------------------------------------
    public const int MaxInventoryWeapons = 3;
    public const int MaxBackpackTier = 3;
    public const int AmmoPerPickup = 30;

    // --- Loot -------------------------------------------------------------
    public const int LootSeedBase = 1337;

    // --- Vehicles ---------------------------------------------------------
    public const float VehicleInteractRange = 4.5f;
    public const float VehicleEntrySeconds = 0.35f;
}
