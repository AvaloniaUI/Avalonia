using System;
using System.Runtime.InteropServices;
using Avalonia.OpenGL.Egl;
using Avalonia.Win32.OpenGl.Angle;
using Xunit;

namespace Avalonia.IntegrationTests.Win32;

public class AngleExternalObjectsFeatureTests
{
    [Fact]
    public void Dispose_Releases_The_D3D11_Device_References()
    {
        var graphics = AngleWin32PlatformGraphicsFactory.TryCreate(null);
        if (graphics == null)
            Assert.Skip("ANGLE with Direct3D 11 is unavailable.");

        using var context = (EglContext)graphics.CreateContext();
        var device = ((AngleWin32EglDisplay)context.Display).GetDirect3DDevice();
        var before = GetReferenceCount(device);
        var feature = new AngleExternalObjectsFeature(context);
        feature.Dispose();

        Assert.Equal(before, GetReferenceCount(device));
        // The COM references must be released by Dispose, not by a proxy finalizer.
        GC.KeepAlive(feature);
    }

    private static int GetReferenceCount(IntPtr device)
    {
        Marshal.AddRef(device);
        return Marshal.Release(device);
    }
}
