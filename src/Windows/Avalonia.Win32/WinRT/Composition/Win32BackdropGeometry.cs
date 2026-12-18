using System;

namespace Avalonia.Win32.WinRT.Composition;

internal sealed record Win32BackdropGeometry(Thickness Inset, double? CornerRadius)
{
    public static Win32BackdropGeometry Default { get; } = new(default, null);

    public bool IsDefault => Inset == default && CornerRadius is null;

    public RoundedRect ToPixels(PixelSize size, double scaling, double defaultRadiusInPixels)
    {
        if (IsDefault)
            return new RoundedRect(new Rect(size.ToSize(1)), defaultRadiusInPixels);

        var left = Inset.Left * scaling;
        var top = Inset.Top * scaling;
        var right = size.Width - Inset.Right * scaling;
        var bottom = size.Height - Inset.Bottom * scaling;
        if (right <= left || bottom <= top)
            return default;

        var bounds = new Rect(left, top, right - left, bottom - top);
        var radius = CornerRadius is { } value ? value * scaling : defaultRadiusInPixels;
        return new RoundedRect(bounds, Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2));
    }
}
