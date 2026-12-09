using System;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu;
using Avalonia.NSkia.Gpu.Ganesh;
using SkiaSharp;

namespace Avalonia.Skia
{
    /// <summary>
    /// A SkiaSharp context on the device of an NSkia GPU context, and a texture both of them draw to.
    /// </summary>
    internal abstract class SkiaSharpGpuInterop : IDisposable
    {
        private GRContext? _context;
        private bool _contextFailed;
        private GrDirectContext? _textureOwner;
        private GrBackendTexture? _texture;
        private PixelSize _textureSize;

        /// <summary>
        /// Gets the SkiaSharp context, or null when SkiaSharp cannot use the device.
        /// </summary>
        public GRContext? Context
        {
            get
            {
                if (_context == null && !_contextFailed)
                {
                    _context = CreateContext();
                    _contextFailed = _context == null;
                }

                return _context;
            }
        }

        protected abstract GRContext? CreateContext();

        /// <summary>
        /// Wraps an NSkia texture for SkiaSharp.
        /// </summary>
        protected abstract GRBackendTexture? WrapTexture(GrBackendTexture texture, PixelSize size);

        /// <summary>
        /// Called before SkiaSharp draws, after NSkia submitted its work.
        /// </summary>
        protected virtual void OnSkiaSharpDrawing(GRContext context)
        {
        }

        /// <summary>
        /// Called after SkiaSharp submitted its work, before NSkia uses the texture.
        /// </summary>
        protected virtual void OnSkiaSharpDrawn(GrDirectContext context, GrBackendTexture texture)
        {
        }

        /// <summary>
        /// Starts a SkiaSharp drawing into a shared texture of the given size.
        /// </summary>
        /// <returns>The drawing, or null when the texture cannot be shared.</returns>
        public Drawing? BeginDrawing(GrDirectContext nskiaContext, PixelSize size)
        {
            if (Context is not { } context)
                return null;

            nskiaContext.FlushAndSubmit();

            if (_texture == null || _textureSize != size || _textureOwner != nskiaContext)
            {
                DeleteTexture();

                var texture = nskiaContext.CreateBackendTexture(size.Width, size.Height, SkColorType.RGBA_8888,
                    Mipmapped.No, Renderable.Yes);

                if (!texture.IsValid)
                {
                    texture.Dispose();
                    return null;
                }

                _texture = texture;
                _textureOwner = nskiaContext;
                _textureSize = size;
            }

            var backendTexture = WrapTexture(_texture, size);

            if (backendTexture == null)
                return null;

            OnSkiaSharpDrawing(context);

            var surface = SKSurface.Create(context, backendTexture, GRSurfaceOrigin.TopLeft, SKColorType.Rgba8888);

            if (surface == null)
            {
                backendTexture.Dispose();
                return null;
            }

            return new Drawing(this, nskiaContext, _texture, backendTexture, surface);
        }

        private void DeleteTexture()
        {
            if (_texture == null)
                return;

            _context?.Submit(true);
            _textureOwner!.FlushAndSubmit(GrSyncCpu.Yes);
            _textureOwner.DeleteBackendTexture(_texture);
            _texture.Dispose();
            _texture = null;
            _textureOwner = null;
        }

        /// <summary>
        /// Releases the SkiaSharp context without touching the device, after the device was lost.
        /// </summary>
        public void Abandon()
        {
            _texture?.Dispose();
            _texture = null;
            _textureOwner = null;
            _context?.AbandonContext();
            _context?.Dispose();
            _context = null;
        }

        public virtual void Dispose()
        {
            DeleteTexture();
            _context?.Dispose();
            _context = null;
        }

        /// <summary>
        /// A SkiaSharp surface on a shared texture.
        /// </summary>
        internal sealed class Drawing : IDisposable
        {
            private readonly SkiaSharpGpuInterop _owner;
            private readonly GrDirectContext _nskiaContext;
            private readonly GrBackendTexture _texture;
            private readonly GRBackendTexture _backendTexture;

            public Drawing(SkiaSharpGpuInterop owner, GrDirectContext nskiaContext, GrBackendTexture texture,
                GRBackendTexture backendTexture, SKSurface surface)
            {
                _owner = owner;
                _nskiaContext = nskiaContext;
                _texture = texture;
                _backendTexture = backendTexture;
                Surface = surface;
            }

            public SKSurface Surface { get; }

            public GRContext Context => _owner.Context!;

            /// <summary>
            /// Submits the SkiaSharp work and wraps the texture for NSkia.
            /// </summary>
            public SkImage? End()
            {
                Surface.Flush(true);
                _owner.OnSkiaSharpDrawn(_nskiaContext, _texture);

                return SkImages.BorrowTextureFrom(_nskiaContext, _texture, GrSurfaceOrigin.TopLeft,
                    SkColorType.RGBA_8888, SkAlphaType.Premul, null);
            }

            public void Dispose()
            {
                Surface.Dispose();
                _backendTexture.Dispose();
            }
        }
    }
}
