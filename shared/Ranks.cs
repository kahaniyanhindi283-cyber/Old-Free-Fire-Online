namespace FFO.Shared;

/// <summary>Competitive ladder. Tiers are original to this project.</summary>
public sealed class RankTier
{
    public readonly string Name;
    public readonly int MinPoints;
    public readonly uint Color;

    public RankTier(string name, int minPoints, uint color)
    {
        Name = name;
        MinPoints = minPoints;
        Color = color;
    }
}

public static class Ranks
{
    public static readonly RankTier[] Tiers =
    {
        new("Rookie", 0, 0x9AA5B1),
        new("Bronze", 300, 0xB0793F),
        new("Silver", 800, 0xC7CDD6),
        new("Gold", 1500, 0xE5B24A),
        new("Platinum", 2400, 0x5FC8C0),
        new("Diamond", 3600, 0x6BA8FF),
        new("Elite", 5000, 0xB07BFF),
        new("Legend", 7000, 0xFF7A45),
    };

    public const int MaxPoints = 9000;

    public static RankTier TierFor(int points)
    {
        RankTier tier = Tiers[0];
        foreach (RankTier t in Tiers)
        {
            if (points >= t.MinPoints) tier = t;
        }
        return tier;
    }

    /// <summary>Rank progress 0..1 inside the current tier (for the lobby progress bar).</summary>
    public static float Progress(int points)
    {
        RankTier tier = TierFor(points);
        int index = Array.IndexOf(Tiers, tier);
        if (index >= Tiers.Length - 1) return 1f;
        int next = Tiers[index + 1].MinPoints;
        return Math.Clamp((points - tier.MinPoints) / (float)(next - tier.MinPoints), 0f, 1f);
    }

    /// <summary>
    /// Placement + kill based points. Winning a full 50 player lobby is worth far more
    /// than a high-kill early exit, matching classic battle royale scoring.
    /// </summary>
    public static int MatchPoints(int placement, int totalPlayers, int kills, MatchMode mode)
    {
        int safeTotal = Math.Max(1, totalPlayers);
        float placementFactor = 1f - Math.Clamp((placement - 1) / (float)safeTotal, 0f, 1f);
        int placementPoints = (int)MathF.Round(90f * placementFactor * placementFactor);
        int killPoints = kills * 18;
        int teamBonus = MatchModes.TeamSize(mode) > 1 && placement <= 3 ? 25 : 0;
        int raw = placementPoints + killPoints + teamBonus;
        return Math.Max(-12, raw - 18);
    }
}
