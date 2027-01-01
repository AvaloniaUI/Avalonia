using System;
using Avalonia.Platform.Surfaces;
using Avalonia.Platform;
using static Avalonia.X11.XLib;
namespace Avalonia.X11
{
    internal class X11FramebufferSurface : IFramebufferPlatformSurface
    {
        private readonly IntPtr _display;
        private readonly IntPtr _xid;
        private readonly int _depth;
        private readonly bool _retain;

        public X11FramebufferSurface(IntPtr display, IntPtr xid, int depth, bool retain)
        {
            _display = display;
            _xid = xid;
            _depth = depth;
            _retain = retain;
        }

        public IFramebufferRenderTarget CreateFramebufferRenderTarget()
            => new RenderTarget(this);

        private sealed class RenderTarget : IFramebufferRenderTarget
        {
            private readonly X11FramebufferSurface _surface;
            private readonly Action<RetainedFramebuffer> _blit;
            private RetainedFramebuffer? _fb;
            private bool _isDisposed;

            public RenderTarget(X11FramebufferSurface surface)
            {
                _surface = surface;
                _blit = Blit;
            }

            public bool RetainsFrameContents => _surface._retain;

            private void Blit(RetainedFramebuffer fb)
            {
                var display = _surface._display;
                var xid = _surface._xid;

                var image = new XImage();
                const int bitsPerPixel = 32;
                image.width = fb.Size.Width;
                image.height = fb.Size.Height;
                image.format = 2; //ZPixmap;
                image.data = fb.Address;
                image.byte_order = 0;// LSBFirst;
                image.bitmap_unit = bitsPerPixel;
                image.bitmap_bit_order = 0;// LSBFirst;
                image.bitmap_pad = bitsPerPixel;
                image.depth = _surface._depth;
                image.bytes_per_line = fb.RowBytes;
                image.bits_per_pixel = bitsPerPixel;
                XLockDisplay(display);
                XInitImage(ref image);
                var gc = XCreateGC(display, xid, 0, IntPtr.Zero);
                XPutImage(display, xid, gc, ref image, 0, 0, 0, 0, (uint)fb.Size.Width, (uint)fb.Size.Height);
                XFreeGC(display, gc);
                XSync(display, true);
                XUnlockDisplay(display);
            }

            public ILockedFramebuffer Lock(IRenderTarget.RenderTargetSceneInfo _, out FramebufferLockProperties properties)
            {
                ObjectDisposedException.ThrowIf(_isDisposed, this);

                var display = _surface._display;
                XLockDisplay(display);
                XGetGeometry(display, _surface._xid, out var _, out var _, out var _, out var width, out var height, out var _, out var _);
                XUnlockDisplay(display);

                var framebufferValid = _fb != null && _fb.Size.Width == width && _fb.Size.Height == height;
                if (!framebufferValid)
                {
                    _fb?.Dispose();
                    _fb = null;
                    _fb = new RetainedFramebuffer(new PixelSize(width, height), PixelFormat.Bgra8888, AlphaFormat.Premul);
                }

                properties = new FramebufferLockProperties(_surface._retain && framebufferValid);
                return _fb!.Lock(new Vector(96, 96), _blit);
            }

            public void Dispose()
            {
                _isDisposed = true;
                _fb?.Dispose();
                _fb = null;
            }
        }
    }
}
