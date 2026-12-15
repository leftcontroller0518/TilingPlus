using System.Collections.Concurrent;
using System.Numerics;
using Vortice.Direct2D1;

namespace TilingPlus.Core;

internal sealed class SourceSnapshot : IDisposable
{
    private int refCount = 1;
    private ID2D1Bitmap1? bitmap;

    public ID2D1Bitmap1? Bitmap => Volatile.Read(ref bitmap);
    public Vector2 Origin { get; }
    public Vector2 LogicalSize { get; }
    public float CaptureScale { get; }

    public SourceSnapshot(ID2D1Bitmap1 bitmap, Vector2 origin, Vector2 logicalSize, float captureScale = 1f)
    {
        this.bitmap = bitmap;
        Origin = origin;
        LogicalSize = logicalSize;
        CaptureScale = captureScale > 1e-4f ? captureScale : 1f;
    }

    public bool TryAddRef()
    {
        while (true)
        {
            int cur = Volatile.Read(ref refCount);
            if (cur <= 0) return false;
            if (Interlocked.CompareExchange(ref refCount, cur + 1, cur) == cur) return true;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Decrement(ref refCount) == 0)
            Interlocked.Exchange(ref bitmap, null)?.Dispose();
    }
}

internal static class SourceRegistry
{
    private readonly record struct Key(nint DevicePtr, int SlotId);

    private sealed class Slot
    {
        public readonly object Gate = new();
        public object? Owner;
        public SourceSnapshot? Snapshot;
    }

    private static readonly ConcurrentDictionary<Key, Slot> slots = new();

    public static void Publish(nint devicePtr, int slotId, object owner, SourceSnapshot? snapshot)
    {
        if (devicePtr == IntPtr.Zero)
        {
            snapshot?.Dispose();
            return;
        }

        var slot = slots.GetOrAdd(new Key(devicePtr, slotId), static _ => new Slot());
        SourceSnapshot? prev;
        lock (slot.Gate)
        {
            slot.Owner = owner;
            prev = slot.Snapshot;
            slot.Snapshot = snapshot;
        }
        prev?.Dispose();
    }

    public static SourceSnapshot? Acquire(nint devicePtr, int slotId)
    {
        if (devicePtr == IntPtr.Zero || !slots.TryGetValue(new Key(devicePtr, slotId), out var slot))
            return null;

        lock (slot.Gate)
        {
            var snap = slot.Snapshot;
            return snap != null && snap.TryAddRef() ? snap : null;
        }
    }

    public static void Unregister(nint devicePtr, int slotId, object owner)
    {
        if (devicePtr == IntPtr.Zero) return;

        var key = new Key(devicePtr, slotId);
        if (!slots.TryGetValue(key, out var slot)) return;

        SourceSnapshot? prev = null;
        bool remove = false;
        lock (slot.Gate)
        {
            if (ReferenceEquals(slot.Owner, owner))
            {
                prev = slot.Snapshot;
                slot.Snapshot = null;
                slot.Owner = null;
                remove = true;
            }
        }

        prev?.Dispose();
        if (remove)
            slots.TryRemove(new KeyValuePair<Key, Slot>(key, slot));
    }
}
