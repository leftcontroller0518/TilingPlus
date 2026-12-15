using System.Numerics;
using SharpGen.Runtime;
using TilingPlus.Core;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using Vortice.DXGI;
using Vortice.Mathematics;
using YukkuriMovieMaker.Commons;

namespace TilingPlus.Rendering;

internal sealed class ReusableBitmapCapture : IDisposable
{
    private const float MaxExtent = 4096f;
    private const long MaxBytes = 128L * 1024 * 1024;

    private ID2D1Bitmap1? cachedBitmap;
    private nint cachedDevicePtr = IntPtr.Zero;
    private int cachedW = -1;
    private int cachedH = -1;

    public readonly record struct CaptureResult(
        ID2D1Bitmap1 Bitmap,
        Vector2 Origin,
        Vector2 LogicalSize,
        float CaptureScale);

    public static (Crop EmptyCrop, ID2D1Image EmptyImage) CreateEmptyImage(ID2D1DeviceContext6 dc, DisposeCollector disposer)
    {
        var flood = new Flood(dc) { Color = Vector4.Zero };
        disposer.Collect(flood);

        var crop = new Crop(dc) { Rectangle = Vector4.Zero };
        disposer.Collect(crop);
        using (var floodOut = flood.Output)
            crop.SetInput(0, floodOut, true);

        var img = crop.Output;
        disposer.Collect(img);
        return (crop, img);
    }

    public CaptureResult? CaptureReusable(ID2D1DeviceContext6 dc, ID2D1Image? source)
    {
        if (source == null || !TryComputeBounds(dc, source, Matrix3x2.Identity, out float l, out float t, out float w, out float h))
            return null;

        using var device = dc.Device;
        nint devPtr = device.NativePointer;

        float scale = ComputeInitialScale(w, h);
        int bw = Math.Max(1, (int)MathF.Ceiling(w * scale));
        int bh = Math.Max(1, (int)MathF.Ceiling(h * scale));

        if (!EnsureBitmap(dc, devPtr, ref bw, ref bh, ref scale) || cachedBitmap == null)
            return null;

        return RenderIntoBitmap(dc, cachedBitmap, source, Matrix3x2.Identity, l, t, scale, 1f)
            ? new CaptureResult(cachedBitmap, new Vector2(l, t), new Vector2(w, h), scale)
            : null;
    }

    public static SourceSnapshot? CaptureStandalone(ID2D1DeviceContext6 dc, ID2D1Image? source, Matrix3x2 bakeMatrix, float bakeOpacity)
    {
        if (source == null || bakeOpacity <= 1e-4f) return null;
        if (!TryComputeBounds(dc, source, bakeMatrix, out float l, out float t, out float w, out float h)) return null;

        float scale = ComputeInitialScale(w, h);
        int bw = Math.Max(1, (int)MathF.Ceiling(w * scale));
        int bh = Math.Max(1, (int)MathF.Ceiling(h * scale));

        var bmp = CreateBitmapWithFallback(dc, ref bw, ref bh, ref scale);
        if (bmp == null) return null;

        if (!RenderIntoBitmap(dc, bmp, source, bakeMatrix, l, t, scale, bakeOpacity))
        {
            bmp.Dispose();
            return null;
        }

        return new SourceSnapshot(bmp, new Vector2(l, t), new Vector2(w, h), scale);
    }

    private bool EnsureBitmap(ID2D1DeviceContext6 dc, nint devPtr, ref int bw, ref int bh, ref float scale)
    {
        if (cachedBitmap != null && cachedDevicePtr == devPtr && cachedW == bw && cachedH == bh)
            return true;

        cachedBitmap?.Dispose();
        cachedBitmap = null;
        cachedW = cachedH = -1;
        cachedDevicePtr = devPtr;

        var created = CreateBitmapWithFallback(dc, ref bw, ref bh, ref scale);
        if (created == null) return false;

        cachedBitmap = created;
        cachedW = bw;
        cachedH = bh;
        return true;
    }

    private static bool TryComputeBounds(
        ID2D1DeviceContext6 dc,
        ID2D1Image source,
        Matrix3x2 bake,
        out float left,
        out float top,
        out float logicalW,
        out float logicalH)
    {
        left = top = logicalW = logicalH = 0f;

        RawRectF bounds;
        try { bounds = dc.GetImageLocalBounds(source); }
        catch (SharpGenException) { return false; }

        if (!float.IsFinite(bounds.Left) || !float.IsFinite(bounds.Top)
            || !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            bounds = new RawRectF(-512f, -512f, 512f, 512f);
        }

        float l = Math.Clamp(bounds.Left, -MaxExtent, MaxExtent);
        float t = Math.Clamp(bounds.Top, -MaxExtent, MaxExtent);
        float r = Math.Clamp(bounds.Right, -MaxExtent, MaxExtent);
        float b = Math.Clamp(bounds.Bottom, -MaxExtent, MaxExtent);

        if (!bake.IsIdentity)
        {
            var c0 = Vector2.Transform(new Vector2(l, t), bake);
            var c1 = Vector2.Transform(new Vector2(r, t), bake);
            var c2 = Vector2.Transform(new Vector2(l, b), bake);
            var c3 = Vector2.Transform(new Vector2(r, b), bake);

            l = Math.Clamp(MathF.Min(MathF.Min(c0.X, c1.X), MathF.Min(c2.X, c3.X)), -MaxExtent, MaxExtent);
            t = Math.Clamp(MathF.Min(MathF.Min(c0.Y, c1.Y), MathF.Min(c2.Y, c3.Y)), -MaxExtent, MaxExtent);
            r = Math.Clamp(MathF.Max(MathF.Max(c0.X, c1.X), MathF.Max(c2.X, c3.X)), -MaxExtent, MaxExtent);
            b = Math.Clamp(MathF.Max(MathF.Max(c0.Y, c1.Y), MathF.Max(c2.Y, c3.Y)), -MaxExtent, MaxExtent);
        }

        float rawW = r - l;
        float rawH = b - t;
        if (rawW <= 0.5f || rawH <= 0.5f) return false;

        left = l;
        top = t;
        logicalW = MathF.Ceiling(rawW);
        logicalH = MathF.Ceiling(rawH);
        return true;
    }

    private static float ComputeInitialScale(float w, float h)
    {
        long bytes = (long)w * (long)h * 4L;
        return bytes > MaxBytes ? MathF.Sqrt((float)MaxBytes / bytes) : 1f;
    }

    private static ID2D1Bitmap1? CreateBitmapWithFallback(ID2D1DeviceContext6 dc, ref int bw, ref int bh, ref float scale)
    {
        var props = new BitmapProperties1(
            new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied),
            96f, 96f, BitmapOptions.Target);

        for (int i = 0; i < 4; i++)
        {
            try { return dc.CreateBitmap(new SizeI(bw, bh), IntPtr.Zero, 0, props); }
            catch (SharpGenException)
            {
                scale *= 0.5f;
                bw = Math.Max(1, bw / 2);
                bh = Math.Max(1, bh / 2);
            }
        }
        return null;
    }

    private static bool RenderIntoBitmap(
        ID2D1DeviceContext6 dc,
        ID2D1Bitmap1 target,
        ID2D1Image source,
        Matrix3x2 bake,
        float left,
        float top,
        float scale,
        float opacity)
    {
        var prevTarget = dc.Target;
        var prevTransform = dc.Transform;
        try
        {
            dc.Target = target;
            dc.BeginDraw();
            dc.Clear(new Color4(0f, 0f, 0f, 0f));
            dc.Transform = bake * Matrix3x2.CreateTranslation(-left, -top) * Matrix3x2.CreateScale(scale);

            if (opacity < 0.999f)
            {
                using var cm = new ColorMatrix(dc);
                cm.SetInput(0, source, true);
                cm.Matrix = new Matrix5x4 { M11 = 1f, M22 = 1f, M33 = 1f, M44 = opacity };
                using var cmOut = cm.Output;
                dc.DrawImage(cmOut);
            }
            else
            {
                dc.DrawImage(source);
            }

            dc.EndDraw();
            return true;
        }
        catch (SharpGenException)
        {
            return false;
        }
        finally
        {
            dc.Transform = prevTransform;
            dc.Target = prevTarget;
            prevTarget?.Dispose();
        }
    }

    public void Dispose()
    {
        cachedBitmap?.Dispose();
        cachedBitmap = null;
        cachedW = cachedH = -1;
        cachedDevicePtr = IntPtr.Zero;
    }
}
