using System.Numerics;

namespace TilingPlus.Models;

internal readonly record struct InstanceTransform(
    int Index,
    Vector3 Position,
    Vector2 Scale,
    Vector3 RotationDeg,
    float Opacity,
    float HueShiftTurns,
    bool FlipX,
    int? SourceSlotId,
    bool UseOriginalIfEmpty);
