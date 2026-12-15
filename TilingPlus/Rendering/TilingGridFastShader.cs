using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice;
using Vortice.Direct2D1;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;

namespace TilingPlus.Rendering;

[CustomEffect(1, "TilingGridFast", "GPU 1-pass fast grid tiling shader", "TilingPlus", "TilingPlus")]
public sealed class TilingGridFastShaderImpl : D2D1CustomShaderEffectImplBase<TilingGridFastShaderImpl>
{
    [StructLayout(LayoutKind.Sequential)]
    public struct ShaderConstants
    {
        public Vector2 SourceOrigin;
        public Vector2 SourceSize;
        public Vector2 GridCount;
        public Vector2 GridPitch;
        public Vector2 OriginOffset;
        public float BaseScale;
        public float StaggerOffset;
        public float GridPattern;
        public float StepScale;
        public float StepRotRad;
        public float StepOpacity;
        public float WaveAmplitude;
        public float WaveFrequency;
        public float WavePhaseRad;
        public float StepHueShift;
        public float RandomSeed;
        public float JitterRotRad;
        public float JitterScale;
        public float JitterOpacity;
        public float RandomFlipX;
        public float SearchRadius;
        public Vector2 Padding;
    }

    private ShaderConstants constants;
    private Vector4 outputBounds;

    private static readonly byte[] shaderByteCode = LoadByteCode();

    private static byte[] LoadByteCode()
    {
        var asm = typeof(TilingGridFastShaderImpl).Assembly;
        using var stream = asm.GetManifestResourceStream("TilingPlus.Shaders.TilingGridFast.cso")
            ?? asm.GetManifestResourceStream("TilingGridFast.cso")
            ?? throw new FileNotFoundException("TilingGridFast.cso resource not found.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    public TilingGridFastShaderImpl() : base(shaderByteCode) { }

    [CustomEffectProperty(PropertyType.Vector2, 0)] public Vector2 SourceOrigin { get => constants.SourceOrigin; set => constants.SourceOrigin = value; }
    [CustomEffectProperty(PropertyType.Vector2, 1)] public Vector2 SourceSize { get => constants.SourceSize; set => constants.SourceSize = value; }
    [CustomEffectProperty(PropertyType.Vector2, 2)] public Vector2 GridCount { get => constants.GridCount; set => constants.GridCount = value; }
    [CustomEffectProperty(PropertyType.Vector2, 3)] public Vector2 GridPitch { get => constants.GridPitch; set => constants.GridPitch = value; }
    [CustomEffectProperty(PropertyType.Vector2, 4)] public Vector2 OriginOffset { get => constants.OriginOffset; set => constants.OriginOffset = value; }
    [CustomEffectProperty(PropertyType.Float, 5)] public float BaseScale { get => constants.BaseScale; set => constants.BaseScale = value; }
    [CustomEffectProperty(PropertyType.Float, 6)] public float StaggerOffset { get => constants.StaggerOffset; set => constants.StaggerOffset = value; }
    [CustomEffectProperty(PropertyType.Float, 7)] public float GridPattern { get => constants.GridPattern; set => constants.GridPattern = value; }
    [CustomEffectProperty(PropertyType.Float, 8)] public float StepScale { get => constants.StepScale; set => constants.StepScale = value; }
    [CustomEffectProperty(PropertyType.Float, 9)] public float StepRotRad { get => constants.StepRotRad; set => constants.StepRotRad = value; }
    [CustomEffectProperty(PropertyType.Float, 10)] public float StepOpacity { get => constants.StepOpacity; set => constants.StepOpacity = value; }
    [CustomEffectProperty(PropertyType.Float, 11)] public float WaveAmplitude { get => constants.WaveAmplitude; set => constants.WaveAmplitude = value; }
    [CustomEffectProperty(PropertyType.Float, 12)] public float WaveFrequency { get => constants.WaveFrequency; set => constants.WaveFrequency = value; }
    [CustomEffectProperty(PropertyType.Float, 13)] public float WavePhaseRad { get => constants.WavePhaseRad; set => constants.WavePhaseRad = value; }
    [CustomEffectProperty(PropertyType.Float, 14)] public float StepHueShift { get => constants.StepHueShift; set => constants.StepHueShift = value; }
    [CustomEffectProperty(PropertyType.Float, 15)] public float RandomSeed { get => constants.RandomSeed; set => constants.RandomSeed = value; }
    [CustomEffectProperty(PropertyType.Float, 16)] public float JitterRotRad { get => constants.JitterRotRad; set => constants.JitterRotRad = value; }
    [CustomEffectProperty(PropertyType.Float, 17)] public float JitterScale { get => constants.JitterScale; set => constants.JitterScale = value; }
    [CustomEffectProperty(PropertyType.Float, 18)] public float JitterOpacity { get => constants.JitterOpacity; set => constants.JitterOpacity = value; }
    [CustomEffectProperty(PropertyType.Float, 19)] public float RandomFlipX { get => constants.RandomFlipX; set => constants.RandomFlipX = value; }
    [CustomEffectProperty(PropertyType.Float, 20)] public float SearchRadius { get => constants.SearchRadius; set => constants.SearchRadius = value; }
    [CustomEffectProperty(PropertyType.Vector4, 21)] public Vector4 OutputBounds { get => outputBounds; set => outputBounds = value; }

    protected override void UpdateConstants() => drawInformation?.SetPixelShaderConstantBuffer(in constants);

    public override void MapInputRectsToOutputRect(
        RawRect[] inputRects,
        RawRect[] inputOpaqueSubRects,
        out RawRect outputRect,
        out RawRect outputOpaqueSubRect)
    {
        outputRect = new RawRect(
            (int)MathF.Floor(outputBounds.X),
            (int)MathF.Floor(outputBounds.Y),
            (int)MathF.Ceiling(outputBounds.Z),
            (int)MathF.Ceiling(outputBounds.W));
        outputOpaqueSubRect = default;
    }

    public override void MapOutputRectToInputRects(RawRect outputRect, RawRect[] inputRects)
    {
        if (inputRects.Length > 0)
            inputRects[0] = new RawRect(0, 0, Math.Max(1, (int)MathF.Ceiling(constants.SourceSize.X)), Math.Max(1, (int)MathF.Ceiling(constants.SourceSize.Y)));
    }
}

internal sealed class TilingGridFastShader : D2D1CustomShaderEffectBase
{
    public TilingGridFastShader(IGraphicsDevicesAndContext devices)
        : base(Create<TilingGridFastShaderImpl>(devices))
    {
    }

    public void SetParameters(in TilingGridFastShaderImpl.ShaderConstants c, Vector4 outputBounds)
    {
        SetValue(0, c.SourceOrigin);
        SetValue(1, c.SourceSize);
        SetValue(2, c.GridCount);
        SetValue(3, c.GridPitch);
        SetValue(4, c.OriginOffset);
        SetValue(5, c.BaseScale);
        SetValue(6, c.StaggerOffset);
        SetValue(7, c.GridPattern);
        SetValue(8, c.StepScale);
        SetValue(9, c.StepRotRad);
        SetValue(10, c.StepOpacity);
        SetValue(11, c.WaveAmplitude);
        SetValue(12, c.WaveFrequency);
        SetValue(13, c.WavePhaseRad);
        SetValue(14, c.StepHueShift);
        SetValue(15, c.RandomSeed);
        SetValue(16, c.JitterRotRad);
        SetValue(17, c.JitterScale);
        SetValue(18, c.JitterOpacity);
        SetValue(19, c.RandomFlipX);
        SetValue(20, c.SearchRadius);
        SetValue(21, outputBounds);
    }
}
