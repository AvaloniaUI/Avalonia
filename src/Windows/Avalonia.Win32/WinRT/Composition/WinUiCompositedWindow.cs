using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using Avalonia.OpenGL.Egl;
using Avalonia.Platform;
using Avalonia.Reactive;
using Avalonia.Rendering.Composition;
using Avalonia.Win32.DirectX;
using MicroCom.Runtime;

namespace Avalonia.Win32.WinRT.Composition;

internal class WinUiCompositedWindow : ISwapchainVisualHost, IDisposable
{
    public EglGlPlatformSurface.IEglWindowGlPlatformSurfaceInfo WindowInfo { get; }
    private readonly WinUiCompositionShared _shared;
    private readonly float? _defaultBackdropCornerRadius;
    private ICompositionRoundedRectangleGeometry? _backdropClip;
    private Win32BackdropGeometry? _backdropGeometry;
    private PixelSize _backdropSize;
    private double _backdropScaling;
    private bool _backdropClipIsEmpty;
    private readonly IVisual? _micaLight;
    private readonly IVisual? _micaDark;
    private readonly IVisual _blur;
    private readonly IVisual _visual;
    private PixelSize _size;
    private BlurEffect? _appliedBlurEffect;
    private readonly ICompositionSurfaceBrush _surfaceBrush;
    private readonly ICompositionTarget _target;
    private ICompositionSurface? _swapchainSurface;

    public void Dispose()
    {
        lock (_shared.SyncRoot)
        {
            _swapchainSurface?.Dispose();
            _backdropClip?.Dispose();
            _blur.Dispose();
            _micaLight?.Dispose();
            _micaDark?.Dispose();
            _visual.Dispose();
            _surfaceBrush.Dispose();
            _target.Dispose();
        }
    }

    public WinUiCompositedWindow(EglGlPlatformSurface.IEglWindowGlPlatformSurfaceInfo info,
        WinUiCompositionShared shared, float? backdropCornerRadius)
    {
        WindowInfo = info;
        _shared = shared;
        _defaultBackdropCornerRadius = backdropCornerRadius;
        using var desktopTarget = shared.DesktopInterop.CreateDesktopWindowTarget(WindowInfo.Handle, 0);
        _target = desktopTarget.QueryInterface<ICompositionTarget>();

        
        using var container = shared.Compositor.CreateContainerVisual();
        using var containerVisual = container.QueryInterface<IVisual>();
        using var containerVisual2 = container.QueryInterface<IVisual2>();
        containerVisual2.SetRelativeSizeAdjustment(new Vector2(1, 1));
        using var containerChildren = container.Children;

        _target.SetRoot(containerVisual);

        _blur = WinUiCompositionUtils.CreateBlurVisual(shared.Compositor, shared.BlurBrush);
        if (shared.MicaBrushLight != null)
        {
            _micaLight = WinUiCompositionUtils.CreateBlurVisual(shared.Compositor, shared.MicaBrushLight);
            containerChildren.InsertAtTop(_micaLight);
        }   
        
        if (shared.MicaBrushDark != null)
        {
            _micaDark = WinUiCompositionUtils.CreateBlurVisual(shared.Compositor, shared.MicaBrushDark);
            containerChildren.InsertAtTop(_micaDark);
        }

        containerChildren.InsertAtTop(_blur);
        using var spriteVisual = shared.Compositor.CreateSpriteVisual();
        _visual = spriteVisual.QueryInterface<IVisual>();
        containerChildren.InsertAtTop(_visual);

        _surfaceBrush = shared.Compositor.CreateSurfaceBrush();
        using var compositionBrush = _surfaceBrush.QueryInterface<ICompositionBrush>();
        spriteVisual.SetBrush(compositionBrush);
        _target.SetRoot(containerVisual);
    }

    public void SetSurface(ICompositionSurface surface) => _surfaceBrush.SetSurface(surface);

    public void SetSwapchainContent(IUnknown swapchain)
    {
        Debug.Assert(Monitor.IsEntered(_shared.SyncRoot));

        using var interop = _shared.Compositor.QueryInterface<ICompositorInterop>();
        var surface = interop.CreateCompositionSurfaceForSwapChain(swapchain);
        _surfaceBrush.SetSurface(surface);
        _swapchainSurface?.Dispose();
        _swapchainSurface = surface;
    }

    // Called from the render thread with the transaction (SyncRoot) held, so effect changes
    // are applied within the same composition batch as the frame they belong to.
    public void ApplyEffects(in IRenderTarget.RenderTargetSceneInfo sceneInfo)
    {
        Debug.Assert(Monitor.IsEntered(_shared.SyncRoot));

        var platformInfo = sceneInfo.PlatformSpecificSceneInfo as Win32TopLevelSceneInfo;
        var wasClipEmpty = _backdropClipIsEmpty;
        UpdateBackdropClip(platformInfo?.BackdropGeometry ?? Win32BackdropGeometry.Default, sceneInfo.Scaling);

        var blurEffect = sceneInfo.TransparencyLevel switch
        {
            CompositionTransparencyLevel.AcrylicBlur => BlurEffect.Acrylic,
            CompositionTransparencyLevel.Mica when platformInfo?.ThemeVariant == PlatformThemeVariant.Dark =>
                BlurEffect.MicaDark,
            CompositionTransparencyLevel.Mica => BlurEffect.MicaLight,
            _ => BlurEffect.None
        };
        if (_appliedBlurEffect == blurEffect && wasClipEmpty == _backdropClipIsEmpty)
            return;

        _blur.SetIsVisible(!_backdropClipIsEmpty && (blurEffect == BlurEffect.Acrylic ||
            (blurEffect == BlurEffect.MicaLight && _micaLight == null) ||
            (blurEffect == BlurEffect.MicaDark && _micaDark == null)) ? 1 : 0);
        _micaLight?.SetIsVisible(!_backdropClipIsEmpty && blurEffect == BlurEffect.MicaLight ? 1 : 0);
        _micaDark?.SetIsVisible(!_backdropClipIsEmpty && blurEffect == BlurEffect.MicaDark ? 1 : 0);
        _appliedBlurEffect = blurEffect;
    }

    private void UpdateBackdropClip(Win32BackdropGeometry geometry, double scaling)
    {
        if (!WinUiCompositionUtils.IsBackdropClipSupported ||
            (_backdropGeometry == geometry && _backdropSize == _size && _backdropScaling == scaling))
            return;

        if (geometry.IsDefault && _defaultBackdropCornerRadius is null)
        {
            if (_backdropClip is { } oldClip)
            {
                _blur.SetClip(null!);
                _micaLight?.SetClip(null!);
                _micaDark?.SetClip(null!);
                oldClip.Dispose();
                _backdropClip = null;
            }

            _backdropClipIsEmpty = false;
        }
        else
        {
            _backdropClip ??= WinUiCompositionUtils.ClipBackdrop(_shared.Compositor, _blur, _micaLight, _micaDark);
            var clip = geometry.ToPixels(_size, scaling, _defaultBackdropCornerRadius ?? 0);
            var bounds = clip.Rect;
            _backdropClip.SetOffset(new Vector2((float)bounds.X, (float)bounds.Y));
            _backdropClip.SetSize(new Vector2((float)bounds.Width, (float)bounds.Height));
            _backdropClip.SetCornerRadius(new Vector2((float)clip.RadiiTopLeft.X));
            _backdropClipIsEmpty = bounds.Width <= 0 || bounds.Height <= 0;
        }

        _backdropGeometry = geometry;
        _backdropSize = _size;
        _backdropScaling = scaling;
    }

    public IDisposable BeginTransaction()
    {
        Monitor.Enter(_shared.SyncRoot);
        return Disposable.Create(() => Monitor.Exit(_shared.SyncRoot));
    }

    public void ResizeIfNeeded(PixelSize size)
    {
        Debug.Assert(Monitor.IsEntered(_shared.SyncRoot));

        if (_size != size)
        {
            _visual.SetSize(new Vector2(size.Width, size.Height));
            _size = size;
        }
    }
}
