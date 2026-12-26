using System.Numerics;
using TilingPlus.Models;

namespace TilingPlus.Core;

internal readonly record struct TilingFrameParams(
    LayoutStyle Style,
    float ElementScale,
    bool DepthSort,
    bool CenterAlignment,
    float DepthFadeDistance,
    Vector3 WorldRotationDeg,
    bool Billboard,

    int GridCountX,
    int GridCountY,
    int GridCountZ,
    float GridPitchX,
    float GridPitchY,
    float GridPitchZ,
    float StaggerOffset,
    GridPattern GridPattern,

    int CurveCount,
    float CurveShift,
    bool CloseCurve,
    bool AlignToTangent,
    CurveInterpolation CurveInterpolation,
    int ControlPointCount,

    int RingCount,
    float RingRadiusX,
    float RingRadiusY,
    float RingArcAngle,
    float RingStartAngle,
    float RingHelixZ,
    bool RingFaceOutward,

    int ScatterCount,
    int ScatterSeed,
    float ScatterRangeX,
    float ScatterRangeY,
    float ScatterRangeZ,

    bool UseStepTransform,
    float StepScale,
    float StepPosZ,
    Vector3 StepRotationDeg,
    float StepOpacity,
    float StepHueShiftDeg,
    WaveAxis WaveAxis,
    float WaveAmplitude,
    float WaveFrequency,
    float WavePhaseDeg,

    int RandomSeed,
    Vector3 JitterPos,
    float JitterZChance,
    Vector3 JitterRotDeg,
    float JitterScale,
    float JitterOpacity,
    bool RandomFlipX,

    bool UseField,
    FieldShape FieldShape,
    bool InvertField,
    FieldCurve FieldCurve,
    float FieldFeather,
    Vector3 FieldCenter,
    Vector3 FieldRadius,
    FieldMoveMode FieldMoveMode,
    int FieldRandomSeed,
    Vector3 FieldOffset,
    float FieldRadialStrength,
    Vector3 FieldRotDeg,
    float FieldScaleDelta,
    float FieldOpacityDelta,

    bool UseExternalSources,
    int SourceStartSlot,
    int SourceSlotCount,
    SourceAssignMode SourceAssignMode,
    int ReplaceCount,
    EmptySlotBehavior EmptySlotBehavior,
    int SourceSeed);

internal static class TilingLayoutEngine
{
    public const int MaxInstances = 400;
    private const float Deg2Rad = MathF.PI / 180f;

    public static bool CanUseFastGridShader(in TilingFrameParams p)
    {
        if (p.Style != LayoutStyle.Grid3D || p.GridCountZ > 1 || p.UseExternalSources) return false;
        if (p.UseField && p.FieldShape != FieldShape.None) return false;
        if (p.DepthFadeDistance > 1e-3f || p.WorldRotationDeg.LengthSquared() > 1e-4f) return false;
        if (MathF.Abs(p.GridPitchX) < 4f || MathF.Abs(p.GridPitchY) < 4f) return false;

        if (p.UseStepTransform)
        {
            if (MathF.Abs(p.StepPosZ) > 1e-3f) return false;
            if (MathF.Abs(p.StepRotationDeg.X) > 1e-3f || MathF.Abs(p.StepRotationDeg.Y) > 1e-3f) return false;
            if (p.WaveAxis != WaveAxis.Y && MathF.Abs(p.WaveAmplitude) > 1e-3f) return false;
        }

        if (p.JitterPos.LengthSquared() > 1e-6f) return false;
        if (MathF.Abs(p.JitterRotDeg.X) > 1e-3f || MathF.Abs(p.JitterRotDeg.Y) > 1e-3f) return false;

        return true;
    }

    public static void Compute(
        in TilingFrameParams p,
        ReadOnlySpan<Vector3> controlPoints,
        List<InstanceTransform> output)
    {
        output.Clear();

        int total = EstimateTotalCount(in p);
        if (total <= 0) return;

        int?[]? slotAssignments = p.UseExternalSources ? AssignSlots(in p, total) : null;
        var ctx = new EvalContext(in p, total, slotAssignments);

        switch (p.Style)
        {
            case LayoutStyle.Grid3D:
                EmitGrid(in p, in ctx, output);
                break;
            case LayoutStyle.Curve:
                EmitCurve(in p, controlPoints, in ctx, output);
                break;
            case LayoutStyle.RingHelix:
                EmitRing(in p, in ctx, output);
                break;
            case LayoutStyle.Scatter3D:
                EmitScatter(in p, in ctx, output);
                break;
        }

        if (p.DepthSort && output.Count > 1)
        {
            output.Sort(static (a, b) =>
            {
                int cmp = b.Position.Z.CompareTo(a.Position.Z);
                return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
            });
        }
    }

    private readonly struct EvalContext
    {
        public readonly int Total;
        public readonly float BaseScale;
        public readonly float WavePhaseRad;
        public readonly float StepHueTurns;
        public readonly bool UseOrigIfEmpty;
        public readonly bool HasField;
        public readonly bool HasDepthFade;
        public readonly bool HasJitter;
        public readonly float JitterZProb;
        public readonly bool HasWorldRot;
        public readonly Matrix4x4 WorldRotMat;
        public readonly int?[]? Slots;

        public EvalContext(in TilingFrameParams p, int total, int?[]? slots)
        {
            Total = total;
            BaseScale = p.ElementScale / 100f;
            WavePhaseRad = p.WavePhaseDeg * Deg2Rad;
            StepHueTurns = p.UseStepTransform ? p.StepHueShiftDeg / 360f : 0f;
            UseOrigIfEmpty = p.EmptySlotBehavior == EmptySlotBehavior.OriginalItem;
            HasField = p.UseField && p.FieldShape != FieldShape.None;
            HasDepthFade = p.DepthFadeDistance > 1e-3f;
            HasJitter = p.JitterPos.LengthSquared() > 1e-8f
                || p.JitterRotDeg.LengthSquared() > 1e-8f
                || MathF.Abs(p.JitterScale) > 1e-4f
                || MathF.Abs(p.JitterOpacity) > 1e-4f
                || p.RandomFlipX;
            JitterZProb = Math.Clamp(p.JitterZChance / 100f, 0f, 1f);
            HasWorldRot = p.WorldRotationDeg.LengthSquared() > 1e-4f;
            WorldRotMat = HasWorldRot
                ? Matrix4x4.CreateRotationZ(p.WorldRotationDeg.Z * Deg2Rad)
                  * Matrix4x4.CreateRotationY(-p.WorldRotationDeg.Y * Deg2Rad)
                  * Matrix4x4.CreateRotationX(-p.WorldRotationDeg.X * Deg2Rad)
                : Matrix4x4.Identity;
            Slots = slots;
        }
    }

    private static int EstimateTotalCount(in TilingFrameParams p) => p.Style switch
    {
        LayoutStyle.Grid3D => CountGrid(in p),
        LayoutStyle.Curve => Math.Clamp(p.CurveCount, 1, MaxInstances),
        LayoutStyle.RingHelix => Math.Clamp(p.RingCount, 1, MaxInstances),
        LayoutStyle.Scatter3D => Math.Clamp(p.ScatterCount, 1, MaxInstances),
        _ => 0,
    };

    private static int CountGrid(in TilingFrameParams p)
    {
        int nx = Math.Clamp(p.GridCountX, 1, 50);
        int ny = Math.Clamp(p.GridCountY, 1, 50);
        int nz = Math.Clamp(p.GridCountZ, 1, 30);
        int raw = nx * ny * nz;
        if (p.GridPattern == GridPattern.Checkerboard)
            raw = (raw + 1) / 2;
        return Math.Min(raw, MaxInstances);
    }

    private static void EmitGrid(in TilingFrameParams p, in EvalContext ctx, List<InstanceTransform> output)
    {
        int nx = Math.Clamp(p.GridCountX, 1, 50);
        int ny = Math.Clamp(p.GridCountY, 1, 50);
        int nz = Math.Clamp(p.GridCountZ, 1, 30);

        float cx = p.CenterAlignment ? (nx - 1) * 0.5f : 0f;
        float cy = p.CenterAlignment ? (ny - 1) * 0.5f : 0f;
        float cz = p.CenterAlignment ? (nz - 1) * 0.5f : 0f;
        float stagger = p.StaggerOffset / 100f;

        int index = 0;
        for (int iz = 0; iz < nz; iz++)
        {
            for (int iy = 0; iy < ny; iy++)
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    if (index >= MaxInstances) return;
                    if (p.GridPattern == GridPattern.Checkerboard && ((ix + iy + iz) & 1) == 1)
                        continue;

                    float x = (ix - cx) * p.GridPitchX;
                    float y = (iy - cy) * p.GridPitchY;
                    float z = (iz - cz) * p.GridPitchZ;

                    if (p.GridPattern == GridPattern.BrickX && (iy & 1) == 1)
                        x += p.GridPitchX * (0.5f + stagger);
                    else if (p.GridPattern == GridPattern.BrickY && (ix & 1) == 1)
                        y += p.GridPitchY * (0.5f + stagger);
                    else if (p.GridPattern == GridPattern.Standard && MathF.Abs(stagger) > 1e-4f && (iy & 1) == 1)
                        x += p.GridPitchX * stagger;

                    AppendInstance(in p, in ctx, index++, new Vector3(x, y, z), Vector3.Zero, output);
                }
            }
        }
    }

    private static void EmitCurve(
        in TilingFrameParams p,
        ReadOnlySpan<Vector3> controlPoints,
        in EvalContext ctx,
        List<InstanceTransform> output)
    {
        int count = Math.Clamp(p.CurveCount, 1, MaxInstances);
        var samples = CurveMath.SampleUniform(controlPoints, p.CurveInterpolation, p.CloseCurve, count, p.CurveShift / 100f);

        for (int i = 0; i < samples.Length; i++)
        {
            var s = samples[i];
            float rotZ = p.AlignToTangent ? MathF.Atan2(s.Tangent.Y, s.Tangent.X) / Deg2Rad : 0f;
            AppendInstance(in p, in ctx, i, s.Position, new Vector3(0f, 0f, rotZ), output);
        }
    }

    private static void EmitRing(in TilingFrameParams p, in EvalContext ctx, List<InstanceTransform> output)
    {
        int count = Math.Clamp(p.RingCount, 1, MaxInstances);
        float startRad = p.RingStartAngle * Deg2Rad;
        float arcRad = p.RingArcAngle * Deg2Rad;
        bool fullCircle = MathF.Abs(MathF.Abs(p.RingArcAngle) - 360f) < 0.01f;
        float zCenter = p.CenterAlignment ? (count - 1) * 0.5f : 0f;

        for (int i = 0; i < count; i++)
        {
            float t = fullCircle ? (float)i / count : (count == 1 ? 0f : (float)i / (count - 1));
            float angle = startRad + arcRad * t;
            var pos = new Vector3(
                MathF.Cos(angle) * p.RingRadiusX,
                MathF.Sin(angle) * p.RingRadiusY,
                (i - zCenter) * p.RingHelixZ);
            float rotZ = p.RingFaceOutward ? angle / Deg2Rad + 90f : 0f;
            AppendInstance(in p, in ctx, i, pos, new Vector3(0f, 0f, rotZ), output);
        }
    }

    private static void EmitScatter(in TilingFrameParams p, in EvalContext ctx, List<InstanceTransform> output)
    {
        int count = Math.Clamp(p.ScatterCount, 1, MaxInstances);
        ulong baseSeed = MixSeed((uint)p.ScatterSeed, 0x9E3779B9u);

        for (int i = 0; i < count; i++)
        {
            ulong h = SplitMix64(baseSeed + (uint)i * 0x9E3779B97F4A7C15UL);
            var pos = new Vector3(
                NextSigned(ref h) * p.ScatterRangeX * 0.5f,
                NextSigned(ref h) * p.ScatterRangeY * 0.5f,
                NextSigned(ref h) * p.ScatterRangeZ * 0.5f);
            AppendInstance(in p, in ctx, i, pos, Vector3.Zero, output);
        }
    }

    private static void AppendInstance(
        in TilingFrameParams p,
        in EvalContext ctx,
        int i,
        Vector3 pos,
        Vector3 rot,
        List<InstanceTransform> output)
    {
        float scale = ctx.BaseScale;
        float opacity = 1f;
        float hueTurns = 0f;
        bool flipX = false;

        if (p.UseStepTransform)
        {
            float tNorm = ctx.Total > 1 ? (float)i / (ctx.Total - 1) : 0f;
            scale *= 1f + (p.StepScale / 100f) * i;
            pos.Z += p.StepPosZ * i;
            rot += p.StepRotationDeg * i;
            opacity += (p.StepOpacity / 100f) * i;
            hueTurns = ctx.StepHueTurns * i;

            if (MathF.Abs(p.WaveAmplitude) > 1e-4f)
            {
                float wave = MathF.Sin(tNorm * p.WaveFrequency * MathF.Tau + ctx.WavePhaseRad) * p.WaveAmplitude;
                switch (p.WaveAxis)
                {
                    case WaveAxis.Y: pos.Y += wave; break;
                    case WaveAxis.Z: pos.Z += wave; break;
                    case WaveAxis.X: pos.X += wave; break;
                }
            }
        }

        if (ctx.HasJitter)
        {
            ulong h = MixSeed((uint)p.RandomSeed, (uint)i);
            float rx = NextSigned(ref h);
            float ry = NextSigned(ref h);
            float rz = NextSigned(ref h);
            float rzGate = NextUnit(ref h);
            float rRotX = NextSigned(ref h);
            float rRotY = NextSigned(ref h);
            float rRotZ = NextSigned(ref h);
            float rScale = NextSigned(ref h);
            float rOpacity = NextUnit(ref h);
            flipX = p.RandomFlipX && NextUnit(ref h) >= 0.5f;

            pos.X += rx * p.JitterPos.X;
            pos.Y += ry * p.JitterPos.Y;
            if (rzGate <= ctx.JitterZProb)
                pos.Z += rz * p.JitterPos.Z;

            rot.X += rRotX * p.JitterRotDeg.X;
            rot.Y += rRotY * p.JitterRotDeg.Y;
            rot.Z += rRotZ * p.JitterRotDeg.Z;
            scale *= 1f + rScale * (p.JitterScale / 100f);
            opacity *= 1f - rOpacity * (p.JitterOpacity / 100f);
        }

        if (ctx.HasField)
        {
            float w = EvalFieldWeight(in p, pos);
            if (w > 1e-5f)
            {
                ApplyField(in p, i, w, ref pos, ref rot);
                scale *= MathF.Max(0f, 1f + (p.FieldScaleDelta / 100f) * w);
                opacity += (p.FieldOpacityDelta / 100f) * w;
            }
        }

        if (ctx.HasWorldRot)
        {
            pos = Vector3.Transform(pos, ctx.WorldRotMat);
            if (!p.Billboard)
                rot += p.WorldRotationDeg;
        }

        if (p.Billboard)
        {
            rot.X = 0f;
            rot.Y = 0f;
        }

        if (ctx.HasDepthFade && pos.Z > 0f)
            opacity *= 1f - Math.Clamp(pos.Z / p.DepthFadeDistance, 0f, 1f);

        scale = MathF.Max(0f, scale);
        opacity = Math.Clamp(opacity, 0f, 1f);
        if (scale <= 1e-4f || opacity <= 1e-4f)
            return;

        int? slotId = ctx.Slots != null && i < ctx.Slots.Length ? ctx.Slots[i] : null;
        output.Add(new InstanceTransform(i, pos, new Vector2(scale, scale), rot, opacity, hueTurns, flipX, slotId, ctx.UseOrigIfEmpty));
    }

    private static void ApplyField(in TilingFrameParams p, int i, float w, ref Vector3 pos, ref Vector3 rot)
    {
        switch (p.FieldMoveMode)
        {
            case FieldMoveMode.Directional:
                pos += p.FieldOffset * w;
                rot += p.FieldRotDeg * w;
                break;

            case FieldMoveMode.RepelFromCenter:
            {
                Vector3 dir = pos - p.FieldCenter;
                float len = dir.Length();
                dir = len > 1e-4f ? dir / len : Vector3.UnitY;
                pos += dir * (p.FieldRadialStrength * w) + p.FieldOffset * w;
                rot += p.FieldRotDeg * w;
                break;
            }

            case FieldMoveMode.AttractToCenter:
            {
                Vector3 dir = p.FieldCenter - pos;
                float len = dir.Length();
                if (len > 1e-4f)
                {
                    float dist = MathF.Min(len, MathF.Abs(p.FieldRadialStrength) * w) * MathF.Sign(p.FieldRadialStrength);
                    pos += (dir / len) * dist;
                }
                pos += p.FieldOffset * w;
                rot += p.FieldRotDeg * w;
                break;
            }

            case FieldMoveMode.RandomScatter:
            {
                ulong fh = MixSeed((uint)p.FieldRandomSeed ^ 0x7F4A7C15u, (uint)i);
                var randDir = new Vector3(NextSigned(ref fh), NextSigned(ref fh), NextSigned(ref fh));
                var randRot = new Vector3(NextSigned(ref fh), NextSigned(ref fh), NextSigned(ref fh));
                pos += p.FieldOffset * randDir * w;
                if (MathF.Abs(p.FieldRadialStrength) > 1e-4f)
                {
                    Vector3 radial = randDir.LengthSquared() > 1e-6f ? Vector3.Normalize(randDir) : Vector3.UnitY;
                    pos += radial * (p.FieldRadialStrength * w);
                }
                rot += p.FieldRotDeg * randRot * w;
                break;
            }
        }
    }

    private static float EvalFieldWeight(in TilingFrameParams p, Vector3 pos)
    {
        Vector3 d = pos - p.FieldCenter;
        float rx = MathF.Max(1f, MathF.Abs(p.FieldRadius.X));
        float ry = MathF.Max(1f, MathF.Abs(p.FieldRadius.Y));
        float rz = MathF.Max(1f, MathF.Abs(p.FieldRadius.Z));

        float norm = p.FieldShape switch
        {
            FieldShape.Ellipsoid => MathF.Sqrt((d.X / rx) * (d.X / rx) + (d.Y / ry) * (d.Y / ry) + (d.Z / rz) * (d.Z / rz)),
            FieldShape.Box => MathF.Max(MathF.Max(MathF.Abs(d.X) / rx, MathF.Abs(d.Y) / ry), MathF.Abs(d.Z) / rz),
            FieldShape.LinearX => Math.Clamp((d.X / rx) * 0.5f + 0.5f, 0f, 1f),
            FieldShape.LinearY => Math.Clamp((d.Y / ry) * 0.5f + 0.5f, 0f, 1f),
            FieldShape.Ring => MathF.Abs(MathF.Sqrt((d.X / rx) * (d.X / rx) + (d.Y / ry) * (d.Y / ry)) - 0.7f) / 0.3f,
            _ => 1f,
        };

        float feather = Math.Clamp(p.FieldFeather / 100f, 0.001f, 1f);
        float inner = 1f - feather;
        float w = p.FieldShape is FieldShape.LinearX or FieldShape.LinearY
            ? 1f - norm
            : (norm <= inner ? 1f : (norm >= 1f ? 0f : 1f - (norm - inner) / feather));

        w = Math.Clamp(w, 0f, 1f);
        if (p.InvertField) w = 1f - w;

        return p.FieldCurve switch
        {
            FieldCurve.SmoothStep => w * w * (3f - 2f * w),
            FieldCurve.EaseIn => w * w,
            FieldCurve.EaseOut => 1f - (1f - w) * (1f - w),
            FieldCurve.HardStep => w >= 0.5f ? 1f : 0f,
            _ => w,
        };
    }

    private static int?[] AssignSlots(in TilingFrameParams p, int total)
    {
        var slots = new int?[total];
        int start = Math.Clamp(p.SourceStartSlot, 0, 99);
        int count = Math.Clamp(p.SourceSlotCount, 1, 50);

        switch (p.SourceAssignMode)
        {
            case SourceAssignMode.Sequential:
                for (int i = 0; i < total; i++) slots[i] = start + (i % count);
                break;

            case SourceAssignMode.PingPong:
                if (count == 1)
                {
                    Array.Fill(slots, start);
                }
                else
                {
                    int period = (count - 1) * 2;
                    for (int i = 0; i < total; i++)
                    {
                        int m = i % period;
                        slots[i] = start + (m < count ? m : period - m);
                    }
                }
                break;

            case SourceAssignMode.Random:
                for (int i = 0; i < total; i++)
                {
                    ulong h = MixSeed((uint)p.SourceSeed ^ 0x517CC1B7u, (uint)i);
                    slots[i] = start + NextRange(ref h, count);
                }
                break;

            case SourceAssignMode.FixedCountReplace:
            {
                int replaceCount = Math.Clamp(p.ReplaceCount, 0, total);
                if (replaceCount <= 0) return slots;

                var indices = new int[total];
                for (int i = 0; i < total; i++) indices[i] = i;

                ulong state = MixSeed((uint)p.SourceSeed ^ 0xA5A5A5A5u, (uint)total);
                for (int i = total - 1; i > 0; i--)
                {
                    int j = NextRange(ref state, i + 1);
                    (indices[i], indices[j]) = (indices[j], indices[i]);
                }

                for (int k = 0; k < replaceCount; k++)
                    slots[indices[k]] = start + (k % count);
                break;
            }
        }

        return slots;
    }

    private static ulong MixSeed(uint seed, uint index)
        => SplitMix64(((ulong)seed << 32) | index);

    private static ulong SplitMix64(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private static int NextRange(ref ulong state, int bound)
    {
        state = SplitMix64(state);
        return (int)(((state >> 32) * (ulong)(uint)bound) >> 32);
    }

    private static float NextUnit(ref ulong state)
    {
        state = SplitMix64(state);
        return (state >> 40) * (1f / 16777216f);
    }

    private static float NextSigned(ref ulong state) => NextUnit(ref state) * 2f - 1f;
}
