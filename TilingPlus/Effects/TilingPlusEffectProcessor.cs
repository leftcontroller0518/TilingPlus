using System.Numerics;
using SharpGen.Runtime;
using TilingPlus.Core;
using TilingPlus.Models;
using TilingPlus.Rendering;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using Vortice.Mathematics;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Player.Video.Effects;

namespace TilingPlus.Effects;

internal sealed class TilingPlusEffectProcessor : VideoEffectProcessorBase
{
    private const float Deg2Rad = MathF.PI / 180f;

    private readonly IGraphicsDevicesAndContext devices;
    private readonly TilingPlusEffect item;
    private readonly object gate = new();

    private Crop emptyCrop = null!;
    private ID2D1Image emptyImage = null!;
    private AffineTransform2D outputNode = null!;

    private TilingGridFastShader? fastGridShader;
    private bool fastGridShaderFailed;

    private readonly ReusableBitmapCapture originalCapture = new();
    private readonly Vector3[] controlPointBuffer = new Vector3[TilingPlusEffect.MaxControlPoints];
    private readonly List<InstanceTransform> instances = new(64);
    private readonly Dictionary<int, SourceSnapshot?> acquiredSlots = new(16);

    private ID2D1CommandList? activeCommandList;
    private readonly List<IDisposable> frameDisposables = [];

    private readonly record struct ResolvedSource(ID2D1Bitmap1 Bitmap, Vector2 Origin, Vector2 LogicalSize, float CaptureScale);

    public TilingPlusEffectProcessor(IGraphicsDevicesAndContext devices, TilingPlusEffect item)
        : base(devices)
    {
        this.devices = devices;
        this.item = item;
    }

    protected override ID2D1Image? CreateEffect(IGraphicsDevicesAndContext devices)
    {
        var dc = devices.DeviceContext;
        (emptyCrop, emptyImage) = ReusableBitmapCapture.CreateEmptyImage(dc, disposer);

        outputNode = new AffineTransform2D(dc);
        disposer.Collect(outputNode);
        outputNode.SetInput(0, emptyImage, true);

        var output = outputNode.Output;
        disposer.Collect(output);
        return output;
    }

    protected override void setInput(ID2D1Image? input) { }

    protected override void ClearEffectChain()
    {
        outputNode?.SetInput(0, null, true);
        lock (gate)
        {
            ReleaseFrameResources();
            fastGridShader?.SetInput(0, null, true);
        }
        emptyCrop?.SetInput(0, null, true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (gate)
            {
                ReleaseFrameResources();
                originalCapture.Dispose();
                if (fastGridShader != null)
                    disposer.RemoveAndDispose(ref fastGridShader);
            }
        }
        base.Dispose(disposing);
    }

    private void ReleaseFrameResources()
    {
        if (activeCommandList != null)
            disposer.RemoveAndDispose(ref activeCommandList);

        for (int i = frameDisposables.Count - 1; i >= 0; i--)
            frameDisposables[i].Dispose();
        frameDisposables.Clear();
    }

    public override DrawDescription Update(EffectDescription effectDescription)
    {
        lock (gate)
        {
            var p = ReadFrameParams(effectDescription, out float invPerspDist);
            var controlPoints = controlPointBuffer.AsSpan(0, p.ControlPointCount);

            outputNode.SetInput(0, emptyImage, true);
            ReleaseFrameResources();

            using var ctx = ((IGraphicsDevices)devices).CreateContext();
            var dc = ctx.DeviceContext;
            dc.SetDpi(96f, 96f);

            bool renderedByShader = item.UseGpuFastGrid
                && !fastGridShaderFailed
                && TilingLayoutEngine.CanUseFastGridShader(in p)
                && TryRenderFastGrid(dc, in p);

            if (!renderedByShader)
            {
                TilingLayoutEngine.Compute(in p, controlPoints, instances);
                if (instances.Count > 0)
                {
                    activeCommandList = RenderCommandList(dc, invPerspDist);
                    if (activeCommandList != null)
                    {
                        disposer.Collect(activeCommandList);
                        outputNode.SetInput(0, activeCommandList, true);
                    }
                }
            }

            var desc = effectDescription.DrawDescription;
            var controllers = TilingControllerBuilder.Build(item, in p, controlPoints);
            return controllers.Count > 0
                ? desc with { Controllers = desc.Controllers.AddRange(controllers) }
                : desc;
        }
    }

    private TilingFrameParams ReadFrameParams(EffectDescription desc, out float invPerspDist)
    {
        long f = desc.ItemPosition.Frame;
        long len = desc.ItemDuration.Frame;
        int fps = desc.FPS;

        float F(Animation a) => (float)a.GetValue(f, len, fps);
        int I(Animation a) => (int)Math.Round(a.GetValue(f, len, fps));

        int cpCount = Math.Clamp(I(item.ControlPointCount), 2, TilingPlusEffect.MaxControlPoints);
        if (item.Style == LayoutStyle.Curve)
        {
            for (int i = 0; i < cpCount; i++)
            {
                var (ax, ay, az) = item.GetControlPointAnimations(i);
                controlPointBuffer[i] = new Vector3(F(ax), F(ay), F(az));
            }
        }

        invPerspDist = MathF.Max(0f, F(item.PerspectiveStrength)) / 100000f;

        return new TilingFrameParams(
            item.Style, F(item.ElementScale), item.DepthSort, item.CenterAlignment, F(item.DepthFadeDistance),
            new Vector3(F(item.WorldRotX), F(item.WorldRotY), F(item.WorldRotZ)), item.Billboard,
            I(item.GridCountX), I(item.GridCountY), I(item.GridCountZ),
            F(item.GridPitchX), F(item.GridPitchY), F(item.GridPitchZ), F(item.StaggerOffset), item.GridPattern,
            I(item.CurveCount), F(item.CurveShift), item.CloseCurve, item.AlignToTangent, item.CurveInterpolation, cpCount,
            I(item.RingCount), F(item.RingRadiusX), F(item.RingRadiusY), F(item.RingArcAngle), F(item.RingStartAngle), F(item.RingHelixZ), item.RingFaceOutward,
            I(item.ScatterCount), I(item.ScatterSeed), F(item.ScatterRangeX), F(item.ScatterRangeY), F(item.ScatterRangeZ),
            item.UseStepTransform, F(item.StepScale), F(item.StepPosZ),
            new Vector3(F(item.StepRotX), F(item.StepRotY), F(item.StepRotZ)),
            F(item.StepOpacity), F(item.StepHueShift), item.WaveAxis, F(item.WaveAmplitude), F(item.WaveFrequency), F(item.WavePhase),
            I(item.RandomSeed), new Vector3(F(item.JitterPosX), F(item.JitterPosY), F(item.JitterPosZ)), F(item.JitterZChance),
            new Vector3(F(item.JitterRotX), F(item.JitterRotY), F(item.JitterRotZ)),
            F(item.JitterScale), F(item.JitterOpacity), item.RandomFlipX,
            item.UseField, item.FieldShape, item.InvertField, item.FieldCurve, F(item.FieldFeather),
            new Vector3(F(item.FieldCenterX), F(item.FieldCenterY), F(item.FieldCenterZ)),
            new Vector3(F(item.FieldRadiusX), F(item.FieldRadiusY), F(item.FieldRadiusZ)),
            item.FieldMoveMode, I(item.FieldRandomSeed),
            new Vector3(F(item.FieldOffsetX), F(item.FieldOffsetY), F(item.FieldOffsetZ)),
            F(item.FieldRadialStrength),
            new Vector3(F(item.FieldRotX), F(item.FieldRotY), F(item.FieldRotZ)),
            F(item.FieldScaleDelta), F(item.FieldOpacityDelta),
            item.UseExternalSources, I(item.SourceStartSlot), I(item.SourceSlotCount),
            item.SourceAssignMode, I(item.ReplaceCount), item.EmptySlotBehavior, I(item.SourceSeed));
    }

    private bool TryRenderFastGrid(ID2D1DeviceContext6 dc, in TilingFrameParams p)
    {
        var cap = originalCapture.CaptureReusable(dc, input);
        if (cap == null) return false;

        int nx = Math.Clamp(p.GridCountX, 1, 50);
        int ny = Math.Clamp(p.GridCountY, 1, 50);
        float baseScale = MathF.Max(0f, p.ElementScale / 100f);

        float maxScale = baseScale;
        if (p.UseStepTransform && p.StepScale > 0f)
            maxScale *= 1f + (p.StepScale / 100f) * Math.Max(0, nx * ny - 1);
        if (MathF.Abs(p.JitterScale) > 1e-4f)
            maxScale *= 1f + MathF.Abs(p.JitterScale / 100f);

        float halfDiag = cap.Value.LogicalSize.Length() * 0.5f * maxScale;
        float minPitch = MathF.Min(MathF.Abs(p.GridPitchX), MathF.Abs(p.GridPitchY));
        float wavePad = p.UseStepTransform ? MathF.Abs(p.WaveAmplitude) : 0f;
        float overlapRatio = (halfDiag + wavePad) / MathF.Max(1f, minPitch);

        // 近傍探索(最大5x5)を超える極端な密集配置だけ CommandList へフォールバック
        if (overlapRatio > 2.2f) return false;

        try
        {
            if (fastGridShader == null)
            {
                fastGridShader = new TilingGridFastShader(devices);
                disposer.Collect(fastGridShader);
            }

            float cx = p.CenterAlignment ? (nx - 1) * 0.5f : 0f;
            float cy = p.CenterAlignment ? (ny - 1) * 0.5f : 0f;
            float stagger = p.StaggerOffset / 100f;

            float x0 = -cx * p.GridPitchX;
            float x1 = (nx - 1 - cx) * p.GridPitchX;
            float y0 = -cy * p.GridPitchY;
            float y1 = (ny - 1 - cy) * p.GridPitchY;
            float padX = MathF.Abs(p.GridPitchX) * (0.5f + MathF.Abs(stagger)) + halfDiag + 8f;
            float padY = MathF.Abs(p.GridPitchY) * (0.5f + MathF.Abs(stagger)) + halfDiag + wavePad + 8f;

            var outBounds = new Vector4(
                MathF.Min(x0, x1) - padX,
                MathF.Min(y0, y1) - padY,
                MathF.Max(x0, x1) + padX,
                MathF.Max(y0, y1) + padY);

            var c = new TilingGridFastShaderImpl.ShaderConstants
            {
                SourceOrigin = cap.Value.Origin,
                SourceSize = cap.Value.LogicalSize,
                GridCount = new Vector2(nx, ny),
                GridPitch = new Vector2(p.GridPitchX, p.GridPitchY),
                OriginOffset = new Vector2(cx, cy),
                BaseScale = baseScale,
                StaggerOffset = stagger,
                GridPattern = (float)p.GridPattern,
                StepScale = p.UseStepTransform ? p.StepScale / 100f : 0f,
                StepRotRad = p.UseStepTransform ? p.StepRotationDeg.Z * Deg2Rad : 0f,
                StepOpacity = p.UseStepTransform ? p.StepOpacity / 100f : 0f,
                WaveAmplitude = p.UseStepTransform ? p.WaveAmplitude : 0f,
                WaveFrequency = p.UseStepTransform ? p.WaveFrequency : 1f,
                WavePhaseRad = p.UseStepTransform ? p.WavePhaseDeg * Deg2Rad : 0f,
                StepHueShift = p.UseStepTransform ? p.StepHueShiftDeg / 360f : 0f,
                RandomSeed = p.RandomSeed,
                JitterRotRad = p.JitterRotDeg.Z * Deg2Rad,
                JitterScale = p.JitterScale / 100f,
                JitterOpacity = p.JitterOpacity / 100f,
                RandomFlipX = p.RandomFlipX ? 1f : 0f,
                SearchRadius = overlapRatio > 1.0f ? 2f : 1f,
            };

            fastGridShader.SetInput(0, cap.Value.Bitmap, true);
            fastGridShader.SetParameters(in c, outBounds);

            using var shaderOut = fastGridShader.Output;
            outputNode.SetInput(0, shaderOut, true);
            return true;
        }
        catch
        {
            fastGridShaderFailed = true;
            return false;
        }
    }

    private ID2D1CommandList? RenderCommandList(ID2D1DeviceContext6 dc, float invPerspDist)
    {
        using var device = dc.Device;
        nint devPtr = device.NativePointer;

        bool needsOriginal = false;
        for (int i = 0; i < instances.Count; i++)
        {
            if (!instances[i].SourceSlotId.HasValue || instances[i].UseOriginalIfEmpty)
            {
                needsOriginal = true;
                break;
            }
        }

        var origCap = needsOriginal ? originalCapture.CaptureReusable(dc, input) : null;

        acquiredSlots.Clear();
        for (int i = 0; i < instances.Count; i++)
        {
            int? slotId = instances[i].SourceSlotId;
            if (slotId.HasValue && !acquiredSlots.ContainsKey(slotId.Value))
            {
                var snap = SourceRegistry.Acquire(devPtr, slotId.Value);
                acquiredSlots[slotId.Value] = snap;
                if (snap != null) frameDisposables.Add(snap);
            }
        }

        var cmdList = dc.CreateCommandList();
        var prevTarget = dc.Target;
        var prevTransform = dc.Transform;

        try
        {
            dc.Target = cmdList;
            dc.BeginDraw();

            for (int i = 0; i < instances.Count; i++)
            {
                var inst = instances[i];
                if (!TryResolveSource(in inst, origCap, out var src)) continue;

                float w = 1f + inst.Position.Z * invPerspDist;
                if (w <= 0.05f) continue;

                bool has3DRot = MathF.Abs(inst.RotationDeg.X) > 1e-3f || MathF.Abs(inst.RotationDeg.Y) > 1e-3f;
                bool hasHue = MathF.Abs(inst.HueShiftTurns) > 1e-4f;
                float flip = inst.FlipX ? -1f : 1f;

                if (!has3DRot && !hasHue)
                {
                    float persp = 1f / w;
                    dc.Transform =
                        Matrix3x2.CreateScale(inst.Scale.X * flip * persp, inst.Scale.Y * persp)
                        * Matrix3x2.CreateRotation(inst.RotationDeg.Z * Deg2Rad)
                        * Matrix3x2.CreateTranslation(inst.Position.X * persp, inst.Position.Y * persp);

                    dc.DrawBitmap(
                        src.Bitmap,
                        new Rect(src.Origin.X, src.Origin.Y, src.LogicalSize.X, src.LogicalSize.Y),
                        inst.Opacity,
                        InterpolationMode.Linear,
                        null,
                        null);
                    continue;
                }

                DrawWithEffects(dc, in inst, in src, w, flip, has3DRot, hasHue, invPerspDist);
            }

            dc.EndDraw();
            cmdList.Close();
            return cmdList;
        }
        catch (SharpGenException)
        {
            cmdList.Dispose();
            return null;
        }
        finally
        {
            dc.Transform = prevTransform;
            dc.Target = prevTarget;
            prevTarget?.Dispose();
        }
    }

    private void DrawWithEffects(
        ID2D1DeviceContext6 dc,
        in InstanceTransform inst,
        in ResolvedSource src,
        float w,
        float flip,
        bool has3DRot,
        bool hasHue,
        float invPerspDist)
    {
        ID2D1Image drawSource = src.Bitmap;

        if (hasHue)
        {
            var hue = new HueRotation(dc) { Angle = ((inst.HueShiftTurns * 360f) % 360f + 360f) % 360f };
            frameDisposables.Add(hue);
            hue.SetInput(0, drawSource, true);
            drawSource = hue.Output;
            frameDisposables.Add(drawSource);
        }

        float invCapture = 1f / src.CaptureScale;

        if (has3DRot)
        {
            dc.Transform = Matrix3x2.Identity;

            var t3d = new Transform3D(dc) { InterPolationMode = Transform3DInterpolationMode.Linear };
            frameDisposables.Add(t3d);
            t3d.SetInput(0, drawSource, true);

            var rotMat =
                Matrix4x4.CreateRotationZ(inst.RotationDeg.Z * Deg2Rad)
                * Matrix4x4.CreateRotationY(-inst.RotationDeg.Y * Deg2Rad)
                * Matrix4x4.CreateRotationX(-inst.RotationDeg.X * Deg2Rad);

            var perspMat = new Matrix4x4(
                1f, 0f, 0f, 0f,
                0f, 1f, 0f, 0f,
                0f, 0f, 1f, invPerspDist,
                0f, 0f, 0f, 1f);

            t3d.TransformMatrix =
                Matrix4x4.CreateScale(invCapture, invCapture, 1f)
                * Matrix4x4.CreateTranslation(src.Origin.X, src.Origin.Y, 0f)
                * Matrix4x4.CreateScale(inst.Scale.X * flip, inst.Scale.Y, 1f)
                * rotMat
                * Matrix4x4.CreateTranslation(inst.Position)
                * perspMat;

            drawSource = t3d.Output;
            frameDisposables.Add(drawSource);
        }
        else
        {
            float persp = 1f / w;
            dc.Transform =
                Matrix3x2.CreateScale(invCapture, invCapture)
                * Matrix3x2.CreateTranslation(src.Origin.X, src.Origin.Y)
                * Matrix3x2.CreateScale(inst.Scale.X * flip * persp, inst.Scale.Y * persp)
                * Matrix3x2.CreateRotation(inst.RotationDeg.Z * Deg2Rad)
                * Matrix3x2.CreateTranslation(inst.Position.X * persp, inst.Position.Y * persp);
        }

        if (inst.Opacity < 0.999f)
        {
            var cm = new ColorMatrix(dc);
            frameDisposables.Add(cm);
            cm.SetInput(0, drawSource, true);
            cm.Matrix = new Matrix5x4 { M11 = 1f, M22 = 1f, M33 = 1f, M44 = inst.Opacity };
            drawSource = cm.Output;
            frameDisposables.Add(drawSource);
        }

        dc.DrawImage(drawSource);
    }

    private bool TryResolveSource(
        in InstanceTransform inst,
        ReusableBitmapCapture.CaptureResult? origCap,
        out ResolvedSource resolved)
    {
        if (inst.SourceSlotId.HasValue)
        {
            if (acquiredSlots.TryGetValue(inst.SourceSlotId.Value, out var snap) && snap?.Bitmap != null)
            {
                resolved = new ResolvedSource(snap.Bitmap, snap.Origin, snap.LogicalSize, snap.CaptureScale);
                return true;
            }
            if (!inst.UseOriginalIfEmpty)
            {
                resolved = default;
                return false;
            }
        }

        if (origCap.HasValue)
        {
            resolved = new ResolvedSource(origCap.Value.Bitmap, origCap.Value.Origin, origCap.Value.LogicalSize, origCap.Value.CaptureScale);
            return true;
        }

        resolved = default;
        return false;
    }
}
