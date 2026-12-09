using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Reactive;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// Skia render target that renders to a framebuffer surface. No gpu acceleration available.
    /// </summary>
    internal class FramebufferRenderTarget : IRenderTarget
    {
        private static readonly SkSurfaceProps s_surfaceProps = new(0, SkPixelGeometry.RGB_H);

        private readonly bool _useScaledDrawing;
        private SkImageInfo _currentImageInfo;
        private IntPtr _currentFramebufferAddress;
        private SkSurface? _framebufferSurface;
        private PixelFormatConversionShim? _conversionShim;
        private IDisposable? _preFramebufferCopyHandler;
        private IFramebufferRenderTarget? _renderTarget;
        private bool _hadConversionShim;

        /// <summary>
        /// Create new framebuffer render target using a target surface.
        /// </summary>
        /// <param name="platformSurface">Target surface.</param>
        /// <param name="useScaledDrawing">Tells the render target to scale to framebuffer dpi</param>
        public FramebufferRenderTarget(IFramebufferPlatformSurface platformSurface, bool useScaledDrawing = false)
        {
            _useScaledDrawing = useScaledDrawing;
            _renderTarget = platformSurface.CreateFramebufferRenderTarget();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _renderTarget?.Dispose();
            _renderTarget = null;
            FreeSurface();
        }

        public RenderTargetProperties Properties => new()
        {
            RetainsPreviousFrameContents = !_hadConversionShim
                                           && _renderTarget?.RetainsFrameContents == true,
            IsSuitableForDirectRendering = true
        };

        public PlatformRenderTargetState PlatformRenderTargetState =>
            _renderTarget?.State ?? PlatformRenderTargetState.Disposed;

        /// <inheritdoc />
        public IDrawingContextImpl CreateDrawingContext(IRenderTarget.RenderTargetSceneInfo sceneInfo,
            out RenderTargetDrawingContextProperties properties)
        {
            if (_renderTarget == null)
                throw new ObjectDisposedException(nameof(FramebufferRenderTarget));
            
            var framebuffer = _renderTarget.Lock(sceneInfo, out var lockProperties);
            
            var framebufferImageInfo = new SkImageInfo(framebuffer.Size.Width, framebuffer.Size.Height,
                framebuffer.Format.ToNSkiaColorType(),
                framebuffer.AlphaFormat.ToNSkiaAlphaType());

            CreateSurface(framebufferImageInfo, framebuffer);
            _hadConversionShim |= _conversionShim != null;

            var canvas = _framebufferSurface.Canvas;

            canvas.RestoreToCount(-1);
            canvas.Save();
            canvas.ResetMatrix();

            var createInfo = new DrawingContextImpl.CreateInfo
            {
                Surface = _framebufferSurface,
                Dpi = framebuffer.Dpi,
                ScaleDrawingToDpi = _useScaledDrawing
            };

            properties = new()
            {
                PreviousFrameIsRetained = !_hadConversionShim && lockProperties.PreviousFrameIsRetained
            };
            
            return new DrawingContextImpl(createInfo, _preFramebufferCopyHandler, canvas, framebuffer);
        }
        

        /// <summary>
        /// Check if two images info are compatible.
        /// </summary>
        /// <param name="currentImageInfo">Current.</param>
        /// <param name="desiredImageInfo">Desired.</param>
        /// <returns>True, if images are compatible.</returns>
        private static bool AreImageInfosCompatible(SkImageInfo currentImageInfo, SkImageInfo desiredImageInfo)
        {
            return currentImageInfo.Width == desiredImageInfo.Width &&
                   currentImageInfo.Height == desiredImageInfo.Height &&
                   currentImageInfo.ColorType == desiredImageInfo.ColorType;
        }

        /// <summary>
        /// Create Skia surface backed by given framebuffer.
        /// </summary>
        /// <param name="desiredImageInfo">Desired image info.</param>
        /// <param name="framebuffer">Backing framebuffer.</param>
        [MemberNotNull(nameof(_framebufferSurface))]
        private void CreateSurface(SkImageInfo desiredImageInfo, ILockedFramebuffer framebuffer)
        {
            if (_framebufferSurface != null && AreImageInfosCompatible(_currentImageInfo, desiredImageInfo) && _currentFramebufferAddress == framebuffer.Address)
            {
                return;
            }
            
            FreeSurface();
            
            _currentFramebufferAddress = framebuffer.Address;

            // A surface with a width/height of 0 is invalid and can't be created
            if (desiredImageInfo.Width <= 0 || desiredImageInfo.Height <= 0)
            {
                throw new ArgumentException(
                    $"Unable to create a surface with size {desiredImageInfo.Width}x{desiredImageInfo.Height}",
                    nameof(desiredImageInfo));
            }

            var surface = SkSurfaces.WrapPixels(desiredImageInfo, _currentFramebufferAddress, 
                (nuint)framebuffer.RowBytes, s_surfaceProps);

            // If surface cannot be created - try to create a compatibility shim first
            if (surface == null)
            {
                _conversionShim = new PixelFormatConversionShim(desiredImageInfo, framebuffer.Address);
                _preFramebufferCopyHandler = _conversionShim.SurfaceCopyHandler;

                surface = _conversionShim.Surface;
            }

            _framebufferSurface = surface ?? throw new Exception("Unable to create a surface for pixel format " +
                                                                 framebuffer.Format +
                                                                 " or pixel format translator");
            _currentImageInfo = desiredImageInfo;
        }

        /// <summary>
        /// Free Skia surface.
        /// </summary>
        private void FreeSurface()
        {
            _conversionShim?.Dispose();
            _conversionShim = null;
            _preFramebufferCopyHandler = null;

            _framebufferSurface?.Dispose();
            _framebufferSurface = null;
            _currentFramebufferAddress = IntPtr.Zero;
        }

        /// <summary>
        /// Converts non-compatible pixel formats using bitmap copies.
        /// </summary>
        private class PixelFormatConversionShim : IDisposable
        {
            private readonly SkBitmap _bitmap;
            private readonly SkImageInfo _destinationInfo;
            private readonly IntPtr _framebufferAddress;

            public PixelFormatConversionShim(SkImageInfo destinationInfo, IntPtr framebufferAddress)
            {
                _destinationInfo = destinationInfo;
                _framebufferAddress = framebufferAddress;

                // Create bitmap using default platform settings
                _bitmap = new SkBitmap();
                if (!_bitmap.TryAllocN32Pixels(destinationInfo.Width, destinationInfo.Height))
                {
                    _bitmap.Dispose();
                    throw new Exception("Unable to allocate pixels for the bitmap.");
                }

                SkColorType bitmapColorType;

                if (!CanCopyTo(_bitmap.Info, destinationInfo.ColorType))
                {
                    bitmapColorType = _bitmap.ColorType;
                    _bitmap.Dispose();

                    throw new Exception(
                        $"Unable to create pixel format shim for conversion from {bitmapColorType} to {destinationInfo.ColorType}");
                }

                var surface = SkSurfaces.WrapPixels(_bitmap.Info, _bitmap.Pixels, _bitmap.RowBytes, s_surfaceProps);

                if (surface == null)
                {
                    bitmapColorType = _bitmap.ColorType;
                    _bitmap.Dispose();

                    throw new Exception(
                        $"Unable to create pixel format shim surface for conversion from {bitmapColorType} to {destinationInfo.ColorType}");
                }

                Surface = surface;

                SurfaceCopyHandler = Disposable.Create(CopySurface);
            }

            /// <summary>
            /// Skia surface.
            /// </summary>
            public SkSurface Surface { get; }

            /// <summary>
            /// Handler to start conversion via surface copy.
            /// </summary>
            public IDisposable SurfaceCopyHandler { get; }

            /// <inheritdoc />
            public void Dispose()
            {
                Surface.Dispose();
                _bitmap.Dispose();
            }

            /// <summary>
            /// Convert and copy surface to a framebuffer.
            /// </summary>
            private void CopySurface()
            {
                using (var snapshot = Surface.MakeImageSnapshot())
                {
                    snapshot?.ReadPixels(_destinationInfo, _framebufferAddress, _destinationInfo.MinRowBytes, 0, 0,
                        SkImage.CachingHint.Disallow);
                }
            }

            /// <summary>
            /// Checks whether pixels of the given info can be converted to a color type.
            /// </summary>
            private static bool CanCopyTo(SkImageInfo info, SkColorType colorType)
            {
                if (colorType == SkColorType.Unknown)
                    return false;

                using var bitmap = new SkBitmap();
                return bitmap.TryAllocPixels(info.WithColorType(colorType).WithDimensions(1, 1));
            }
        }
    }
}
