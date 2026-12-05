using System.Text.Json;
using System.Text.Json.Serialization;

namespace FFO.Shared;

/// <summary>
/// JSON payloads for lobby traffic (accounts, inventory, rooms, parties, results).
/// Realtime gameplay uses the compact binary protocol in Net.cs instead.
/// </summary>
public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Deserialize<T>(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return default;
        try
        {
            return JsonSerializer.Deserialize<T>(text, Options);
        }
        catch (JsonException)
        {
            return default;
        }
    }
}

public sealed class ProfileDto
{
    public long AccountId { get; set; }
    public string Name { get; set; } = "";
    public int Coins { get; set; }
    public int Diamonds { get; set; }
    public int RankPoints { get; set; }
    public string RankName { get; set; } = "Rookie";
    public float RankProgress { get; set; }
    public int Matches { get; set; }
    public int Wins { get; set; }
    public int Kills { get; set; }
    public List<string> Owned { get; set; } = new();
    public LoadoutDto Loadout { get; set; } = new();
    public List<FriendDto> Friends { get; set; } = new();
    public List<MatchHistoryDto> History { get; set; } = new();
}

public sealed class LoadoutDto
{
    public string Character { get; set; } = "ayla";
    public string Bundle { get; set; } = "bundle_field_recruit";
    public string Pet { get; set; } = "";
    public string WeaponSkin { get; set; } = "";
    public string VehicleSkin { get; set; } = "";
    public string Backpack { get; set; } = "";
    public string Parachute { get; set; } = "";
    public string Emote { get; set; } = "";
}

public sealed class FriendDto
{
    public string Name { get; set; } = "";
    public bool Online { get; set; }
    public string Status { get; set; } = "Offline";
    public int RankPoints { get; set; }
}

public sealed class MatchHistoryDto
{
    public string Mode { get; set; } = "Solo";
    public int Placement { get; set; }
    public int Kills { get; set; }
    public int Points { get; set; }
    public long AtUnix { get; set; }
}

public sealed class LobbyMemberDto
{
    public ushort PlayerId { get; set; }
    public long AccountId { get; set; }
    public string Name { get; set; } = "";
    public byte TeamId { get; set; }
    public bool IsHost { get; set; }
    public bool Ready { get; set; }
    public string Character { get; set; } = "";
    public string Bundle { get; set; } = "";
    public string Pet { get; set; } = "";
    public int RankPoints { get; set; }
}

public sealed class RoomStateDto
{
    public string Code { get; set; } = "";
    public string Mode { get; set; } = "Solo";
    public string HostName { get; set; } = "";
    public bool IsHost { get; set; }
    public int Capacity { get; set; } = GameConstants.MaxPlayersPerMatch;
    public List<LobbyMemberDto> Members { get; set; } = new();
}

public sealed class QueueStatusDto
{
    public string Mode { get; set; } = "Solo";
    public int Queued { get; set; }
    public int Capacity { get; set; } = GameConstants.MaxPlayersPerMatch;
    public int SecondsLeft { get; set; }
    public string PartyCode { get; set; } = "";
    public int PartySize { get; set; }
}

public sealed class MatchResultDto
{
    public string MatchId { get; set; } = "";
    public string Mode { get; set; } = "Solo";
    public int Placement { get; set; }
    public int TotalPlayers { get; set; }
    public int Kills { get; set; }
    public int Damage { get; set; }
    public int PointsDelta { get; set; }
    public int CoinsEarned { get; set; }
    public int RankPoints { get; set; }
    public string WinnerName { get; set; } = "";
    public bool Victory { get; set; }
    public int SurvivedSeconds { get; set; }
}

public sealed class StoreItemDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Rarity { get; set; } = "";
    public int Price { get; set; }
    public string Currency { get; set; } = "coins";
    public bool Owned { get; set; }
    public string Description { get; set; } = "";
    public uint Color { get; set; }
}

public sealed class ChatDto
{
    public string From { get; set; } = "";
    public string Text { get; set; } = "";
    public string Channel { get; set; } = "global";
}

public sealed class PartyStateDto
{
    public string Code { get; set; } = "";
    public bool IsLeader { get; set; }
    public List<LobbyMemberDto> Members { get; set; } = new();
}

public sealed class MatchEndDto
{
    public MatchResultDto Result { get; set; } = new();
    public List<LobbyMemberDto> Standings { get; set; } = new();
}

public sealed class ErrorDto
{
    public byte Code { get; set; }
    public string Message { get; set; } = "";
}

public sealed class LootBoxResultDto
{
    public string RewardId { get; set; } = "";
    public string RewardName { get; set; } = "";
}

public sealed class NoticeDto
{
    public string Text { get; set; } = "";
}

/// <summary>One request/response envelope for lobby traffic over the UDP session.</summary>
public sealed class LobbyRequest
{
    public string Type { get; set; } = "";
    public string Name { get; set; } = "";
    public string Password { get; set; } = "";
    public string ItemId { get; set; } = "";
    public string Code { get; set; } = "";
    public string Mode { get; set; } = "";
    public string Text { get; set; } = "";
    public LoadoutDto Loadout { get; set; }
}

public sealed class LobbyEnvelope
{
    public string Type { get; set; } = "";
    public bool Ok { get; set; }
    public string Message { get; set; } = "";
    public string Payload { get; set; } = "";

    public static LobbyEnvelope Make<T>(string type, T payload, bool ok = true, string message = "")
    {
        return new LobbyEnvelope
        {
            Type = type,
            Ok = ok,
            Message = message,
            Payload = payload == null ? "" : Json.Serialize(payload),
        };
    }

    public T Read<T>() => Json.Deserialize<T>(Payload);
}

public sealed class MatchPlayerDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public byte Team { get; set; }
    public string Character { get; set; } = "";
    public string Bundle { get; set; } = "";
    public string Pet { get; set; } = "";
    public string WeaponSkin { get; set; } = "";
    public string Parachute { get; set; } = "";
    public string Backpack { get; set; } = "";
    public string Emote { get; set; } = "";
    public int RankPoints { get; set; }
    public bool Self { get; set; }
}

public sealed class MatchStartDto
{
    public string MatchId { get; set; } = "";
    public string Mode { get; set; } = "Solo";
    public int Seed { get; set; }
    public float Countdown { get; set; }
    public float PlaneStartX { get; set; }
    public float PlaneStartZ { get; set; }
    public float PlaneEndX { get; set; }
    public float PlaneEndZ { get; set; }
    public int TeamSize { get; set; } = 1;
    public List<MatchPlayerDto> Players { get; set; } = new();
}

public sealed class ServerInfoDto
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public int Online { get; set; }
    public int Accounts { get; set; }
    public int Matches { get; set; }
    public int UptimeSeconds { get; set; }
    public bool RegistrationOpen { get; set; } = true;
    public List<QueueStatusDto> Queues { get; set; } = new();
}
