using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.Reactive;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.Rendering;

public class CompositorBitmapCacheLayerTests : CompositorTestsBase
{
    [Fact]
    public void Layer_Is_Freed_With_The_Graphics_Context_Current_When_The_Visual_Is_Removed()
    {
        var graphics = new TrackingGraphics();
        var backend = new TrackingBackendContext();
        using var services = new CompositorTestServices(new Size(200, 200), CreateRenderInterface(backend), graphics);

        services.TopLevel.Content = CreateCachedBorder();
        services.RunJobs();
        var layer = Assert.Single(backend.Layers);

        services.TopLevel.Content = null;
        services.RunJobs();

        Assert.Equal(1, layer.DisposeCount);
        Assert.True(layer.WasContextCurrentOnDispose);
        Assert.Equal(0, graphics.Context.CurrentDepth);
    }

    [Fact]
    public void Layer_Is_Still_Freed_And_The_Error_Logged_When_The_Context_Cannot_Be_Made_Current()
    {
        var graphics = new TrackingGraphics();
        var backend = new TrackingBackendContext();
        var messages = new List<string>();
        using var services = new CompositorTestServices(new Size(200, 200), CreateRenderInterface(backend), graphics);

        services.TopLevel.Content = CreateCachedBorder();
        services.RunJobs();
        var layer = Assert.Single(backend.Layers);

        using (TestLogSink.Start((level, _, _, template, _) =>
               {
                   if (level >= LogEventLevel.Error)
                       messages.Add(template);
               }))
        {
            graphics.Context.ThrowOnEnsureCurrent = true;
            services.TopLevel.Content = null;
            services.RunJobs();
            services.TopLevel.Content = CreateCachedBorder();
            services.RunJobs();
        }

        Assert.Equal(1, layer.DisposeCount);
        Assert.False(layer.WasContextCurrentOnDispose);
        var message = Assert.Single(messages);
        Assert.Contains("bitmap cache layer", message);
        Assert.Equal(2, backend.Layers.Count);
    }

    private static Border CreateCachedBorder() =>
        new() { Width = 100, Height = 100, Background = Brushes.Red, CacheMode = new BitmapCache() };

    private static IPlatformRenderInterface CreateRenderInterface(TrackingBackendContext backend)
    {
        var renderInterface = new Mock<IPlatformRenderInterface>();
        renderInterface.Setup(x => x.CreateBackendContext(It.IsAny<IPlatformGraphicsContext?>()))
            .Returns<IPlatformGraphicsContext?>(context =>
            {
                backend.GraphicsContext = (TrackingGraphicsContext?)context;
                return backend;
            });
        return renderInterface.Object;
    }

    private sealed class TrackingGraphics : IPlatformGraphics
    {
        public TrackingGraphicsContext Context { get; } = new();
        public bool UsesSharedContext => true;
        public IPlatformGraphicsContext CreateContext() => throw new NotSupportedException();
        public IPlatformGraphicsContext GetSharedContext() => Context;
    }

    private sealed class TrackingGraphicsContext : IPlatformGraphicsContext
    {
        public bool IsLost => false;
        public bool ThrowOnEnsureCurrent { get; set; }
        public int CurrentDepth { get; private set; }

        public IDisposable EnsureCurrent()
        {
            if (ThrowOnEnsureCurrent)
                throw new InvalidOperationException("The context cannot be made current");
            CurrentDepth++;
            return Disposable.Create(() => CurrentDepth--);
        }

        public object? TryGetFeature(Type featureType) => null;
        public void Dispose() { }
    }

    private sealed class TrackingBackendContext : IPlatformRenderInterfaceContext
    {
        private readonly IPlatformRenderInterfaceContext _inner =
            TestServices.MockPlatformRenderInterface.RenderInterface!.CreateBackendContext(null);

        public TrackingGraphicsContext? GraphicsContext { get; set; }
        public List<TrackingLayer> Layers { get; } = new();
        public bool IsLost => false;
        public IReadOnlyDictionary<Type, object> PublicFeatures => _inner.PublicFeatures;
        public PixelSize? MaxOffscreenRenderTargetPixelSize => _inner.MaxOffscreenRenderTargetPixelSize;

        public IRenderTarget CreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces) =>
            _inner.CreateRenderTarget(surfaces);

        public IDrawingContextLayerImpl CreateOffscreenRenderTarget(PixelSize pixelSize, Vector scaling,
            bool enableTextAntialiasing)
        {
            var inner = _inner.CreateOffscreenRenderTarget(pixelSize, scaling, enableTextAntialiasing);
            var layer = new TrackingLayer(inner, this);
            Layers.Add(layer);
            return layer;
        }

        public object? TryGetFeature(Type featureType) => _inner.TryGetFeature(featureType);
        public void Dispose() { }
    }

    private sealed class TrackingLayer(IDrawingContextLayerImpl inner, TrackingBackendContext owner)
        : IDrawingContextLayerImpl
    {
        public int DisposeCount { get; private set; }
        public bool WasContextCurrentOnDispose { get; private set; }
        public Vector Dpi => inner.Dpi;
        public PixelSize PixelSize => inner.PixelSize;
        public int Version => inner.Version;
        public bool CanBlit => inner.CanBlit;
        public bool IsCorrupted => inner.IsCorrupted;
        public void Save(Stream stream, BitmapEncoderOptions options) => inner.Save(stream, options);
        public void Blit(IDrawingContextImpl context) => inner.Blit(context);
        public IDrawingContextImpl CreateDrawingContext() => inner.CreateDrawingContext();

        public void Dispose()
        {
            DisposeCount++;
            WasContextCurrentOnDispose = owner.GraphicsContext?.CurrentDepth > 0;
            inner.Dispose();
        }
    }
}
