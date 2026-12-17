using System;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Metadata;
using Avalonia.Platform;
using Avalonia.Rendering.Composition.Drawing;

namespace Avalonia.Media
{
    [NotClientImplementable]
    public interface ISceneBrush : ITileBrush
    {
        ISceneBrushContent? CreateContent();

        /// <summary>
        /// Wraps content captured with <see cref="RenderDataCapture.Snapshot"/> as an immutable
        /// brush, or returns a transparent brush when there is none. The wrapper captures the
        /// tile-brush properties, so nothing reads the live <see cref="AvaloniaObject"/> after
        /// this returns.
        /// </summary>
        internal static IImmutableBrush Snapshot(ISceneBrushContent? content) =>
            content != null
                ? new EmbeddedSceneBrushContent(content)
                : Brushes.Transparent;
    }
    
    [NotClientImplementable]
    public interface ISceneBrushContent : IImmutableBrush, IDisposable
    {
        ITileBrush Brush { get; }
        Rect Rect { get; }
        void Render(IDrawingContextImpl context, Matrix? transform);
        internal bool UseScalableRasterization { get; }
    }

    internal class ImmutableSceneBrush : ImmutableTileBrush
    {
        public ImmutableSceneBrush(ITileBrush source) : base(source)
        {
        }
    }
}
