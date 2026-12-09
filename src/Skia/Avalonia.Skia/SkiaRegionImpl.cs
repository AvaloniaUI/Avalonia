using System;
using System.Collections.Generic;
using Avalonia.Platform;
using Avalonia.NSkia;

namespace Avalonia.Skia;

internal class SkiaRegionImpl : IPlatformRenderInterfaceRegion
{
    private SkRegion? _region = new();
    public SkRegion Region => _region ?? throw new ObjectDisposedException(nameof(SkiaRegionImpl));
    private bool _rectsValid;
    private List<LtrbPixelRect>? _rects;
    private SkRegion.Iterator? _rectIterator;
    public void Dispose()
    {
        _rectIterator?.Dispose();
        _rectIterator = null;
        _region?.Dispose();
        _region = null;
    }

    public void AddRect(LtrbPixelRect rect)
    {
        _rectsValid = false;
        Region.ApplyOp(new SkIRect { Left = rect.Left, Top = rect.Top, Right = rect.Right, Bottom = rect.Bottom },
            SkRegion.Op.Union);
    }

    public void Reset()
    {
        _rectsValid = false;
        Region.SetEmpty();
    }

    public bool IsEmpty => Region.IsEmpty;
    public LtrbPixelRect Bounds => Region.Bounds.ToAvaloniaLtrbPixelRect();

    public IList<LtrbPixelRect> Rects
    {
        get
        {
            _rects ??= new();
            if (!_rectsValid)
            {
                _rects.Clear();
                var iter = _rectIterator ??= new SkRegion.Iterator();
                for (iter.Reset(Region); !iter.Done(); iter.Next())
                    _rects.Add(iter.Rect.ToAvaloniaLtrbPixelRect());
            }
            return _rects;
        }
    }

    public bool Intersects(LtrbRect rect) => Region.Intersects(
        new SkIRect
        {
            Left = (int)rect.Left, Top = (int)rect.Top,
            Right = (int)Math.Ceiling(rect.Right), Bottom = (int)Math.Ceiling(rect.Bottom)
        });

    public bool Contains(Point pt) => Region.Contains((int)pt.X, (int)pt.Y);
}
