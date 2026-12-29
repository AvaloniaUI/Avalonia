using System;
using System.Runtime.InteropServices;
using Avalonia.Metal;
using Avalonia.Platform;
using Avalonia.Skia.RenderTests;
using Xunit;

namespace Avalonia.Skia.NSkia.UnitTests;

public enum TestBackend
{
    Raster,
    Gl,
    Vulkan,
    Metal
}

internal static class TestGpu
{
    /// <summary>
    /// Creates the graphics context of a backend, or skips the test where the backend is not available.
    /// </summary>
    public static IPlatformGraphicsContext? Create(TestBackend backend)
    {
        switch (backend)
        {
            case TestBackend.Gl:
                Assert.SkipUnless(MesaSoftwareRenderer.GlEnabled, "Software GL is disabled");
                return GetContext(MesaSoftwareRenderer.Gl);
            case TestBackend.Vulkan:
                Assert.SkipUnless(MesaSoftwareRenderer.VulkanEnabled, "Software Vulkan is not available");
                return GetContext(MesaSoftwareRenderer.Vulkan);
            case TestBackend.Metal:
                Assert.SkipUnless(OperatingSystem.IsMacOS(), "Metal is only available on macOS");
                return new MetalDevice();
            default:
                return null;
        }
    }

    private static IPlatformGraphicsContext GetContext(IPlatformGraphics graphics) =>
        graphics.UsesSharedContext ? graphics.GetSharedContext() : graphics.CreateContext();

    private sealed class MetalDevice : IMetalDevice
    {
        private const string ObjC = "/usr/lib/libobjc.dylib";

        public MetalDevice()
        {
            Device = MTLCreateSystemDefaultDevice();
            Assert.NotEqual(IntPtr.Zero, Device);
            CommandQueue = objc_msgSend(Device, sel_registerName("newCommandQueue"));
        }

        public IntPtr Device { get; }

        public IntPtr CommandQueue { get; }

        public bool IsLost => false;

        public IDisposable EnsureCurrent() => new Scope();

        public object? TryGetFeature(Type featureType) => null;

        public void Dispose()
        {
            var release = sel_registerName("release");
            objc_msgSend(CommandQueue, release);
            objc_msgSend(Device, release);
        }

        [DllImport("/System/Library/Frameworks/Metal.framework/Metal")]
        private static extern IntPtr MTLCreateSystemDefaultDevice();

        [DllImport(ObjC)]
        private static extern IntPtr sel_registerName(string name);

        [DllImport(ObjC)]
        private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);

        private sealed class Scope : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
