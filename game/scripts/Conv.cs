using Godot;
using NVec3 = System.Numerics.Vector3;

namespace FFO.Client;

/// <summary>
/// The shared simulation uses System.Numerics, while Godot uses its own Vector3/Color.
/// These helpers keep the boundary between the two in one place.
/// </summary>
public static class Conv
{
    public static Vector3 G(NVec3 v) => new(v.X, v.Y, v.Z);

    public static NVec3 S(Vector3 v) => new(v.X, v.Y, v.Z);

    public static NVec3 S(Vector2 v, float y) => new(v.X, y, v.Y);

    /// <summary>Packs 0xRRGGBB (as authored in the shared catalog) into a Godot colour.</summary>
    public static Color Col(uint rgb) => new(
        ((rgb >> 16) & 0xFF) / 255f,
        ((rgb >> 8) & 0xFF) / 255f,
        (rgb & 0xFF) / 255f);

    public static Color Col(uint rgb, float alpha) => Col(rgb) with { A = alpha };
}
