using System;
using System.IO;
using Avalonia.Media.Imaging;
using Avalonia.Reactive;
using Avalonia.Platform;
using Avalonia.Skia.Helpers;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu;
using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia
{
    /// <summary>
    /// Skia render target that writes to a surface.
    /// </summary>
    internal class SurfaceRenderTarget : IDrawableBitmapImpl, IDrawingContextLayerWithRenderContextAffinityImpl,
        IDrawingContextBackdropSnapshotImpl
    {
        private readonly bool _useScaledDrawing;
        private readonly INSkiaSurface _surface;
        private readonly SkCanvas _canvas;
        private readonly bool _disableLcdRendering;
        private readonly GrDirectContext? _grContext;
        private readonly ISkiaGpu? _gpu;

        private class SkiaSurfaceWrapper : INSkiaSurface
        {
            private SkSurface? _surface;

            public SkSurface Surface => _surface ?? throw new ObjectDisposedException(nameof(SkiaSurfaceWrapper));
            public bool CanBlit => false;
            public void Blit(SkCanvas canvas) => throw new NotSupportedException();

            public SkiaSurfaceWrapper(SkSurface surface)
            {
                _surface = surface;
            }

            public void Dispose()
            {
                _surface?.Dispose();
                _surface = null;
            }
        }
        
        /// <summary>
        /// Create new surface render target.
        /// </summary>
        /// <param name="createInfo">Create info.</param>
        public SurfaceRenderTarget(CreateInfo createInfo)
        {
            _useScaledDrawing = createInfo.UseScaledDrawing;
            PixelSize = new PixelSize(createInfo.Width, createInfo.Height);
            Dpi = createInfo.Dpi;

            _disableLcdRendering = createInfo.DisableTextLcdRendering;
            _grContext = createInfo.GrContext;
            _gpu = createInfo.Gpu;

            INSkiaSurface? surface = null;

            if (!createInfo.DisableManualFbo)
                surface = _gpu?.TryCreateSurface(PixelSize, createInfo.Session);

            if (surface is null)
            {
                if (CreateSurface(createInfo.GrContext, PixelSize.Width, PixelSize.Height, createInfo.Format)
                    is { } skSurface)
                {
                    surface = new SkiaSurfaceWrapper(skSurface);
                }
            }

            if (surface?.Surface.Canvas is not { } canvas)
                throw new InvalidOperationException("Failed to create Skia render target surface");

            _surface = surface;
            _canvas = canvas;
        }

        public RenderTargetProperties Properties => default;

        /// <summary>
        /// The backing Skia surface. The drawing context draws into it to refresh a backdrop snapshot.
        /// </summary>
        internal SkSurface Surface => _surface.Surface;

        /// <summary>
        /// Create backing Skia surface.
        /// </summary>
        /// <param name="gpu">GPU.</param>
        /// <param name="width">Width.</param>
        /// <param name="height">Height.</param>
        /// <param name="format">Format.</param>
        /// <returns></returns>
        private static SkSurface? CreateSurface(GrDirectContext? gpu, int width, int height, PixelFormat? format)
        {
            var imageInfo = MakeImageInfo(width, height, format);
            var props = new SkSurfaceProps(0, SkPixelGeometry.RGB_H);
            if (gpu != null)
                return SkSurfaces.RenderTarget(gpu, Budgeted.No, imageInfo, 0, props);
            return SkSurfaces.Raster(imageInfo, props);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _canvas.Dispose();
            _surface.Dispose();
        }

        /// <inheritdoc />
        public IDrawingContextImpl CreateDrawingContext()
        {
            _canvas.RestoreToCount(-1);
            _canvas.ResetMatrix();
            
            var createInfo = new DrawingContextImpl.CreateInfo
            {
                Surface = _surface.Surface,
                Dpi = Dpi,
                ScaleDrawingToDpi = _useScaledDrawing,
                DisableSubpixelTextRendering = _disableLcdRendering,
                GrContext = _grContext,
                Gpu = _gpu,
            };

            return new DrawingContextImpl(createInfo, Disposable.Create(() => Version++));
        }

        public bool IsCorrupted => _gpu?.IsLost == true;
        /// <inheritdoc />
        public Vector Dpi { get; }

        /// <inheritdoc />
        public PixelSize PixelSize { get; }

        public int Version { get; private set; } = 1;
        
        public void Save(Stream stream, BitmapEncoderOptions options)
        {
            using var image = SnapshotImage();

            ImageSavingHelper.SaveImage(image, stream, options);
        }

        public void Blit(IDrawingContextImpl contextImpl)
        {
            var context = (DrawingContextImpl)contextImpl;

            if (_surface.CanBlit)
            {
                _grContext?.Flush(_surface.Surface);
                _surface.Blit(context.Canvas);
            }
            else
            {
                var oldMatrix = context.Canvas.TotalMatrix;
                context.Canvas.ResetMatrix();
                _surface.Surface.Draw(context.Canvas, 0, 0, null);
                context.Canvas.SetMatrix(oldMatrix);
            }
        }

        public bool CanBlit => true;

        /// <inheritdoc />
        public void Draw(DrawingContextImpl context, SkRect sourceRect, SkRect destRect, SkSamplingOptions samplingOptions, SkPaint paint)
        {
            using var image = SnapshotImage();
            context.Canvas.DrawImageRect(image, sourceRect, destRect, samplingOptions, paint,
                SkCanvas.SrcRectConstraint.Fast);
        }

        /// <summary>
        /// Create Skia image snapshot from a surface.
        /// </summary>
        /// <returns>Image snapshot.</returns>
        public SkImage SnapshotImage()
        {
            return _surface.Surface.MakeImageSnapshot()!;
        }

        /// <summary>
        /// Create image info for given parameters.
        /// </summary>
        /// <param name="width">Width.</param>
        /// <param name="height">Height.</param>
        /// <param name="format">Format.</param>
        /// <returns></returns>
        private static SkImageInfo MakeImageInfo(int width, int height, PixelFormat? format)
        {
            var colorType = PixelFormatHelper.ResolveSkColorType(format);

            return new SkImageInfo(Math.Max(width, 1), Math.Max(height, 1), colorType, SkAlphaType.Premul);
        }

        /// <summary>
        /// Create info of a surface render target.
        /// </summary>
        public struct CreateInfo
        {
            /// <summary>
            /// Width of a render target.
            /// </summary>
            public int Width;

            /// <summary>
            /// Height of a render target.
            /// </summary>
            public int Height;

            /// <summary>
            /// Dpi used when rendering to a surface.
            /// </summary>
            public Vector Dpi;

            /// <summary>
            /// Pixel format of a render target.
            /// </summary>
            public PixelFormat? Format;

            /// <summary>
            /// Render text without Lcd rendering.
            /// </summary>
            public bool DisableTextLcdRendering;

            /// <summary>
            /// GPU-accelerated context (optional)
            /// </summary>
            public GrDirectContext? GrContext;

            public ISkiaGpu? Gpu;

            public INSkiaGpuRenderSession? Session;

            public bool DisableManualFbo;
            public bool UseScaledDrawing;
        }

        public bool HasRenderContextAffinity => _grContext != null;
        public IBitmapImpl CreateNonAffinedSnapshot()
        {
            if (!HasRenderContextAffinity)
                throw new InvalidOperationException();
            using var image = SnapshotImage();
            return new ImmutableBitmap(image.MakeRasterImage()!);
        }
    }
}
