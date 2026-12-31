using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Win32;
using Xunit;
using Win32Methods = Avalonia.Win32.Interop.UnmanagedMethods;

namespace Avalonia.IntegrationTests.Win32;

public class PopupImplTests
{
    [Fact]
    public void Resize_Should_Not_Truncate_Size_At_Fractional_Scaling()
    {
        using var parent = Win32Platform.Instance.CreateWindow();
        using var popup = new PopupImpl(parent);

        var suggestedRect = new Win32Methods.RECT { right = 800, bottom = 600 };
        var suggestedRectPointer = Marshal.AllocHGlobal(Marshal.SizeOf<Win32Methods.RECT>());

        try
        {
            Marshal.StructureToPtr(suggestedRect, suggestedRectPointer, false);
            Win32Methods.SendMessage(
                popup.Handle.Handle,
                (uint)Win32Methods.WindowsMessage.WM_DPICHANGED,
                new IntPtr((168 << 16) | 168),
                suggestedRectPointer);
        }
        finally
        {
            Marshal.FreeHGlobal(suggestedRectPointer);
        }

        Assert.Equal(1.75, popup.RenderScaling);

        var desiredSize = new Size(122d / popup.RenderScaling, 16d / popup.RenderScaling);
        popup.Resize(desiredSize, WindowResizeReason.Layout);

        Assert.True(RelativeTolerance(desiredSize.Width, popup.ClientSize.Width, 0.00005), $"Expected: {desiredSize.Width}, Actual: {popup.ClientSize.Width}");
    }

    private static bool RelativeTolerance(double a, double b, double tolerance)
    {
        var difference = Math.Abs(a - b);
        var scale = Math.Max(Math.Abs(a), Math.Abs(b));
        return difference <= tolerance * scale;
    }
}
