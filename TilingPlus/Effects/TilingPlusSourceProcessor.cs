using System.Numerics;
using TilingPlus.Core;
using TilingPlus.Rendering;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Player.Video.Effects;

namespace TilingPlus.Effects;

internal sealed class TilingPlusSourceProcessor : VideoEffectProcessorBase
{
    private readonly IGraphicsDevicesAndContext devices;
    private readonly TilingPlusSourceEffect item;
    private readonly object gate = new();

    private Crop emptyCrop = null!;
    private ID2D1Image emptyImage = null!;
    private AffineTransform2D outputNode = null!;

    private nint publishedDevicePtr = IntPtr.Zero;
    private int? publishedSlotId;

    public TilingPlusSourceProcessor(IGraphicsDevicesAndContext devices, TilingPlusSourceEffect item)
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

    protected override void setInput(ID2D1Image? input)
    {
        outputNode?.SetInput(0, item.HideOriginal ? emptyImage : (input ?? emptyImage), true);
    }

    protected override void ClearEffectChain()
    {
        lock (gate) Unregister();
        outputNode?.SetInput(0, null, true);
        emptyCrop?.SetInput(0, null, true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            lock (gate) Unregister();
        base.Dispose(disposing);
    }

    private void Unregister()
    {
        if (publishedSlotId.HasValue && publishedDevicePtr != IntPtr.Zero)
            SourceRegistry.Unregister(publishedDevicePtr, publishedSlotId.Value, this);
        publishedSlotId = null;
        publishedDevicePtr = IntPtr.Zero;
    }

    public override DrawDescription Update(EffectDescription effectDescription)
    {
        lock (gate)
        {
            long frame = effectDescription.ItemPosition.Frame;
            long len = effectDescription.ItemDuration.Frame;
            int fps = effectDescription.FPS;

            int slotId = Math.Clamp((int)Math.Round(item.SlotNumber.GetValue(frame, len, fps)), 0, 99);
            var desc = effectDescription.DrawDescription;

            using var ctx = ((IGraphicsDevices)devices).CreateContext();
            var dc = ctx.DeviceContext;
            dc.SetDpi(96f, 96f);

            using var device = dc.Device;
            nint devPtr = device.NativePointer;

            if (publishedSlotId.HasValue && (publishedSlotId.Value != slotId || publishedDevicePtr != devPtr))
                Unregister();

            publishedSlotId = slotId;
            publishedDevicePtr = devPtr;

            Matrix3x2 bake = Matrix3x2.Identity;
            float opacity = 1f;
            if (item.BakeItemTransform)
            {
                float sx = desc.Invert ? -desc.Zoom.X : desc.Zoom.X;
                bake = Matrix3x2.CreateScale(sx, desc.Zoom.Y) * Matrix3x2.CreateRotation(desc.Rotation.Z * (MathF.PI / 180f));
                opacity = (float)Math.Clamp(desc.Opacity, 0.0, 1.0);
            }

            var snapshot = ReusableBitmapCapture.CaptureStandalone(dc, input, bake, opacity);
            SourceRegistry.Publish(devPtr, slotId, this, snapshot);

            outputNode.SetInput(0, item.HideOriginal ? emptyImage : (input ?? emptyImage), true);
            return desc;
        }
    }
}
