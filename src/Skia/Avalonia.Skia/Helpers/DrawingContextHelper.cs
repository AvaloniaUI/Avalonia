using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Metadata;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.NSkia;
using SkiaSharp;

namespace Avalonia.Skia.Helpers
{
    public static class DrawingContextHelper
    {
        /// <inheritdoc cref="RenderAsync(SKCanvas, Visual, Rect, Vector)"/>.
        public static Task RenderAsync(SKCanvas canvas, Visual visual)
        {
            return RenderAsync(canvas, visual, visual.Bounds, SkiaPlatform.DefaultDpi);
        }

        /// <summary>
        /// Renders Avalonia visual into a SKCanvas instance.
        /// This is useful in scenarios where canvas is not controlled by application, but received from another non avalonia api
        /// like: SKCanvas canvas = SKDocument.BeginPage(...);
        /// </summary>
        /// <remarks>
        /// The visual is rasterized at <paramref name="dpi"/> and drawn into the canvas as an image, in device space
        /// at one unit per device-independent pixel.
        /// </remarks>
        /// <param name="canvas">Skia canvas to render into.</param>
        /// <param name="visual">Avalonia visual.</param>
        /// <param name="clipRect">Clipping rectangle.</param>
        /// <param name="dpi">Dpi of drawings.</param>
        public static Task RenderAsync(SKCanvas canvas, Visual visual, Rect clipRect, Vector dpi)
        {
            ArgumentNullException.ThrowIfNull(canvas);
            ArgumentNullException.ThrowIfNull(visual);

            var width = (int)Math.Ceiling(clipRect.Width * dpi.X / SkiaPlatform.DefaultDpi.X);
            var height = (int)Math.Ceiling(clipRect.Height * dpi.Y / SkiaPlatform.DefaultDpi.Y);

            if (width <= 0 || height <= 0)
                return Task.CompletedTask;

            var info = new SkImageInfo(width, height, SkColorType.RGBA_8888, SkAlphaType.Premul);
            using var surface = SkSurfaces.Raster(info)
                ?? throw new InvalidOperationException("Unable to create a raster surface");

            using (var drawingContextImpl = new DrawingContextImpl(new DrawingContextImpl.CreateInfo
                   {
                       Canvas = surface.Canvas,
                       Dpi = dpi,
                       ScaleDrawingToDpi = true,
                       DisableSubpixelTextRendering = true,
                   }))
            using (var drawingContext = new PlatformDrawingContext(drawingContextImpl, false))
            {
                ImmediateRenderer.Render(drawingContext, visual, clipRect);
            }

            if (!surface.PeekPixels(out var pixmap))
                throw new InvalidOperationException("Unable to read the rendered pixels");

            var skiaSharpInfo = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var image = SKImage.FromPixels(skiaSharpInfo, pixmap.Address, (int)pixmap.RowBytes)
                ?? throw new InvalidOperationException("Unable to wrap the rendered pixels");

            canvas.Save();
            canvas.ResetMatrix();
            canvas.DrawImage(image, SKRect.Create((float)clipRect.Width, (float)clipRect.Height),
                new SKSamplingOptions(SKFilterMode.Linear));
            canvas.Restore();

            return Task.CompletedTask;
        }

        /// <summary>
        /// Renders Avalonia visual into a <see cref="SkCanvas"/> instance.
        /// </summary>
        /// <param name="canvas">Skia canvas to render into.</param>
        /// <param name="visual">Avalonia visual.</param>
        /// <param name="clipRect">Clipping rectangle.</param>
        /// <param name="dpi">Dpi of drawings.</param>
        internal static Task RenderAsync(SkCanvas canvas, Visual visual, Rect clipRect, Vector dpi)
        {
            using var drawingContextImpl = WrapSkiaCanvas(canvas, dpi);
            using var drawingContext = new PlatformDrawingContext(drawingContextImpl, false);
            ImmediateRenderer.Render(drawingContext, visual, clipRect);
            return Task.CompletedTask;
        }

        internal static IDrawingContextImpl WrapSkiaCanvas(SkCanvas canvas, Vector dpi)
        {
            var createInfo = new DrawingContextImpl.CreateInfo
            {
                Canvas = canvas,
                Dpi = dpi,
                DisableSubpixelTextRendering = true,
            };

            return new DrawingContextImpl(createInfo);
        }

        public static bool TryCreateDashEffect(IPen? pen, [NotNullWhen(true)] out SKPathEffect? effect)
        {
            if (pen?.DashStyle?.Dashes != null && pen.DashStyle.Dashes.Count > 0)
            {
                var srcDashes = pen.DashStyle.Dashes;

                var count = srcDashes.Count % 2 == 0 ? srcDashes.Count : srcDashes.Count * 2;

                var dashesArray = new float[count];

                for (var i = 0; i < count; ++i)
                {
                    dashesArray[i] = (float)srcDashes[i % srcDashes.Count] * (float)pen.Thickness;
                }

                var offset = (float)(pen.DashStyle.Offset * pen.Thickness);
                effect = SKPathEffect.CreateDash(dashesArray, offset);
                return true;
            }

            effect = null;
            return false;
        }

        /// <summary>
        /// Creates a dash path effect for a pen.
        /// </summary>
        /// <param name="pen">The pen.</param>
        /// <param name="effect">The effect, or null when the pen has no dashes.</param>
        /// <returns><c>true</c> when an effect was created.</returns>
        internal static bool TryCreateSkDashEffect(IPen? pen, [NotNullWhen(true)] out SkPathEffect? effect)
        {
            if (pen?.DashStyle?.Dashes != null && pen.DashStyle.Dashes.Count > 0)
            {
                var srcDashes = pen.DashStyle.Dashes;

                var count = srcDashes.Count % 2 == 0 ? srcDashes.Count : srcDashes.Count * 2;

                Span<float> dashesArray = count <= 64 ? stackalloc float[count] : new float[count];

                for (var i = 0; i < count; ++i)
                {
                    dashesArray[i] = (float)srcDashes[i % srcDashes.Count] * (float)pen.Thickness;
                }

                var offset = (float)(pen.DashStyle.Offset * pen.Thickness);
                // Null when Skia rejects the intervals; the stroke is then drawn without dashes.
                effect = SkDashPathEffect.Make(dashesArray, offset);
                return effect != null;
            }

            effect = null;
            return false;
        }
    }
}
