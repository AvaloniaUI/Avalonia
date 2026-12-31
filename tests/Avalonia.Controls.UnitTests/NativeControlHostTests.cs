using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Animation;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests;

public class NativeControlHostTests : ScopedTestBase
{
    [Fact]
    public void Updates_Bounds_When_Ancestor_RenderTransform_Is_Set_And_Cleared()
    {
        using var app = StartApp();
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var nativeHost = new NativeControlHost
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var container = new Border { Child = nativeHost };
        window.Content = container;
        window.Show();
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.Equal(new Rect(0, 0, 100, 50), attachment.LastBounds);

        container.RenderTransform = new TranslateTransform(75, 25);
        Flush(window);
        Assert.Equal(new Rect(75, 25, 100, 50), attachment.LastBounds);

        container.RenderTransform = null;
        Flush(window);
        Assert.Equal(new Rect(0, 0, 100, 50), attachment.LastBounds);
    }

    [Fact]
    public void Updates_Bounds_When_Ancestor_Mutable_Transform_Changes()
    {
        using var app = StartApp();
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var translate = new TranslateTransform(0, 0);
        var nativeHost = new NativeControlHost
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var container = new Border
        {
            RenderTransform = translate,
            Child = nativeHost,
        };
        window.Content = container;
        window.Show();
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.Equal(new Rect(0, 0, 100, 50), attachment.LastBounds);

        translate.X = 120;
        translate.Y = 30;
        Flush(window);
        Assert.Equal(new Rect(120, 30, 100, 50), attachment.LastBounds);

        translate.X = 0;
        translate.Y = 0;
        Flush(window);
        Assert.Equal(new Rect(0, 0, 100, 50), attachment.LastBounds);
    }

    [Fact]
    public void Updates_Bounds_When_Ancestor_TransformGroup_Child_Changes_After_Attach()
    {
        using var app = StartApp();
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var translate = new TranslateTransform(200, 0);
        var transformGroup = new TransformGroup();
        transformGroup.Children.Add(new ScaleTransform());
        transformGroup.Children.Add(translate);

        var container = new Border
        {
            RenderTransform = transformGroup,
        };
        window.Content = container;
        window.Show();
        Flush(window);

        // Attach NativeControlHost while ancestor already has an active TransformGroup offset
        var nativeHost = new NativeControlHost
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        container.Child = nativeHost;
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.Equal(new Rect(200, 0, 100, 50), attachment.LastBounds);

        translate.X = 80;
        Flush(window);
        Assert.Equal(new Rect(80, 0, 100, 50), attachment.LastBounds);

        translate.X = 0;
        Flush(window);
        Assert.Equal(new Rect(0, 0, 100, 50), attachment.LastBounds);
    }

    [Fact]
    public void Updates_Bounds_When_Ancestor_Immutable_TransformOperations_Changes()
    {
        using var app = StartApp();
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var nativeHost = new NativeControlHost
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var container = new Border { Child = nativeHost };
        window.Content = container;
        window.Show();
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.Equal(new Rect(0, 0, 100, 50), attachment.LastBounds);

        container.RenderTransform = TransformOperations.Parse("translateX(90px)");
        Flush(window);
        Assert.Equal(new Rect(90, 0, 100, 50), attachment.LastBounds);

        container.RenderTransform = TransformOperations.Parse("translateX(0px)");
        Flush(window);
        Assert.Equal(new Rect(0, 0, 100, 50), attachment.LastBounds);
    }

    [Fact]
    public void Updates_Bounds_When_Self_RenderTransform_Changes()
    {
        using var app = StartApp();
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var translate = new TranslateTransform(0, 0);
        var nativeHost = new NativeControlHost
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = translate,
        };
        window.Content = nativeHost;
        window.Show();
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.Equal(new Rect(0, 0, 100, 50), attachment.LastBounds);

        translate.X = 40;
        translate.Y = 15;
        Flush(window);
        Assert.Equal(new Rect(40, 15, 100, 50), attachment.LastBounds);

        nativeHost.RenderTransform = null;
        Flush(window);
        Assert.Equal(new Rect(0, 0, 100, 50), attachment.LastBounds);
    }

    [Fact]
    public void Updates_Bounds_When_Ancestor_RenderTransformOrigin_Changes()
    {
        using var app = StartApp();
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var nativeHost = new NativeControlHost
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var container = new Border
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = new ScaleTransform(2, 2),
            RenderTransformOrigin = RelativePoint.TopLeft,
            Child = nativeHost,
        };
        window.Content = container;
        window.Show();
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.Equal(new Rect(0, 0, 200, 100), attachment.LastBounds);

        container.RenderTransformOrigin = RelativePoint.Center;
        Flush(window);
        Assert.Equal(new Rect(-50, -25, 200, 100), attachment.LastBounds);
    }

    [Theory]
    [InlineData(FillMode.Forward)]
    [InlineData(FillMode.None)]
    public async Task NavigationPage_PageSlide_Transition_Updates_NativeControlHost_Bounds(FillMode fillMode)
    {
        var clock = new MockGlobalClock();
        using var app = StartApp(clock);
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var nav = new NavigationPage
        {
            PageTransition = new PageSlide(TimeSpan.FromMilliseconds(300), PageSlide.SlideAxis.Horizontal)
            {
                FillMode = fillMode,
            },
            Template = CreateNavigationPageTemplate(),
        };

        window.Content = nav;
        window.Show();
        Flush(window);

        var rootPage = new ContentPage { Content = new Border() };
        await nav.PushAsync(rootPage);
        Flush(window);

        var nativeHost = new NativeControlHost();
        var secondPage = new ContentPage { Content = nativeHost };

        var pushTask = nav.PushAsync(secondPage);

        // Start animation and step to halfway through the 300ms slide
        clock.Pulse(TimeSpan.Zero);
        clock.Pulse(TimeSpan.FromMilliseconds(150));
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.True(attachment.LastBounds.HasValue);
        Assert.True(attachment.LastBounds.Value.X > 0, $"Expected mid-slide positive X offset, got {attachment.LastBounds.Value}");

        // Complete the slide animation (MockGlobalClock.Pulse takes absolute system time)
        clock.Pulse(TimeSpan.FromMilliseconds(350));
        Flush(window);
        Assert.True(pushTask.IsCompleted, "Expected PageSlide transition to complete after 350ms");
        await pushTask;
        Flush(window);

        Assert.Equal(new Rect(0, 0, 400, 300), attachment.LastBounds);
    }

    [Fact]
    public async Task NavigationPage_Pop_With_PageSlide_Updates_NativeControlHost_Bounds()
    {
        var clock = new MockGlobalClock();
        using var app = StartApp(clock);
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var nav = new NavigationPage
        {
            PageTransition = new PageSlide(TimeSpan.FromMilliseconds(300), PageSlide.SlideAxis.Horizontal),
            Template = CreateNavigationPageTemplate(),
        };

        window.Content = nav;
        window.Show();
        Flush(window);

        var nativeHost = new NativeControlHost();
        var rootPage = new ContentPage { Content = nativeHost };
        await nav.PushAsync(rootPage);
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.Equal(new Rect(0, 0, 400, 300), attachment.LastBounds);

        // Push a second page over rootPage
        var secondPage = new ContentPage { Content = new Border() };
        var pushTask = nav.PushAsync(secondPage);
        clock.Pulse(TimeSpan.Zero);
        clock.Pulse(TimeSpan.FromMilliseconds(350));
        Flush(window);
        Assert.True(pushTask.IsCompleted);
        await pushTask;
        Flush(window);

        // Pop back to rootPage containing NativeControlHost
        var popTask = nav.PopAsync();
        clock.Pulse(TimeSpan.FromMilliseconds(500));
        clock.Pulse(TimeSpan.FromMilliseconds(650));
        Flush(window);

        Assert.True(attachment.LastBounds.HasValue);
        Assert.True(attachment.LastBounds.Value.X < 0, $"Expected mid-pop negative X offset, got {attachment.LastBounds.Value}");

        clock.Pulse(TimeSpan.FromMilliseconds(900));
        Flush(window);
        Assert.True(popTask.IsCompleted);
        await popTask;
        Flush(window);

        Assert.Equal(new Rect(0, 0, 400, 300), attachment.LastBounds);
    }

    [Fact]
    public async Task NavigationPage_PushModal_With_Vertical_PageSlide_Updates_NativeControlHost_Bounds()
    {
        var clock = new MockGlobalClock();
        using var app = StartApp(clock);
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var nav = new NavigationPage
        {
            ModalTransition = new PageSlide(TimeSpan.FromMilliseconds(250), PageSlide.SlideAxis.Vertical),
            Template = CreateNavigationPageTemplate(),
        };

        window.Content = nav;
        window.Show();
        Flush(window);

        await nav.PushAsync(new ContentPage { Content = new Border() });
        Flush(window);

        var nativeHost = new NativeControlHost();
        var modalPage = new ContentPage { Content = nativeHost };

        var modalTask = nav.PushModalAsync(modalPage);
        clock.Pulse(TimeSpan.Zero);
        clock.Pulse(TimeSpan.FromMilliseconds(125));
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.True(attachment.LastBounds.HasValue);
        Assert.True(attachment.LastBounds.Value.Y > 0, $"Expected mid-modal positive Y offset, got {attachment.LastBounds.Value}");

        clock.Pulse(TimeSpan.FromMilliseconds(300));
        Flush(window);
        Assert.True(modalTask.IsCompleted);
        await modalTask;
        Flush(window);

        Assert.Equal(new Rect(0, 0, 400, 300), attachment.LastBounds);
    }

    [Fact]
    public void Tracks_New_Ancestor_Transform_After_Detach_And_Reattach()
    {
        using var app = StartApp();
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var oldTransform = new TranslateTransform(10, 0);
        var newTransform = new TranslateTransform(30, 0);
        var nativeHost = new NativeControlHost
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };

        var firstContainer = new Border
        {
            RenderTransform = oldTransform,
            Child = nativeHost,
        };
        var secondContainer = new Border
        {
            RenderTransform = newTransform,
        };
        window.Content = new Panel
        {
            Children = { firstContainer, secondContainer },
        };
        window.Show();
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.Equal(new Rect(10, 0, 100, 50), attachment.LastBounds);

        // Move NativeControlHost from firstContainer to secondContainer
        firstContainer.Child = null;
        secondContainer.Child = nativeHost;
        Flush(window);
        Assert.Equal(new Rect(30, 0, 100, 50), attachment.LastBounds);

        // Mutating oldTransform must not trigger updates
        var callsBeforeOldMutation = attachment.ShowInBoundsCallCount;
        oldTransform.X = 123;
        Flush(window);
        Assert.Equal(callsBeforeOldMutation, attachment.ShowInBoundsCallCount);

        // Mutating newTransform must update bounds
        newTransform.X = 85;
        Flush(window);
        Assert.Equal(new Rect(85, 0, 100, 50), attachment.LastBounds);
    }

    [Fact]
    public void Unsubscribes_When_Ancestor_RenderTransform_Is_Replaced()
    {
        using var app = StartApp();
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var firstTransform = new TranslateTransform(10, 0);
        var secondTransform = new TranslateTransform(20, 0);
        var nativeHost = new NativeControlHost
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var container = new Border
        {
            RenderTransform = firstTransform,
            Child = nativeHost,
        };
        window.Content = container;
        window.Show();
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.Equal(new Rect(10, 0, 100, 50), attachment.LastBounds);

        container.RenderTransform = secondTransform;
        Flush(window);
        Assert.Equal(new Rect(20, 0, 100, 50), attachment.LastBounds);

        var callsAfterReplace = attachment.ShowInBoundsCallCount;
        firstTransform.X = 150;
        Flush(window);
        Assert.Equal(callsAfterReplace, attachment.ShowInBoundsCallCount);

        secondTransform.X = 60;
        Flush(window);
        Assert.Equal(new Rect(60, 0, 100, 50), attachment.LastBounds);
    }

    [Fact]
    public void Keeps_Subscription_When_Shared_Transform_Is_Removed_From_One_Ancestor()
    {
        using var app = StartApp();
        var (window, hostImpl) = CreateWindow(new Size(400, 300));

        var shared = new TranslateTransform(10, 0);
        var nativeHost = new NativeControlHost
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var inner = new Border
        {
            RenderTransform = shared,
            Child = nativeHost,
        };
        var outer = new Border
        {
            RenderTransform = shared,
            Child = inner,
        };
        window.Content = outer;
        window.Show();
        Flush(window);

        var attachment = Assert.Single(hostImpl.Attachments);
        Assert.Equal(new Rect(20, 0, 100, 50), attachment.LastBounds);

        outer.RenderTransform = null;
        Flush(window);
        Assert.Equal(new Rect(10, 0, 100, 50), attachment.LastBounds);

        // inner still references shared; mutating shared must still update bounds
        shared.X = 55;
        Flush(window);
        Assert.Equal(new Rect(55, 0, 100, 50), attachment.LastBounds);
    }

    [Fact]
    public void Unsubscribes_From_Transforms_When_Detached_From_VisualTree()
    {
        using var app = StartApp();
        var (window, _) = CreateWindow(new Size(400, 300));

        var transform = new TrackingTransform();
        var nativeHost = new NativeControlHost
        {
            Width = 100,
            Height = 50,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var container = new Border
        {
            RenderTransform = transform,
            Child = nativeHost,
        };
        window.Content = container;
        window.Show();
        Flush(window);

        Assert.True(transform.HasSubscriber(nativeHost));

        container.Child = null;
        Flush(window);

        Assert.False(transform.HasSubscriber(nativeHost));
    }

    private static IDisposable StartApp(IGlobalClock? clock = null)
    {
        var services = TestServices.StyledWindow;
        if (clock is not null)
        {
            services = services.With(globalClock: clock);
        }

        return UnitTestApplication.Start(services);
    }

    private static (Window Window, FakeNativeControlHostImpl HostImpl) CreateWindow(Size clientSize)
    {
        var hostImpl = new FakeNativeControlHostImpl();
        var windowImpl = MockWindowingPlatform.CreateWindowMock();
        windowImpl.Setup(x => x.ClientSize).Returns(clientSize);
        windowImpl.Setup(x => x.DesktopScaling).Returns(1);
        windowImpl.Setup(x => x.RenderScaling).Returns(1);
        windowImpl.Setup(x => x.TryGetFeature(typeof(INativeControlHostImpl))).Returns(hostImpl);

        var window = new Window(windowImpl.Object)
        {
            Width = clientSize.Width,
            Height = clientSize.Height,
        };

        return (window, hostImpl);
    }

    private static void Flush(Window window)
    {
        window.LayoutManager.ExecuteLayoutPass();
        Dispatcher.UIThread.RunJobs(DispatcherPriority.AfterRender, TestContext.Current.CancellationToken);
    }

    private static IControlTemplate CreateNavigationPageTemplate()
    {
        return new FuncControlTemplate<NavigationPage>((_, ns) =>
        {
            var contentHost = new Panel
            {
                Name = "PART_ContentHost",
                Children =
                {
                    new ContentPresenter { Name = "PART_PageBackPresenter" }.RegisterInNameScope(ns),
                    new ContentPresenter { Name = "PART_PagePresenter" }.RegisterInNameScope(ns),
                },
            }.RegisterInNameScope(ns);

            return new Panel
            {
                Children =
                {
                    new Border
                    {
                        Name = "PART_NavigationBar",
                        Child = new Button { Name = "PART_BackButton" }.RegisterInNameScope(ns),
                    }.RegisterInNameScope(ns),
                    contentHost,
                    new ContentPresenter { Name = "PART_TopCommandBar" }.RegisterInNameScope(ns),
                    new ContentPresenter { Name = "PART_ModalBackPresenter" }.RegisterInNameScope(ns),
                    new ContentPresenter { Name = "PART_ModalPresenter" }.RegisterInNameScope(ns),
                },
            };
        });
    }

    private sealed class TrackingTransform : IMutableTransform
    {
        private EventHandler? _changed;

        public Matrix Value => Matrix.Identity;

        public event EventHandler Changed
        {
            add => _changed += value;
            remove => _changed -= value;
        }

        public bool HasSubscriber(object target)
            => _changed is not null &&
               Array.Exists(_changed.GetInvocationList(), handler => ReferenceEquals(handler.Target, target));
    }

    private sealed class FakeDestroyableHandle : PlatformHandle, INativeControlHostDestroyableControlHandle
    {
        public FakeDestroyableHandle() : base(new IntPtr(1), "FAKE")
        {
        }

        public bool IsDestroyed { get; private set; }

        public void Destroy() => IsDestroyed = true;
    }

    private sealed class FakeAttachment : INativeControlHostControlTopLevelAttachment
    {
        public INativeControlHostImpl? AttachedTo { get; set; }
        public Rect? LastBounds { get; private set; }
        public Size? LastHiddenSize { get; private set; }
        public int ShowInBoundsCallCount { get; private set; }
        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;

        public bool IsCompatibleWith(INativeControlHostImpl host) => host is FakeNativeControlHostImpl;

        public void HideWithSize(Size size) => LastHiddenSize = size;

        public void ShowInBounds(Rect rect)
        {
            LastBounds = rect;
            ShowInBoundsCallCount++;
        }
    }

    private sealed class FakeNativeControlHostImpl : INativeControlHostImpl
    {
        public List<FakeAttachment> Attachments { get; } = new();

        public INativeControlHostDestroyableControlHandle CreateDefaultChild(IPlatformHandle parent)
            => new FakeDestroyableHandle();

        public INativeControlHostControlTopLevelAttachment CreateNewAttachment(Func<IPlatformHandle, IPlatformHandle> create)
        {
            _ = create(new PlatformHandle(new IntPtr(2), "PARENT"));
            var attachment = new FakeAttachment { AttachedTo = this };
            Attachments.Add(attachment);
            return attachment;
        }

        public INativeControlHostControlTopLevelAttachment CreateNewAttachment(IPlatformHandle handle)
        {
            var attachment = new FakeAttachment { AttachedTo = this };
            Attachments.Add(attachment);
            return attachment;
        }

        public bool IsCompatibleWith(IPlatformHandle handle) => handle.HandleDescriptor == "FAKE";
    }
}
