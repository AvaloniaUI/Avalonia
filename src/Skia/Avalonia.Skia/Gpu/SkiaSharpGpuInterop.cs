using System;
using Avalonia.NSkia;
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
        private readonly SharedGpuTexture _texture = new();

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

            var texture = _texture.GetOrCreate(nskiaContext, size, () => context.Submit(true));

            if (texture == null)
                return null;

            var backendTexture = WrapTexture(texture, size);

            if (backendTexture == null)
                return null;

            OnSkiaSharpDrawing(context);

            var surface = SKSurface.Create(context, backendTexture, GRSurfaceOrigin.TopLeft, SKColorType.Rgba8888);

            if (surface == null)
            {
                backendTexture.Dispose();
                return null;
            }

            return new Drawing(this, nskiaContext, texture, backendTexture, surface);
        }

        /// <summary>
        /// Releases the SkiaSharp context without touching the device, after the device was lost.
        /// </summary>
        public void Abandon()
        {
            _texture.Release();
            _context?.AbandonContext();
            _context?.Dispose();
            _context = null;
        }

        public virtual void Dispose()
        {
            _context?.Submit(true);
            _texture.Delete();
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

                return SharedGpuTexture.ToImage(_nskiaContext, _texture);
            }

            public void Dispose()
            {
                Surface.Dispose();
                _backendTexture.Dispose();
            }
        }
    }
}
