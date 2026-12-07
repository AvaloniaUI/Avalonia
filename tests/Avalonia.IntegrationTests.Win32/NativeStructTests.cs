using System;
using System.Runtime.InteropServices;
using Xunit;
using static Avalonia.Win32.Interop.UnmanagedMethods;

namespace Avalonia.IntegrationTests.Win32;

public class NativeStructTests
{
    [Fact]
    public void NcCalcSizeParams_Has_The_Native_Size()
    {
        // Three rectangles and a pointer to a WINDOWPOS.
        var expected = 3 * Marshal.SizeOf<RECT>() + IntPtr.Size;

        Assert.Equal(expected, Marshal.SizeOf<NCCALCSIZE_PARAMS>());
    }
}
