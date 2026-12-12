using System;
using System.Collections.Generic;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using NWayland.Protocols.Wayland;
using static Avalonia.Wayland.Server.Interop.UnsafeNativeMethods;
namespace Avalonia.Wayland.Server.Transient.Rendering;

class WaylandFramebuffer(IWaylandFramebufferSurface surface) : IFramebufferPlatformSurface, IPlatformRenderSurface
{
    private readonly IWaylandFramebufferSurface _surface = surface;
    public IFramebufferRenderTarget CreateFramebufferRenderTarget() => new RenderTarget(this);


    class RenderTarget : IFramebufferRenderTarget, IPlatformRenderSurface
    {
        // Enough for a buffer on screen, one queued in the compositor and one being drawn.
        private const int MaxPooledMemories = 3;

        private readonly WaylandFramebuffer _p;
        // Shared memory is reused once the compositor releases the wl_buffer created from it.
        private readonly List<ShmMemory> _memories = new();
        private readonly List<PixelRect> _frameDirtyRects = new();
        private PixelSize _size;
        private PixelSize _presentedSize;
        private bool _damageAll = true;
        private bool _disposed;

        public RenderTarget(WaylandFramebuffer p)
        {
            _p = p;
            p._surface.RegisterRenderTarget(this);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _p._surface.UnregisterRenderTarget(this);
            // Buffers still attached are destroyed once the compositor releases them;
            // it keeps its own mapping of the pool, so the memory can go now.
            foreach (var memory in _memories)
                memory.Dispose();
            _memories.Clear();
        }

        public ILockedFramebuffer Lock(IRenderTarget.RenderTargetSceneInfo sceneInfo, out FramebufferLockProperties properties)
        {
            if (!State.IsReady)
                throw new RenderTargetNotReadyException();

            var size = sceneInfo.Size;
            size = new PixelSize(Math.Max(1, size.Width), Math.Max(1, size.Height));

            var memory = AcquireMemory(size);
            var session = SupportsPartialPresentation ? new PartialPresentationSession(this, memory.Contents) : null;

            properties = new FramebufferLockProperties { PartialPresentation = session };
            return new LockedFramebuffer(memory.Address, size, memory.Stride,
                new Vector(96 * sceneInfo.Scaling, 96 * sceneInfo.Scaling),
                PixelFormats.Bgra8888, AlphaFormat.Premul, () =>
                {
                    if (session is { IsSucceeded: false })
                    {
                        memory.InvalidateContents();
                        _damageAll = true;
                        return;
                    }

                    if (!State.IsReady || memory.IsDisposed)
                    {
                        // The compositor still shows an older frame.
                        _damageAll = true;
                        return;
                    }

                    // A wl_buffer is created for each commit and destroyed on release, so
                    // no wl_buffer is ever destroyed while the compositor still uses it.
                    var wlBuffer = memory.CreateWlBuffer();

                    // Stage per-frame state (frame callback +
                    // ack_configure + geometry + viewport/scale +
                    // min/max) into the next commit BEFORE binding the
                    // buffer, then commit explicitly after attach +
                    // damage. The base WSurface no longer issues the
                    // commit itself.
                    _p._surface.OnBeforeNewBufferAttached(sceneInfo);
                    _p._surface.WlSurface!.Attach(wlBuffer, 0, 0);
                    if (session is { HasDirtyRects: true } && !_damageAll && _presentedSize == size)
                    {
                        foreach (var rect in _frameDirtyRects)
                        {
                            var damage = rect.Intersect(new PixelRect(size));
                            if (damage.Width > 0 && damage.Height > 0)
                                _p._surface.WlSurface.DamageBuffer(damage.X, damage.Y, damage.Width, damage.Height);
                        }
                    }
                    else
                        _p._surface.WlSurface.DamageBuffer(0, 0, size.Width, size.Height);
                    _damageAll = false;
                    _presentedSize = size;
                    _p._surface.WlSurface.Commit();
                });
        }

        private ShmMemory AcquireMemory(PixelSize size)
        {
            _size = size;
            ShmMemory? free = null;
            for (var i = _memories.Count - 1; i >= 0; i--)
            {
                var memory = _memories[i];
                if (memory.Size != size)
                {
                    // The compositor keeps its own mapping, so memory of an old size can go even
                    // while a wl_buffer created from it is still in use.
                    memory.Dispose();
                    _memories.RemoveAt(i);
                }
                else if (!memory.Busy)
                    free = memory;
            }

            if (free != null)
                return free;

            // Every buffer is still held by the compositor: skip this frame and retry on a later
            // tick instead of growing the pool without bound.
            if (_memories.Count >= MaxPooledMemories)
                throw new RenderTargetNotReadyException();

            var created = ShmMemory.Create(_p._surface.Globals!.WlShm, size);
            _memories.Add(created);

            // Surfaces that allocate buffers outside the throttled render loop must
            // flush the pool's fd immediately: libwayland-client caps the number of
            // fds per wl_display_flush (~28, undocumented), and a roundtrip flushes.
            if (_p._surface.EnforceBufferCreationRoundtrip)
                _p._surface.Globals!.Connection.Queue.Roundtrip();

            return created;
        }

        public void SetFrameDirtyRects(ReadOnlySpan<PixelRect> rects)
        {
            _frameDirtyRects.Clear();
            foreach (var rect in rects)
                _frameDirtyRects.Add(rect);
        }

        public bool RetainsFrameContents => false;

        public bool SupportsPartialPresentation => _p._surface.Globals?.UsePartialPresentation == true;

        public PlatformRenderTargetState State =>
            _disposed ? PlatformRenderTargetState.Disposed : _p._surface.State;
    }

    sealed class PartialPresentationSession(RenderTarget target, IPartialPresentationBuffer buffer)
        : IPartialPresentationFeature
    {
        public IPartialPresentationBuffer Buffer => buffer;
        public bool HasDirtyRects { get; private set; }
        public bool IsSucceeded { get; private set; }

        public void SetDirtyRects(ReadOnlySpan<PixelRect> frameDirtyRects, ReadOnlySpan<PixelRect> bufferDirtyRects)
        {
            if (HasDirtyRects)
                throw new InvalidOperationException("Dirty rectangles can only be declared once per frame.");
            HasDirtyRects = true;
            target.SetFrameDirtyRects(frameDirtyRects);
        }

        public void Succeeded() => IsSucceeded = true;
    }

    // Identifies the contents of a buffer; replaced when the contents become unknown.
    sealed class BufferContents : IPartialPresentationBuffer
    {
        public bool IsValid { get; set; } = true;
        public bool Equals(IPartialPresentationBuffer? other) => ReferenceEquals(this, other);
    }

    // A memfd mapping and the wl_shm_pool that shares it with the compositor.
    class ShmMemory : IDisposable
    {
        private readonly int _length;
        private WlShmPool? _pool;
        private int _pendingBuffers;

        private ShmMemory(IntPtr address, int length, PixelSize size, int stride)
        {
            Address = address;
            _length = length;
            Size = size;
            Stride = stride;
        }

        public IntPtr Address { get; private set; }
        public PixelSize Size { get; }
        public int Stride { get; }
        public bool IsDisposed => _pool == null;
        // The compositor may read the memory until it releases every wl_buffer created from it.
        public bool Busy => _pendingBuffers > 0;
        public BufferContents Contents { get; private set; } = new();

        public void InvalidateContents()
        {
            Contents.IsValid = false;
            Contents = new BufferContents();
        }

        public static ShmMemory Create(WlShm shm, PixelSize size)
        {
            var stride = size.Width * 4;
            var length = stride * size.Height;

            var fd = memfd_create("avalonia-wayland-framebuffer", MFD_CLOEXEC);
            try
            {
                IntPtr map;
                if (fd == -1
                    || ftruncate(fd, length) != 0
                    || new IntPtr(-1) == (map =
                        mmap(IntPtr.Zero, length, PROT_READ | PROT_WRITE, MAP_SHARED, fd, IntPtr.Zero)))
                {
                    throw new OutOfMemoryException("Unable to allocate framebuffer");
                }

                var memory = new ShmMemory(map, length, size, stride);
                try
                {
                    memory._pool = shm.CreatePool(fd, length);
                }
                catch
                {
                    memory.Dispose();
                    throw;
                }

                return memory;
            }
            finally
            {
                // libwayland-client duplicates the fd when marshalling the request.
                if (fd != -1)
                    close(fd);
            }
        }

        public WlBuffer CreateWlBuffer()
        {
            var buffer = _pool!.CreateBuffer(0, Size.Width, Size.Height, Stride,
                WlShm.FormatEnum.Argb8888, new BufferListener(this));
            _pendingBuffers++;
            return buffer;
        }

        private void OnReleased(WlBuffer buffer)
        {
            // NWayland's Dispose only destroys the local proxy;
            // the generated method is required to marshal the
            // Wayland destructor request to the compositor.
            buffer.Destroy();
            buffer.Dispose();
            _pendingBuffers--;
        }

        public void Dispose()
        {
            Contents.IsValid = false;
            if (_pool != null)
            {
                // wl_buffers created from the pool stay valid until they are destroyed.
                _pool.Destroy();
                _pool.Dispose();
                _pool = null;
            }

            if (Address != IntPtr.Zero)
            {
                munmap(Address, _length);
                Address = IntPtr.Zero;
            }
        }

        private class BufferListener(ShmMemory memory) : WlBuffer.Listener
        {
            protected override void Release(WlBuffer eventSender) => memory.OnReleased(eventSender);
        }
    }


    public bool IsReady => _surface.State.IsReady;
}
