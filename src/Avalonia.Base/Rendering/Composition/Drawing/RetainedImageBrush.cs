using System;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

/// <summary>
/// An image brush that holds its own reference to the bitmap, so immutable content can paint with it
/// after the source <see cref="Media.Imaging.Bitmap"/> has been disposed. The content that captured
/// the brush owns it and disposes it.
/// </summary>
internal sealed class RetainedImageBrush : ImmutableTileBrush, IImageBrush, IImageBrushSource, IDisposable
{
    public RetainedImageBrush(IImageBrush source, IRef<IBitmapImpl> bitmap) : base(source)
        => Bitmap = bitmap.Clone();

    public IImageBrushSource Source => this;

    public IRef<IBitmapImpl>? Bitmap { get; private set; }

    public void Dispose()
    {
        Bitmap?.Dispose();
        Bitmap = null;
    }
}
