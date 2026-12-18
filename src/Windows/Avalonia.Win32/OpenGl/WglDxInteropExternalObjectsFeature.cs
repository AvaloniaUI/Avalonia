using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Logging;
using Avalonia.OpenGL;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.SourceGenerator;
using Avalonia.Win32.DirectX;
using MicroCom.Runtime;
using static Avalonia.OpenGL.GlConsts;
using static Avalonia.Win32.OpenGl.WglConsts;
using static Avalonia.Win32.Interop.UnmanagedMethods;

namespace Avalonia.Win32.OpenGl;

/// <summary>
/// Shares keyed mutex D3D11 textures with a WGL context via WGL_NV_DX_interop2.
/// GL and D3D11 access is ordered by the interop lock, keyed mutex operations are executed on a private
/// D3D11 device that lives on the same adapter as the GL context.
/// </summary>
internal sealed unsafe class WglDxInteropExternalObjectsFeature : IGlContextExternalObjectsFeature, IDisposable
{
    private static readonly string[] s_imageTypes =
        [KnownPlatformGraphicsExternalImageHandleTypes.D3D11TextureGlobalSharedHandle];

    private static readonly PlatformGraphicsExternalImageFormat[] s_formats =
        [PlatformGraphicsExternalImageFormat.R8G8B8A8UNorm, PlatformGraphicsExternalImageFormat.B8G8R8A8UNorm];

    private DeviceState? _device;

    private WglDxInteropExternalObjectsFeature(WglContext context, WglDxInteropInterface interop, DeviceState device,
        ulong luid)
    {
        Context = context;
        Interop = interop;
        _device = device;
        DeviceLuid = BitConverter.GetBytes(luid);
    }

    /// <summary>
    /// Must be called with the context being current.
    /// </summary>
    public static WglDxInteropExternalObjectsFeature? TryCreate(WglContext context)
    {
        var interop = WglDxInteropInterface.TryLoad();
        if (interop == null)
            return null;

        // The adapter can't be detected via wglDXOpenDeviceNV: some drivers accept devices from any adapter
        // and silently don't share anything. GL_DEVICE_LUID_EXT is provided by these extensions.
        var extensions = context.GlInterface.GetExtensions();
        if (!interop.IsGetUnsignedBytevEXTAvailable
            || !extensions.Contains("GL_EXT_memory_object_win32") && !extensions.Contains("GL_EXT_semaphore_win32"))
            return null;

        ulong luid = 0;
        interop.GetUnsignedBytevEXT(GL_DEVICE_LUID_EXT, (byte*)&luid);
        if (luid == 0)
            return null;

        try
        {
            return new WglDxInteropExternalObjectsFeature(context, interop, DeviceState.Create(interop, luid), luid);
        }
        catch (Exception e)
        {
            Logger.TryGet(LogEventLevel.Warning, "OpenGL")?.Log(null,
                "Unable to initialize WGL_NV_DX_interop2: {Exception}", e);
            return null;
        }
    }

    public IReadOnlyList<string> SupportedImportableExternalImageTypes => s_imageTypes;
    public IReadOnlyList<string> SupportedExportableExternalImageTypes => s_imageTypes;
    public IReadOnlyList<string> SupportedImportableExternalSemaphoreTypes => [];
    public IReadOnlyList<string> SupportedExportableExternalSemaphoreTypes => [];

    public IReadOnlyList<PlatformGraphicsExternalImageFormat> GetSupportedFormatsForExternalMemoryType(string type) =>
        s_imageTypes.Contains(type) ? s_formats : [];

    public CompositionGpuImportedImageSynchronizationCapabilities GetSynchronizationCapabilities(
        string imageHandleType) =>
        s_imageTypes.Contains(imageHandleType)
            ? CompositionGpuImportedImageSynchronizationCapabilities.KeyedMutex
            : default;

    public byte[]? DeviceLuid { get; }
    public byte[]? DeviceUuid => null;

    /// <summary>
    /// Returns true when the private D3D11 device was removed, the GL context is likely lost as well.
    /// </summary>
    public bool IsDeviceLost => _device is { } device && device.Device.DeviceRemovedReason != 0;

    internal WglContext Context { get; }
    internal WglDxInteropInterface Interop { get; }

    internal DeviceState Device =>
        _device ?? throw new ObjectDisposedException(nameof(WglDxInteropExternalObjectsFeature));

    public IGlExportableExternalImageTexture CreateImage(string type, PixelSize size,
        PlatformGraphicsExternalImageFormat format)
    {
        if (!s_imageTypes.Contains(type))
            throw new NotSupportedException("Unsupported external memory type");
        if (size.Width < 1 || size.Height < 1)
            throw new ArgumentOutOfRangeException(nameof(size));

        using (Context.EnsureCurrent())
        {
            var desc = new D3D11_TEXTURE2D_DESC
            {
                Format = ToDxgiFormat(format),
                Width = (uint)size.Width,
                Height = (uint)size.Height,
                ArraySize = 1,
                MipLevels = 1,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
                CPUAccessFlags = 0,
                // WGL_NV_DX_interop2 doesn't accept textures created with D3D11_RESOURCE_MISC_SHARED_NTHANDLE
                MiscFlags = D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX,
                BindFlags = D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE,
            };
            using var texture = Device.Device.CreateTexture2D(&desc, IntPtr.Zero);
            IntPtr handle;
            using (var resource = texture.QueryInterface<IDXGIResource>())
                handle = resource.SharedHandle;
            var properties = new PlatformGraphicsExternalImageProperties
            {
                Width = size.Width,
                Height = size.Height,
                Format = format
            };
            return new WglDxInteropTexture(this, texture, properties,
                new PlatformHandle(handle, KnownPlatformGraphicsExternalImageHandleTypes.D3D11TextureGlobalSharedHandle));
        }
    }

    public IGlExternalImageTexture ImportImage(IPlatformHandle handle,
        PlatformGraphicsExternalImageProperties properties)
    {
        if (handle.HandleDescriptor != KnownPlatformGraphicsExternalImageHandleTypes.D3D11TextureGlobalSharedHandle)
            throw new NotSupportedException("Unsupported external memory type");
        if (!s_formats.Contains(properties.Format))
            throw new NotSupportedException("Unsupported external memory format");

        using (Context.EnsureCurrent())
        {
            var guid = MicroComRuntime.GetGuidFor(typeof(ID3D11Texture2D));
            using var opened = Device.Device.OpenSharedResource(handle.Handle, &guid);
            using var texture = opened.QueryInterface<ID3D11Texture2D>();
            return new WglDxInteropTexture(this, texture, properties, null);
        }
    }

    public IGlExportableExternalImageTexture CreateSemaphore(string type) =>
        throw new NotSupportedException();

    public IGlExternalSemaphore ImportSemaphore(IPlatformHandle handle) =>
        throw new NotSupportedException();

    private static DXGI_FORMAT ToDxgiFormat(PlatformGraphicsExternalImageFormat format) => format switch
    {
        PlatformGraphicsExternalImageFormat.R8G8B8A8UNorm => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM,
        PlatformGraphicsExternalImageFormat.B8G8R8A8UNorm => DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
        _ => throw new NotSupportedException("Unsupported external memory format")
    };

    /// <summary>
    /// Must be called with the context being current.
    /// </summary>
    public void Dispose()
    {
        _device?.Dispose();
        _device = null;
    }

    internal sealed class DeviceState : IDisposable
    {
        private readonly WglDxInteropInterface _interop;
        public ID3D11Device Device { get; }
        public IntPtr InteropHandle { get; }

        private DeviceState(WglDxInteropInterface interop, ID3D11Device device, IntPtr interopHandle)
        {
            _interop = interop;
            Device = device;
            InteropHandle = interopHandle;
        }

        public static DeviceState Create(WglDxInteropInterface interop, ulong luid)
        {
            ID3D11Device device;
            var adapters = D3D11Helpers.EnumerateAdapters();
            try
            {
                var adapter = adapters.FirstOrDefault(a => a.Desc1.AdapterLuid == luid)
                    ?? throw new OpenGlException("Unable to find the DXGI adapter used by the OpenGL context");
                // Drivers can refuse wglDXOpenDeviceNV for feature levels below 11
                device = D3D11Helpers.CreateDevice(adapter,
                    [D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0]);
            }
            finally
            {
                foreach (var adapter in adapters)
                    adapter.Dispose();
            }

            var interopHandle = interop.DXOpenDeviceNV((void*)device.GetNativeIntPtr());
            if (interopHandle == IntPtr.Zero)
            {
                var error = Marshal.GetLastSystemError();
                device.Dispose();
                throw new OpenGlException("wglDXOpenDeviceNV failed: " + error);
            }

            return new DeviceState(interop, device, interopHandle);
        }

        public void Dispose()
        {
            _interop.DXCloseDeviceNV(InteropHandle);
            Device.Dispose();
        }
    }
}

/// <summary>
/// A keyed mutex D3D11 texture registered with WGL_NV_DX_interop2. The GL texture is only valid for use between
/// <see cref="AcquireKeyedMutex"/> and <see cref="ReleaseKeyedMutex"/> calls, those also lock and unlock
/// the interop object.
/// </summary>
internal sealed unsafe class WglDxInteropTexture : IGlExportableExternalImageTexture
{
    private readonly WglDxInteropExternalObjectsFeature _owner;
    private readonly IPlatformHandle? _handle;
    private ID3D11Texture2D? _texture;
    private IDXGIKeyedMutex? _mutex;
    private IntPtr _interopObject;
    private bool _locked;

    public WglDxInteropTexture(WglDxInteropExternalObjectsFeature owner, ID3D11Texture2D texture,
        PlatformGraphicsExternalImageProperties properties, IPlatformHandle? handle)
    {
        _owner = owner;
        _handle = handle;
        Properties = properties;
        var gl = owner.Context.GlInterface;
        var device = owner.Device;
        TextureId = gl.GenTexture();
        _interopObject = owner.Interop.DXRegisterObjectNV(device.InteropHandle, (void*)texture.GetNativeIntPtr(),
            (uint)TextureId, GL_TEXTURE_2D, WGL_ACCESS_READ_WRITE_NV);
        if (_interopObject == IntPtr.Zero)
        {
            var error = Marshal.GetLastSystemError();
            gl.DeleteTexture(TextureId);
            throw new OpenGlException("wglDXRegisterObjectNV failed: " + error);
        }

        _texture = texture.CloneReference();
        try
        {
            _mutex = texture.QueryInterface<IDXGIKeyedMutex>();
        }
        catch
        {
            // Not a keyed mutex texture, AcquireKeyedMutex will throw
        }
    }

    public int TextureId { get; private set; }
    public int InternalFormat => GL_RGBA8;
    public int TextureType => GL_TEXTURE_2D;
    public PlatformGraphicsExternalImageProperties Properties { get; }

    public IPlatformHandle GetHandle() =>
        _handle ?? throw new InvalidOperationException("Imported textures can't be exported");

    private IDXGIKeyedMutex Mutex =>
        _mutex ?? throw new NotSupportedException("The texture wasn't created with a keyed mutex");

    private IntPtr InteropObject => _interopObject != IntPtr.Zero
        ? _interopObject
        : throw new ObjectDisposedException(nameof(WglDxInteropTexture));

    public void AcquireKeyedMutex(uint key)
    {
        if (_locked)
            throw new InvalidOperationException("The texture is already locked");
        var mutex = Mutex;
        mutex.AcquireSync(key, int.MaxValue);
        var obj = InteropObject;
        if (!_owner.Interop.DXLockObjectsNV(_owner.Device.InteropHandle, 1, &obj))
        {
            var error = Marshal.GetLastSystemError();
            mutex.ReleaseSync(key);
            throw new OpenGlException("wglDXLockObjectsNV failed: " + error);
        }

        _locked = true;
    }

    public void ReleaseKeyedMutex(uint key)
    {
        if (!_locked)
            throw new InvalidOperationException("The texture is not locked");
        var obj = InteropObject;
        _locked = false;
        try
        {
            if (!_owner.Interop.DXUnlockObjectsNV(_owner.Device.InteropHandle, 1, &obj))
                throw new OpenGlException("wglDXUnlockObjectsNV failed: " + Marshal.GetLastSystemError());
        }
        finally
        {
            Mutex.ReleaseSync(key);
        }
    }

    public void Dispose()
    {
        if (_interopObject != IntPtr.Zero && !_owner.Context.IsDisposed)
        {
            try
            {
                using (_owner.Context.EnsureCurrent())
                {
                    var device = _owner.Device;
                    if (_locked)
                    {
                        var obj = _interopObject;
                        _owner.Interop.DXUnlockObjectsNV(device.InteropHandle, 1, &obj);
                    }

                    _owner.Interop.DXUnregisterObjectNV(device.InteropHandle, _interopObject);
                    _owner.Context.GlInterface.DeleteTexture(TextureId);
                }
            }
            catch
            {
                // The context or the device is likely lost, nothing to free
            }
        }

        _interopObject = IntPtr.Zero;
        _locked = false;
        TextureId = 0;
        _mutex?.Dispose();
        _mutex = null;
        _texture?.Dispose();
        _texture = null;
    }
}

internal unsafe partial class WglDxInteropInterface
{
    private WglDxInteropInterface() => Initialize(wglGetProcAddress);

    /// <summary>
    /// Must be called with a WGL context being current.
    /// </summary>
    public static WglDxInteropInterface? TryLoad()
    {
        var getExtensionsString = wglGetProcAddress("wglGetExtensionsStringARB");
        if (getExtensionsString == IntPtr.Zero)
            return null;
        var extensions = Marshal.PtrToStringAnsi(
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)getExtensionsString)(wglGetCurrentDC()));
        if (extensions == null || !extensions.Split(' ').Contains("WGL_NV_DX_interop2"))
            return null;
        try
        {
            return new WglDxInteropInterface();
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
    }

    [GetProcAddress("wglDXOpenDeviceNV")]
    public partial IntPtr DXOpenDeviceNV(void* dxDevice);

    [GetProcAddress("wglDXCloseDeviceNV")]
    public partial bool DXCloseDeviceNV(IntPtr device);

    [GetProcAddress("wglDXRegisterObjectNV")]
    public partial IntPtr DXRegisterObjectNV(IntPtr device, void* dxObject, uint name, int type, int access);

    [GetProcAddress("wglDXUnregisterObjectNV")]
    public partial bool DXUnregisterObjectNV(IntPtr device, IntPtr obj);

    [GetProcAddress("wglDXLockObjectsNV")]
    public partial bool DXLockObjectsNV(IntPtr device, int count, IntPtr* objects);

    [GetProcAddress("wglDXUnlockObjectsNV")]
    public partial bool DXUnlockObjectsNV(IntPtr device, int count, IntPtr* objects);

    [GetProcAddress("glGetUnsignedBytevEXT", true)]
    public partial void GetUnsignedBytevEXT(int pname, byte* data);
}
