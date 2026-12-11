using System;
using System.Collections.Generic;
using MicroCom.Runtime;

namespace Avalonia.Win32.DirectX;

internal static unsafe class D3D11Helpers
{
    /// <summary>
    /// Returns the DXGI adapters in the system order. The caller owns the returned adapters.
    /// </summary>
    public static List<IDXGIAdapter1> EnumerateAdapters()
    {
        var factoryGuid = MicroComRuntime.GetGuidFor(typeof(IDXGIFactory1));
        DirectXUnmanagedMethods.CreateDXGIFactory1(ref factoryGuid, out var pFactory);
        using var factory = MicroComRuntime.CreateProxyFor<IDXGIFactory1>(pFactory, true);
        var adapters = new List<IDXGIAdapter1>();
        void* pAdapter = null;
        for (ushort index = 0; factory.EnumAdapters1(index, &pAdapter) == 0; index++)
            adapters.Add(MicroComRuntime.CreateProxyFor<IDXGIAdapter1>(pAdapter, true));
        return adapters;
    }

    /// <summary>
    /// Creates a device on the given adapter, or on the default one if <paramref name="adapter"/> is null.
    /// </summary>
    public static ID3D11Device CreateDevice(IDXGIAdapter1? adapter, D3D_FEATURE_LEVEL[] featureLevels)
    {
        DirectXUnmanagedMethods.D3D11CreateDevice(adapter?.GetNativeIntPtr() ?? IntPtr.Zero,
            D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_UNKNOWN, IntPtr.Zero, 0, featureLevels, (uint)featureLevels.Length,
            7, out var pDevice, out _, null);
        return MicroComRuntime.CreateProxyFor<ID3D11Device>(pDevice, true);
    }
}
