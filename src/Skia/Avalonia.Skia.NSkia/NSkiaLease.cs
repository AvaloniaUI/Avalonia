using System;
using Avalonia.Metadata;
using Avalonia.Metal;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;
using Avalonia.OpenGL;
using Avalonia.Platform;
using Avalonia.Vulkan;

namespace Avalonia.Skia;

/// <summary>
/// An NSkia canvas whose content is drawn into a drawing context when the lease is disposed.
/// </summary>
[Unstable]
public sealed class NSkiaLease : IDisposable
{
    private readonly ISkiaTextureLease _lease;
    private readonly NSkiaDevice? _device;
    private readonly GrBackendTexture? _backendTexture;
    private readonly SkSurface _surface;
    private bool _platformLeased;
    private bool _isDisposed;

    private NSkiaLease(ISkiaTextureLease lease, NSkiaDevice? device, GrBackendTexture? backendTexture,
        SkSurface surface)
    {
        _lease = lease;
        _device = device;
        _backendTexture = backendTexture;
        _surface = surface;

        var canvas = surface.Canvas;
        canvas.Clear(SkColors.Transparent);
        canvas.SetMatrix(ToSkM44(lease.Transform));
    }

    /// <summary>
    /// Gets the canvas, with the transform of the drawing context.
    /// </summary>
    public SkCanvas SkCanvas => CheckLease(_surface.Canvas);

    /// <summary>
    /// Gets the surface of the canvas. It covers the clip bounds of the drawing context.
    /// </summary>
    public SkSurface SkSurface => CheckLease(_surface);

    /// <summary>
    /// Gets the GPU context of the canvas, or null when the canvas is not GPU-backed. All leases on a device share it.
    /// </summary>
    public GrDirectContext? GrContext
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return _device?.GrContext;
        }
    }

    /// <summary>
    /// Gets the opacity the drawing context currently applies. The lease does not apply it.
    /// </summary>
    public double CurrentOpacity => _lease.CurrentOpacity;

    /// <summary>
    /// Leases the platform graphics API, or returns null without a GPU. Dispose it before using the canvas again.
    /// </summary>
    public NSkiaPlatformGraphicsApiLease? TryLeasePlatformGraphicsApi()
    {
        CheckLease(this);

        if (_lease.PlatformGraphicsContext is not { } context)
            return null;

        _device?.GrContext?.FlushAndSubmit(_surface);
        _platformLeased = true;
        return new NSkiaPlatformGraphicsApiLease(this, context);
    }

    internal void EndPlatformLease()
    {
        _platformLeased = false;
        _device?.GrContext?.ResetContext();
    }

    /// <summary>
    /// Submits the drawing and draws it into the drawing context.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;

        try
        {
            if (_device != null)
            {
                _device.GrContext!.FlushAndSubmit(_surface);
                _device.OnDrawn(_lease.Texture, _backendTexture!);
            }

            _lease.Present();
        }
        finally
        {
            _surface.Dispose();
            _backendTexture?.Dispose();
            _lease.Dispose();
        }
    }

    private T CheckLease<T>(T value)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        if (_platformLeased)
            throw new InvalidOperationException("The underlying graphics API is currently leased");

        return value;
    }

    internal static NSkiaLease Create(ISkiaTextureLeaseFeature feature)
    {
        var lease = feature.Lease();

        try
        {
            if (TryCreate(lease) is { } result)
                return result;
        }
        catch
        {
            lease.Dispose();
            throw;
        }

        // NSkia cannot use the device.
        lease.Dispose();
        lease = feature.LeaseMemory();

        try
        {
            return TryCreate(lease) ?? throw new InvalidOperationException("Unable to create an NSkia surface");
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private static NSkiaLease? TryCreate(ISkiaTextureLease lease)
    {
        var texture = lease.Texture;

        if (texture is SkiaMemoryTexture memory)
        {
            var info = new SkImageInfo(memory.Size.Width, memory.Size.Height, SkColorType.RGBA_8888,
                SkAlphaType.Premul);

            return SkSurfaces.WrapPixels(info, memory.Address, (nuint)memory.RowBytes) is { } raster
                ? new NSkiaLease(lease, null, null, raster)
                : null;
        }

        var device = lease.GetOrCreateDeviceState(CreateDevice);

        if (device.GrContext is not { } context || device.Wrap(texture) is not { } backendTexture)
            return null;

        device.OnDrawing();

        var surface = SkSurfaces.WrapBackendTexture(context, backendTexture, GrSurfaceOrigin.TopLeft, 1,
            SkColorType.RGBA_8888, null, null);

        if (surface == null)
        {
            backendTexture.Dispose();
            return null;
        }

        return new NSkiaLease(lease, device, backendTexture, surface);
    }

    private static NSkiaDevice CreateDevice(IPlatformGraphicsContext context) => context switch
    {
        IGlContext gl => new GlNSkiaDevice(gl),
        IMetalDevice metal => new MetalNSkiaDevice(metal),
        IVulkanPlatformGraphicsContext vulkan => new VulkanNSkiaDevice(vulkan),
        _ => throw new NotSupportedException($"NSkia cannot draw with {context.GetType()}")
    };

    private static SkM44 ToSkM44(Matrix m)
    {
        // Column-major: column 0 holds M11, M12, 0, M13.
        ReadOnlySpan<float> columns = stackalloc float[16]
        {
            (float)m.M11, (float)m.M12, 0, (float)m.M13,
            (float)m.M21, (float)m.M22, 0, (float)m.M23,
            0, 0, 1, 0,
            (float)m.M31, (float)m.M32, 0, (float)m.M33
        };

        return SkM44.ColMajor(columns);
    }
}
