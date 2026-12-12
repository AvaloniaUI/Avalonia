using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Markup.Xaml.Templates;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests
{
    public class WindowTests : ScopedTestBase
    {
        [Fact]
        public void Setting_Title_Should_Set_Impl_Title()
        {
            var windowImpl = new Mock<IWindowImpl>();
            windowImpl.Setup(r => r.RenderScaling).Returns(1.0);
            windowImpl.Setup(r => r.Compositor).Returns(RendererMocks.CreateDummyCompositor());
            var windowingPlatform = new MockWindowingPlatform(() => windowImpl.Object);

            using (UnitTestApplication.Start(new TestServices(windowingPlatform: windowingPlatform)))
            {
                var target = new Window();

                target.Title = "Hello World";

                windowImpl.Verify(x => x.SetTitle("Hello World"));
            }
        }

        [Fact]
        public void Setting_Title_With_An_Embedded_Null_Should_Strip_It()
        {
            var windowImpl = new Mock<IWindowImpl>();
            windowImpl.Setup(r => r.RenderScaling).Returns(1.0);
            windowImpl.Setup(r => r.Compositor).Returns(RendererMocks.CreateDummyCompositor());
            var windowingPlatform = new MockWindowingPlatform(() => windowImpl.Object);

            using (UnitTestApplication.Start(new TestServices(windowingPlatform: windowingPlatform)))
            {
                var target = new Window();

                target.Title = "Hello\0World";

                windowImpl.Verify(x => x.SetTitle("HelloWorld"));
            }
        }

        [Fact]
        public void IsVisible_Should_Initially_Be_False()
        {
            using (UnitTestApplication.Start(TestServices.MockWindowingPlatform))
            {
                var window = new Window();

                Assert.False(window.IsVisible);
            }
        }

        [Fact]
        public void IsVisible_Should_Be_True_After_Show()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var window = new Window();

                window.Show();

                Assert.True(window.IsVisible);
            }
        }

        [Fact]
        public void IsVisible_Should_Be_True_After_ShowDialog()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var parent = new Window();
                parent.Show();
                var window = new Window();

                var task = window.ShowDialog(parent);

                Assert.True(window.IsVisible);
            }
        }

        [Fact]
        public void IsVisible_Should_Be_False_After_Hide()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var window = new Window();

                window.Show();
                window.Hide();

                Assert.False(window.IsVisible);
            }
        }

        [Fact]
        public void IsVisible_Should_Be_False_After_Close()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var window = new Window();

                window.Show();
                window.Close();

                Assert.False(window.IsVisible);
            }
        }

        [Fact]
        public void IsVisible_Should_Be_False_After_Impl_Signals_Close()
        {
            var windowImpl = CreateImpl();
            windowImpl.SetupProperty(x => x.Closed);
            windowImpl.Setup(x => x.DesktopScaling).Returns(1);

            var services = TestServices.StyledWindow.With(
                windowingPlatform: new MockWindowingPlatform(() => windowImpl.Object));

            using (UnitTestApplication.Start(services))
            {
                var window = new Window();

                window.Show();
                Assert.True(window.IsVisible);

                windowImpl.Object.Closed!();

                Assert.False(window.IsVisible);
            }
        }

        [Fact]
        public void Closing_Should_Only_Be_Invoked_Once()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var window = new Window();
                var count = 0;

                window.Closing +=
                    (sender, e) =>
                    {
                        count++;
                    };

                window.Show();
                window.Close();

                Assert.Equal(1, count);
            }
        }
        
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Child_windows_should_be_closed_before_parent(bool programmaticClose)
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var window = new Window();
                var child = new Window();

                int count = 0;
                int windowClosing = 0;
                int childClosing = 0;
                int windowClosed = 0;
                int childClosed = 0;

                window.Closing += (sender, e) =>
                {
                    Assert.Equal(WindowCloseReason.WindowClosing, e.CloseReason);
                    Assert.Equal(programmaticClose, e.IsProgrammatic);
                    count++;
                    windowClosing = count;
                };
                
                child.Closing += (sender, e) =>
                {
                    Assert.Equal(WindowCloseReason.OwnerWindowClosing, e.CloseReason);
                    Assert.Equal(programmaticClose, e.IsProgrammatic);
                    count++;
                    childClosing = count;
                };
                
                window.Closed += (sender, e) =>
                {
                    count++;
                    windowClosed = count;
                };
                
                child.Closed += (sender, e) =>
                {
                    count++;
                    childClosed = count;
                };

                window.Show();
                child.Show(window);

                if (programmaticClose)
                {
                    window.Close();
                }
                else
                {
                    var cancel = window.PlatformImpl!.Closing!(WindowCloseReason.WindowClosing);

                    Assert.Equal(false, cancel);
                }

                Assert.Equal(2, windowClosing);
                Assert.Equal(1, childClosing);
                Assert.Equal(4, windowClosed);
                Assert.Equal(3, childClosed);
            }
        }
        
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Child_windows_must_not_close_before_parent_has_chance_to_Cancel_OSCloseButton(bool programmaticClose)
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var window = new Window();
                var child = new Window();

                int count = 0;
                int windowClosing = 0;
                int childClosing = 0;
                int windowClosed = 0;
                int childClosed = 0;

                window.Closing += (sender, e) =>
                {
                    count++;
                    windowClosing = count;
                    e.Cancel = true;
                };
                
                child.Closing += (sender, e) =>
                {
                    count++;
                    childClosing = count;
                };
                
                window.Closed += (sender, e) =>
                {
                    count++;
                    windowClosed = count;
                };
                
                child.Closed += (sender, e) =>
                {
                    count++;
                    childClosed = count;
                };

                window.Show();
                child.Show(window);
                
                if (programmaticClose)
                {
                    window.Close();
                }
                else
                {
                    var cancel = window.PlatformImpl!.Closing!(WindowCloseReason.WindowClosing);

                    Assert.Equal(true, cancel);
                }

                Assert.Equal(2, windowClosing);
                Assert.Equal(1, childClosing);
                Assert.Equal(0, windowClosed);
                Assert.Equal(0, childClosed);
            }
        }

        [Fact]
        public void Showing_Should_Start_Renderer()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var target = new Window(CreateImpl().Object);

                target.Show();
                Assert.True(MediaContext.Instance.IsTopLevelActive(target));
            }
        }

        [Fact]
        public void ShowDialog_Should_Start_Renderer()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var parent = new Window();
                var target = new Window(CreateImpl().Object);

                parent.Show();
                target.ShowDialog<object>(parent);

                Assert.True(MediaContext.Instance.IsTopLevelActive(target));
            }
        }

        [Fact]
        public void ShowDialog_Should_Raise_Opened()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var parent = new Window();
                var target = new Window();
                var raised = false;

                parent.Show();
                target.Opened += (s, e) => raised = true;

                target.ShowDialog<object>(parent);

                Assert.True(raised);
            }
        }

        [Fact]
        public void Hiding_Should_Stop_Renderer()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var target = new Window(CreateImpl().Object);

                target.Show();
                target.Hide();
                Assert.False(MediaContext.Instance.IsTopLevelActive(target));
            }
        }

        [Fact]
        public async Task ShowDialog_With_ValueType_Returns_Default_When_Closed()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var parent = new Window();
                var windowImpl = CreateImpl();
                windowImpl.Setup(x => x.Compositor).Returns(RendererMocks.CreateDummyCompositor());
                windowImpl.SetupProperty(x => x.Closed);
                windowImpl.Setup(x => x.DesktopScaling).Returns(1);
                windowImpl.Setup(x => x.RenderScaling).Returns(1);

                parent.Show();
                var target = new Window(windowImpl.Object);
                var task = target.ShowDialog<bool>(parent);

                windowImpl.Object.Closed!();

                var result = await task;
                Assert.False(result);
            }
        }

        [Fact]
        public void Calling_Show_On_Closed_Window_Should_Throw()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var target = new Window();

                target.Show();
                target.Close();

                var openedRaised = false;
                target.Opened += (s, e) => openedRaised = true;

                var ex = Assert.Throws<InvalidOperationException>(() => target.Show());
                Assert.Equal("Cannot re-show a closed window.", ex.Message);
                Assert.False(openedRaised);
            }
        }

        [Fact]
        public async Task Calling_ShowDialog_On_Closed_Window_Should_Throw()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var parent = new Window();
                var windowImpl = CreateImpl();
                windowImpl.Setup(x => x.Compositor).Returns(RendererMocks.CreateDummyCompositor());
                windowImpl.SetupProperty(x => x.Closed);
                windowImpl.Setup(x => x.DesktopScaling).Returns(1);
                windowImpl.Setup(x => x.RenderScaling).Returns(1);

                parent.Show();

                var target = new Window(windowImpl.Object);
                var task = target.ShowDialog<bool>(parent);

                windowImpl.Object.Closed!();
                await task;

                var openedRaised = false;
                target.Opened += (s, e) => openedRaised = true;

                var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => target.ShowDialog<bool>(parent));
                Assert.Equal("Cannot re-show a closed window.", ex.Message);
                Assert.False(openedRaised);
            }
        }

        [Fact]
        public void Calling_Show_With_Closed_Parent_Window_Should_Throw()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var parent = new Window();
                var target = new Window();

                parent.Close();

                var ex = Assert.Throws<InvalidOperationException>(() => target.Show(parent));
                Assert.Equal("Cannot show a window with a closed owner.", ex.Message);
            }
        }

        [Fact]
        public async Task Calling_ShowDialog_With_Closed_Parent_Window_Should_Throw()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var parent = new Window();
                var target = new Window();

                parent.Close();

                var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => target.ShowDialog(parent));
                Assert.Equal("Cannot show a window with a closed owner.", ex.Message);
            }
        }

        [Fact]
        public void Calling_Show_With_Invisible_Parent_Window_Should_Throw()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var parent = new Window();
                var target = new Window();

                var ex = Assert.Throws<InvalidOperationException>(() => target.Show(parent));
                Assert.Equal("Cannot show window with non-visible owner.", ex.Message);
            }
        }

        [Fact]
        public async Task Calling_ShowDialog_With_Invisible_Parent_Window_Should_Throw()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var parent = new Window();
                var target = new Window();

                var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => target.ShowDialog(parent));
                Assert.Equal("Cannot show window with non-visible owner.", ex.Message);
            }
        }

        [Fact]
        public void Calling_Show_With_Self_As_Parent_Window_Should_Throw()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var target = new Window();

                var ex = Assert.Throws<InvalidOperationException>(() => target.Show(target));
                Assert.Equal("A Window cannot be its own owner.", ex.Message);
            }
        }

        [Fact]
        public async Task Calling_ShowDialog_With_Self_As_Parent_Window_Should_Throw()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var target = new Window();

                var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => target.ShowDialog(target));
                Assert.Equal("A Window cannot be its own owner.", ex.Message);
            }
        }

        [Fact]
        public void Hiding_Parent_Window_Should_Close_Children()
        {
            using (UnitTestApplication.Start(TestServices.MockWindowingPlatform))
            {
                var parent = new Window();
                var child = new Window();

                parent.Show();
                child.Show(parent);

                parent.Hide();

                Assert.False(parent.IsVisible);
                Assert.False(child.IsVisible);
            }
        }

        [Fact]
        public void Hiding_Parent_Window_Should_Close_Dialog_Children()
        {
            using (UnitTestApplication.Start(TestServices.MockWindowingPlatform))
            {
                var parent = new Window();
                var child = new Window();

                parent.Show();
                child.ShowDialog(parent);

                parent.Hide();

                Assert.False(parent.IsVisible);
                Assert.False(child.IsVisible);
            }
        }

        [Fact]
        public void Window_Should_Not_Be_Centered_When_WindowStartupLocation_Is_CenterScreen_And_Window_Is_Hidden_And_Shown()
        {
            var screen1 = new MockScreen(1.0, new PixelRect(new PixelSize(1920, 1080)), new PixelRect(new PixelSize(1920, 1040)), true);

            var screens = new Mock<IScreenImpl>();
            screens.Setup(x => x.AllScreens).Returns(new Screen[] { screen1 });
            screens.Setup(x => x.ScreenFromPoint(It.IsAny<PixelPoint>())).Returns(screen1);


            var windowImpl = MockWindowingPlatform.CreateWindowMock();
            windowImpl.Setup(x => x.ClientSize).Returns(new Size(800, 480));
            windowImpl.Setup(x => x.DesktopScaling).Returns(1);
            windowImpl.Setup(x => x.RenderScaling).Returns(1);
            windowImpl.Setup(x => x.TryGetFeature(It.Is<Type>(t => t == typeof(IScreenImpl)))).Returns(screens.Object);

            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var window = new Window(windowImpl.Object)
                {
                    WindowStartupLocation = WindowStartupLocation.CenterScreen
                };

                window.Show();

                var expected = new PixelPoint(150, 400);
                window.Position = expected;

                window.IsVisible = false;
                window.IsVisible = true;

                Assert.Equal(expected, window.Position);
            }
        }

        [Fact]
        public void Window_Should_Be_Centered_When_WindowStartupLocation_Is_CenterScreen()
        {
            var screen1 = new MockScreen(1.0, new PixelRect(new PixelSize(1920, 1080)), new PixelRect(new PixelSize(1920, 1040)), true);
            var screen2 = new MockScreen(1.0, new PixelRect(new PixelSize(1366, 768)), new PixelRect(new PixelSize(1366, 728)), false);

            var screens = new Mock<IScreenImpl>();
            screens.Setup(x => x.AllScreens).Returns(new Screen[] { screen1, screen2 });
            screens.Setup(x => x.ScreenFromPoint(It.IsAny<PixelPoint>())).Returns(screen1);
            

            var windowImpl = MockWindowingPlatform.CreateWindowMock();
            windowImpl.Setup(x => x.ClientSize).Returns(new Size(800, 480));
            windowImpl.Setup(x => x.DesktopScaling).Returns(1);
            windowImpl.Setup(x => x.RenderScaling).Returns(1);
            windowImpl.Setup(x => x.TryGetFeature(It.Is<Type>(t => t == typeof(IScreenImpl)))).Returns(screens.Object);

            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var window = new Window(windowImpl.Object);
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                window.Position = new PixelPoint(60, 40);

                window.Show();

                var expectedPosition = new PixelPoint(
                    (int)(screen1.WorkingArea.Size.Width / 2 - window.ClientSize.Width / 2),
                    (int)(screen1.WorkingArea.Size.Height / 2 - window.ClientSize.Height / 2));

                Assert.Equal(window.Position, expectedPosition);
            }
        }
        
        [Fact]
        public void Window_Should_Be_Sized_To_MinSize_If_InitialSize_Less_Than_MinSize()
        {
            var screen1 = new MockScreen(1.75, new PixelRect(new PixelSize(1920, 1080)), new PixelRect(new PixelSize(1920, 966)), true);
            var screens = new Mock<IScreenImpl>();
            screens.Setup(x => x.AllScreens).Returns(new Screen[] { screen1 });
            screens.Setup(x => x.ScreenFromPoint(It.IsAny<PixelPoint>())).Returns(screen1);
            
            var windowImpl = MockWindowingPlatform.CreateWindowMock(400, 300);
            windowImpl.Setup(x => x.DesktopScaling).Returns(1.75);
            windowImpl.Setup(x => x.RenderScaling).Returns(1.75);
            windowImpl.Setup(x => x.TryGetFeature(It.Is<Type>(t => t == typeof(IScreenImpl)))).Returns(screens.Object);
            
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var window = new Window(windowImpl.Object);
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                window.MinWidth = 720;
                window.MinHeight = 480;

                window.Show();
                
                Assert.Equal(new PixelPoint(330, 63), window.Position);
                Assert.Equal(new Size(720, 480), window.Bounds.Size);
            }
        }

        [Fact]
        public void Window_Should_Be_Centered_Relative_To_Owner_When_WindowStartupLocation_Is_CenterOwner()
        {
            var parentWindowImpl = MockWindowingPlatform.CreateWindowMock();
            parentWindowImpl.Setup(x => x.ClientSize).Returns(new Size(800, 480));
            parentWindowImpl.Setup(x => x.MaxAutoSizeHint).Returns(new Size(1920, 1080));
            parentWindowImpl.Setup(x => x.DesktopScaling).Returns(1);
            parentWindowImpl.Setup(x => x.RenderScaling).Returns(1);

            var windowImpl = MockWindowingPlatform.CreateWindowMock();
            windowImpl.Setup(x => x.ClientSize).Returns(new Size(320, 200));
            windowImpl.Setup(x => x.MaxAutoSizeHint).Returns(new Size(1920, 1080));
            windowImpl.Setup(x => x.DesktopScaling).Returns(1);
            windowImpl.Setup(x => x.RenderScaling).Returns(1);

            var parentWindowServices = TestServices.StyledWindow.With(
                windowingPlatform: new MockWindowingPlatform(() => parentWindowImpl.Object));

            var windowServices = TestServices.StyledWindow.With(
                windowingPlatform: new MockWindowingPlatform(() => windowImpl.Object));

            using (UnitTestApplication.Start(parentWindowServices))
            {
                var parentWindow = new Window();
                parentWindow.Position = new PixelPoint(60, 40);

                parentWindow.Show();

                using (UnitTestApplication.Start(windowServices))
                {
                    var window = new Window();
                    window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                    window.Position = new PixelPoint(60, 40);                    

                    window.ShowDialog(parentWindow);

                    var expectedPosition = new PixelPoint(
                        (int)(parentWindow.Position.X + parentWindow.ClientSize.Width / 2 - window.ClientSize.Width / 2),
                        (int)(parentWindow.Position.Y + parentWindow.ClientSize.Height / 2 - window.ClientSize.Height / 2));

                    Assert.Equal(window.Position, expectedPosition);
                }
            }
        }

        [Fact]
        public void Window_Topmost_By_Default_Should_Configure_PlatformImpl_When_Constructed()
        {
            var windowImpl = MockWindowingPlatform.CreateWindowMock();

            var windowServices = TestServices.StyledWindow.With(
                windowingPlatform: new MockWindowingPlatform(() => windowImpl.Object));

            using (UnitTestApplication.Start(windowServices))
            {
                var window = new TopmostWindow();

                Assert.True(window.Topmost);
                windowImpl.Verify(i => i.SetTopmost(true));
            }
        }

        [Fact]
        public void CanMaximize_Should_Be_False_If_CanResize_Is_False()
        {
            var windowImpl = MockWindowingPlatform.CreateWindowMock();

            using var app = UnitTestApplication.Start(TestServices.StyledWindow.With(
                windowingPlatform: new MockWindowingPlatform(() => windowImpl.Object)));

            var window = new Window();

            Assert.True(window.CanMaximize);

            window.CanResize = false;

            Assert.False(window.CanMaximize);
        }

        [Fact]
        public void FlowDirection_RTL_Should_Not_Result_In_Mirrored_Host()
        {
            var windowImpl = MockWindowingPlatform.CreateWindowMock();

            using var app = UnitTestApplication.Start(TestServices.StyledWindow.With(
                windowingPlatform: new MockWindowingPlatform(() => windowImpl.Object)));

            var window = new Window
            {
                FlowDirection = FlowDirection.RightToLeft
            };

            var visualRoot = window.GetVisualRoot();
            Assert.IsType<TopLevelHost>(visualRoot);

            Assert.False(window.HasMirrorTransform);
            Assert.False(visualRoot.HasMirrorTransform);
        }

        [Fact]
        public void Extending_Client_Area_To_Decorations_When_Attached_To_Visual_Tree_Works()
        {
            var extended = false;

            var windowImpl = MockWindowingPlatform.CreateWindowMock();
            windowImpl.Setup(w => w.NeedsManagedDecorations).Returns(() => extended);
            windowImpl.Setup(w => w.RequestedDrawnDecorations).Returns(PlatformRequestedDrawnDecoration.TitleBar);

            using var app = UnitTestApplication.Start(TestServices.StyledWindow.With(
                windowingPlatform: new MockWindowingPlatform(() => windowImpl.Object)));

            var border = new Border();

            var window = new Window
            {
                Content = border
            };

            border.AttachedToVisualTree +=
                (_, _) =>
                {
                    extended = true;
                    windowImpl.Object.ExtendClientAreaToDecorationsChanged?.Invoke(true);
                };

            window.Show();
        }

        public class SizingTests : ScopedTestBase
        {
            [Fact]
            public void Child_Should_Be_Measured_With_Width_And_Height_If_SizeToContent_Is_Manual()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var child = new ChildControl();
                    var target = new Window
                    {
                        Width = 100,
                        Height = 50,
                        SizeToContent = SizeToContent.Manual,
                        Content = child
                    };

                    // Verify that the child is initially measured with our Width/Height.
                    Show(target);

                    Assert.Equal(1, child.MeasureSizes.Count);
                    Assert.Equal(new Size(100, 50), child.MeasureSizes[0]);

                    // Now change the bounds: verify that we are using the new Width/Height, and not the old ClientSize.
                    child.MeasureSizes.Clear();
                    child.InvalidateMeasure();

                    target.Width = 120;
                    target.Height = 70;

                    Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

                    Assert.Equal(1, child.MeasureSizes.Count);
                    Assert.Equal(new Size(120, 70), child.MeasureSizes[0]);
                }
            }

            [Theory]
            [InlineData(1480, 900, 1280, 900)]
            [InlineData(1000, 1200, 1000, 1024)]
            [InlineData(1480, 1200, 1280, 1024)]
            public void Content_Should_Fit_When_Platform_Constrains_Initial_Size(
                double width,
                double height,
                double expectedWidth,
                double expectedHeight)
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var child = new Border();
                var target = new Window
                {
                    Width = width,
                    Height = height,
                    Content = new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("*"),
                        RowDefinitions = new RowDefinitions("*"),
                        Children = { child, new AvailableSizeControl() }
                    }
                };

                Show(target);
                Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

                var expected = new Size(expectedWidth, expectedHeight);
                Assert.Equal(expected, target.ClientSize);
                Assert.Equal(new Rect(expected), child.Bounds);
            }

            [Theory]
            [InlineData(1480, 900, 1280, 900)]
            [InlineData(1000, 1200, 1000, 1024)]
            [InlineData(1480, 1200, 1280, 1024)]
            public void Content_Should_Fit_When_Platform_Constrains_Size_Set_After_Show(
                double width,
                double height,
                double expectedWidth,
                double expectedHeight)
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var child = new Border();
                var target = new Window
                {
                    Width = 800,
                    Height = 600,
                    Content = new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("*"),
                        RowDefinitions = new RowDefinitions("*"),
                        Children = { child, new AvailableSizeControl() }
                    },
                };

                Show(target);
                Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

                target.Width = width;
                target.Height = height;
                Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

                var expected = new Size(expectedWidth, expectedHeight);
                Assert.Equal(expected, target.ClientSize);
                Assert.Equal(new Rect(expected), child.Bounds);
            }

            [Fact]
            public void Child_Should_Be_Measured_With_ClientSize_If_SizeToContent_Is_Manual_And_No_Width_Height_Specified()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = MockWindowingPlatform.CreateWindowMock();
                    windowImpl.Setup(x => x.ClientSize).Returns(new Size(550, 450));

                    var child = new ChildControl();
                    var target = new Window(windowImpl.Object)
                    {
                        SizeToContent = SizeToContent.Manual,
                        Content = child
                    };

                    Show(target);

                    Assert.Equal(1, child.MeasureSizes.Count);
                    Assert.Equal(new Size(550, 450), child.MeasureSizes[0]);
                }
            }

            [Fact]
            public void Child_Should_Be_Measured_With_MaxAutoSizeHint_If_SizeToContent_Is_WidthAndHeight()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = MockWindowingPlatform.CreateWindowMock();
                    windowImpl.Setup(x => x.MaxAutoSizeHint).Returns(new Size(1200, 1000));

                    var child = new ChildControl();
                    var target = new Window(windowImpl.Object)
                    {
                        Width = 100,
                        Height = 50,
                        SizeToContent = SizeToContent.WidthAndHeight,
                        Content = child
                    };

                    target.Show();

                    Assert.Equal(1, child.MeasureSizes.Count);
                    Assert.Equal(new Size(1200, 1000), child.MeasureSizes[0]);
                }
            }

            [Fact]
            public void Should_Not_Have_Offset_On_Bounds_When_Content_Larger_Than_Max_Window_Size()
            {
                // Issue #3784.
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = MockWindowingPlatform.CreateWindowMock();
                    var clientSize = new Size(200, 200);
                    var maxClientSize = new Size(480, 480);

                    windowImpl.Setup(x => x.Resize(It.IsAny<Size>(), It.IsAny<WindowResizeReason>()))
                        .Callback<Size, WindowResizeReason>((size, reason) =>
                    {
                        clientSize = size.Constrain(maxClientSize);
                        windowImpl.Object.Resized?.Invoke(clientSize, reason);
                    });

                    windowImpl.Setup(x => x.ClientSize).Returns(() => clientSize);

                    var child = new Canvas
                    {
                        Width = 400,
                        Height = 800,
                    };
                    var target = new Window(windowImpl.Object)
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        Content = child
                    };

                    Show(target);

                    Assert.Equal(new Size(400, 480), target.Bounds.Size);

                    // Issue #3784 causes this to be (0, 160) which makes no sense as Window has no
                    // parent control to be offset against.
                    Assert.Equal(new Point(0, 0), target.Bounds.Position);
                }
            }

            [Fact]
            public void Width_Height_Should_Not_Be_NaN_After_Show_With_SizeToContent_Manual()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var child = new Canvas
                    {
                        Width = 400,
                        Height = 800,
                    };

                    var target = new Window()
                    {
                        SizeToContent = SizeToContent.Manual,
                        Content = child
                    };

                    Show(target);

                    // Values come from MockWindowingPlatform defaults.
                    Assert.Equal(800, target.Width);
                    Assert.Equal(600, target.Height);
                }
            }

            [Fact]
            public void Width_Height_Should_Not_Be_NaN_After_Show_With_SizeToContent_WidthAndHeight()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var child = new Canvas
                    {
                        Width = 400,
                        Height = 800,
                    };

                    var target = new Window()
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        Content = child
                    };

                    target.GetObservable(Window.WidthProperty).Subscribe(x => { });

                    Show(target);

                    Assert.Equal(400, target.Width);
                    Assert.Equal(800, target.Height);
                }
            }

            [Fact]
            public void MaxWidth_And_MaxHeight_Should_Be_Respected_With_SizeToContent_WidthAndHeight()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var child = new ChildControl();

                    var target = new Window()
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        MaxWidth = 300,
                        MaxHeight = 700,
                        Content = child,
                    };

                    Show(target);

                    Assert.Equal(new[] { new Size(300, 700) }, child.MeasureSizes);
                }
            }

            [Fact]
            public void SizeToContent_Should_Not_Be_Lost_On_Show()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var child = new Canvas
                    {
                        Width = 400,
                        Height = 800,
                    };

                    var target = new Window()
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        Content = child
                    };

                    Show(target);

                    Assert.Equal(SizeToContent.WidthAndHeight, target.SizeToContent);
                }
            }

            [Fact]
            public void SizeToContent_Should_Not_Be_Lost_On_Scaling_Change()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var child = new Canvas
                    {
                        Width = 209,
                        Height = 117,
                    };

                    var target = new Window()
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        Content = child
                    };

                    Show(target);

                    // Size before and after DPI change is a real-world example, with size after DPI
                    // change coming from Win32 WM_DPICHANGED.
                    target.PlatformImpl!.ScalingChanged!(1.5);
                    target.PlatformImpl!.Resized!(
                        new Size(210.66666666666666, 118.66666666666667),
                        WindowResizeReason.DpiChange);

                    Assert.Equal(SizeToContent.WidthAndHeight, target.SizeToContent);
                }
            }

            [Fact]
            public void Width_Height_Should_Be_Updated_When_SizeToContent_Is_WidthAndHeight()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var child = new Canvas
                    {
                        Width = 400,
                        Height = 800,
                    };

                    var target = new Window()
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        Content = child
                    };

                    Show(target);

                    Assert.Equal(400, target.Width);
                    Assert.Equal(800, target.Height);

                    child.Width = 410;
                    target.LayoutManager.ExecuteLayoutPass();

                    Assert.Equal(410, target.Width);
                    Assert.Equal(800, target.Height);
                    Assert.Equal(SizeToContent.WidthAndHeight, target.SizeToContent);
                }
            }

            [Fact]
            public void Setting_Width_Should_Resize_WindowImpl()
            {
                // Issue #3796
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var target = new Window()
                    {
                        Width = 400,
                        Height = 800,
                    };

                    Show(target);

                    Assert.Equal(400, target.Width);
                    Assert.Equal(800, target.Height);

                    target.Width = 410;
                    target.LayoutManager.ExecuteLayoutPass();

                    var windowImpl = Mock.Get(target.PlatformImpl!);
                    windowImpl.Verify(x => x.Resize(new Size(410, 800), WindowResizeReason.Application));
                    Assert.Equal(410, target.Width);
                }
            }

            [Fact]
            public void Size_Set_During_Initial_Layout_Pass_Should_Be_Kept()
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var child = new Border();
                var target = new GrowsWhenTemplatedWindow { Width = 300, Height = 200, Content = child };

                Show(target);
                Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

                Assert.Equal(302, target.Width);
                Assert.Equal(202, target.Height);
                Assert.Equal(new Size(302, 202), target.ClientSize);
                Assert.Equal(new Rect(0, 0, 302, 202), child.Bounds);
                Mock.Get(target.PlatformImpl!).Verify(x => x.Resize(new Size(302, 202), WindowResizeReason.Layout));
            }

            [Fact]
            public void Platform_Constrained_Size_Should_Be_Kept_During_Show_When_Width_Is_Not_Set()
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var target = new Window { MinWidth = 1480 };
                var resizedWidths = new List<double>();
                target.Resized += (_, e) => resizedWidths.Add(e.ClientSize.Width);

                Show(target);

                Assert.All(resizedWidths, width => Assert.Equal(1280, width));
            }

            private class GrowsWhenTemplatedWindow : Window
            {
                protected override Type StyleKeyOverride => typeof(Window);

                protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
                {
                    base.OnApplyTemplate(e);
                    Width += 2;
                    Height += 2;
                }
            }

            [Fact]
            public void User_Resize_Of_Window_Width_Should_Reset_SizeToContent()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var target = new Window()
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        Content = new Canvas
                        {
                            Width = 400,
                            Height = 800,
                        },
                    };

                    Show(target);
                    Assert.Equal(400, target.Width);
                    Assert.Equal(800, target.Height);

                    target.PlatformImpl!.Resized!(new Size(410, 800), WindowResizeReason.User);

                    Assert.Equal(410, target.Width);
                    Assert.Equal(800, target.Height);
                    Assert.Equal(SizeToContent.Height, target.SizeToContent);
                }
            }

            [Fact]
            public void User_Resize_Of_Window_Height_Should_Reset_SizeToContent()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var target = new Window()
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        Content = new Canvas
                        {
                            Width = 400,
                            Height = 800,
                        },
                    };

                    Show(target);
                    Assert.Equal(400, target.Width);
                    Assert.Equal(800, target.Height);

                    target.PlatformImpl!.Resized!(new Size(400, 810), WindowResizeReason.User);

                    Assert.Equal(400, target.Width);
                    Assert.Equal(810, target.Height);
                    Assert.Equal(SizeToContent.Width, target.SizeToContent);
                }
            }

            [Fact]
            public void Window_Resize_Should_Not_Reset_SizeToContent_If_CanResize_False()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var target = new Window()
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        CanResize = false,
                        Content = new Canvas
                        {
                            Width = 400,
                            Height = 800,
                        },
                    };

                    Show(target);
                    Assert.Equal(400, target.Width);
                    Assert.Equal(800, target.Height);

                    target.PlatformImpl!.Resized!(new Size(410, 810), WindowResizeReason.Unspecified);

                    Assert.Equal(400, target.Width);
                    Assert.Equal(800, target.Height);
                    Assert.Equal(SizeToContent.WidthAndHeight, target.SizeToContent);
                }
            }
            
            [Fact]
            public void IsVisible_Should_Open_Window()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var target = new Window();
                    var raised = false;
                    
                    target.Opened += (s, e) => raised = true;
                    target.IsVisible = true;

                    Assert.True(raised);
                }
            }
            
            [Fact]
            public void Hiding_DialogWindow_Should_Complete_Task()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var parent = new Window();
                    parent.Show();
                    
                    var target = new Window();

                    var task = target.ShowDialog<bool>(parent);

                    target.IsVisible = false;

                    Assert.True(task.IsCompletedSuccessfully);
                }
            }

            [Fact]
            public void Show_Works_When_Min_Dimension_Greater_Than_Max()
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var target = new Window
                {
                    MinWidth = 100,
                    MaxWidth = 80,
                    MinHeight = 200,
                    MaxHeight = 180
                };

                Show(target);

                Assert.Equal(100, target.Width);
                Assert.Equal(200, target.Height);
            }
            
            protected virtual void Show(Window window)
            {
                window.Show();
            }
        }

        public class DialogSizingTests : SizingTests
        {
            protected override void Show(Window window)
            {
                var owner = new Window();
                owner.Show();
                window.ShowDialog(owner);
            }
        }

        public class ForcedDecorationSizingTests : ScopedTestBase
        {
            /// <summary>
            /// Creates a mock IWindowImpl that simulates forced CSD mode:
            /// NeedsManagedDecorations = true, RequestedDrawnDecorations includes TitleBar + Border,
            /// but IsClientAreaExtendedToDecorations = false.
            /// </summary>
            private static Mock<IWindowImpl> CreateForcedCsdWindowMock(
                double initialWidth = 800, double initialHeight = 600)
            {
                var windowImpl = MockWindowingPlatform.CreateWindowMock(initialWidth, initialHeight);

                windowImpl.Setup(x => x.NeedsManagedDecorations).Returns(true);
                windowImpl.Setup(x => x.RequestedDrawnDecorations).Returns(
                    PlatformRequestedDrawnDecoration.TitleBar | PlatformRequestedDrawnDecoration.Border);

                return windowImpl;
            }

            [Fact]
            public void ClientSize_Should_Exclude_Decoration_Inset()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = CreateForcedCsdWindowMock();
                    var target = new Window(windowImpl.Object)
                    {
                        SizeToContent = SizeToContent.Manual,
                    };

                    // Verify mock setup
                    Assert.True(windowImpl.Object.NeedsManagedDecorations);
                    
                    target.Show();

                    var host = target.TopLevelHost;
                    var decorations = host.Decorations;

                    // Debug: verify decorations were created
                    Assert.NotNull(decorations);
                    Assert.True(decorations!.TitleBarHeight > 0, 
                        $"TitleBarHeight was {decorations.TitleBarHeight}");
                    
                    var inset = host.DecorationInset;
                    Assert.NotEqual(default, inset);

                    var expectedClientSize = new Size(
                        800 - inset.Left - inset.Right,
                        600 - inset.Top - inset.Bottom);
                    Assert.Equal(expectedClientSize, target.ClientSize);
                }
            }

            [Fact]
            public void WindowDecorationMargin_Should_Be_Zero_In_Forced_Mode()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = CreateForcedCsdWindowMock();
                    var target = new Window(windowImpl.Object)
                    {
                        SizeToContent = SizeToContent.Manual,
                    };

                    target.Show();

                    Assert.Equal(default(Thickness), target.WindowDecorationMargin);
                }
            }

            [Fact]
            public void HandleResized_Should_Subtract_Inset_From_Platform_Size()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = CreateForcedCsdWindowMock();
                    var target = new Window(windowImpl.Object)
                    {
                        SizeToContent = SizeToContent.Manual,
                    };

                    target.Show();

                    var inset = target.TopLevelHost.DecorationInset;

                    // Simulate a platform resize (e.g. user resize)
                    target.PlatformImpl!.Resized!.Invoke(new Size(1000, 700), WindowResizeReason.User);

                    var expectedClientSize = new Size(
                        1000 - inset.Left - inset.Right,
                        700 - inset.Top - inset.Bottom);
                    Assert.Equal(expectedClientSize, target.ClientSize);
                }
            }

            [Fact]
            public void Setting_Width_Should_Resize_WindowImpl_With_Inset_Added()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = CreateForcedCsdWindowMock();
                    var target = new Window(windowImpl.Object)
                    {
                        Width = 400,
                        Height = 300,
                        SizeToContent = SizeToContent.Manual,
                    };

                    target.Show();

                    var inset = target.TopLevelHost.DecorationInset;

                    target.Width = 500;
                    target.LayoutManager.ExecuteLayoutPass();

                    // Platform should receive full frame size (content + inset)
                    var expectedPlatformSize = new Size(
                        500 + inset.Left + inset.Right,
                        300 + inset.Top + inset.Bottom);
                    windowImpl.Verify(x => x.Resize(expectedPlatformSize, WindowResizeReason.Layout));
                }
            }

            [Fact]
            public void Child_Should_Be_Measured_With_Content_Size()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = CreateForcedCsdWindowMock();
                    var child = new ChildControl();
                    var target = new Window(windowImpl.Object)
                    {
                        Width = 400,
                        Height = 300,
                        SizeToContent = SizeToContent.Manual,
                        Content = child,
                    };

                    target.Show();

                    Assert.Equal(1, child.MeasureSizes.Count);
                    Assert.Equal(new Size(400, 300), child.MeasureSizes[0]);
                }
            }

            [Fact]
            public void Width_Height_Should_Not_Be_NaN_After_Show()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = CreateForcedCsdWindowMock();
                    var target = new Window(windowImpl.Object)
                    {
                        SizeToContent = SizeToContent.Manual,
                    };

                    target.Show();

                    Assert.False(double.IsNaN(target.Width));
                    Assert.False(double.IsNaN(target.Height));

                    var inset = target.TopLevelHost.DecorationInset;
                    Assert.Equal(800 - inset.Left - inset.Right, target.Width);
                    Assert.Equal(600 - inset.Top - inset.Bottom, target.Height);
                }
            }

            [Fact]
            public void SizeToContent_Should_Work_In_Forced_Mode()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = CreateForcedCsdWindowMock();
                    var child = new Canvas
                    {
                        Width = 400,
                        Height = 300,
                    };

                    var target = new Window(windowImpl.Object)
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        Content = child,
                    };

                    target.Show();

                    Assert.Equal(400, target.Width);
                    Assert.Equal(300, target.Height);
                    Assert.Equal(SizeToContent.WidthAndHeight, target.SizeToContent);
                }
            }

            [Fact]
            public void User_Resize_Should_Reset_SizeToContent()
            {
                using (UnitTestApplication.Start(TestServices.StyledWindow))
                {
                    var windowImpl = CreateForcedCsdWindowMock();
                    var child = new Canvas
                    {
                        Width = 400,
                        Height = 300,
                    };

                    var target = new Window(windowImpl.Object)
                    {
                        SizeToContent = SizeToContent.WidthAndHeight,
                        Content = child,
                    };

                    target.Show();
                    Assert.Equal(400, target.Width);
                    Assert.Equal(300, target.Height);

                    var inset = target.TopLevelHost.DecorationInset;
                    // Platform fires resize with full frame size
                    var newPlatformWidth = 500 + inset.Left + inset.Right;
                    var newPlatformHeight = 300 + inset.Top + inset.Bottom;
                    windowImpl.Object.Resized?.Invoke(
                        new Size(newPlatformWidth, newPlatformHeight),
                        WindowResizeReason.User);

                    Assert.Equal(500, target.Width);
                    Assert.Equal(300, target.Height);
                    Assert.Equal(SizeToContent.Height, target.SizeToContent);
                }
            }
        }

        private static Mock<IWindowImpl> CreateImpl()
        {
            var screen1 = new MockScreen(1.75, new PixelRect(new PixelSize(1920, 1080)), new PixelRect(new PixelSize(1920, 966)), true);
            var screens = new Mock<IScreenImpl>();
            screens.Setup(x => x.ScreenFromWindow(It.IsAny<IWindowBaseImpl>())).Returns(screen1);

            var windowImpl = new Mock<IWindowImpl>();
            windowImpl.Setup(r => r.Compositor).Returns(RendererMocks.CreateDummyCompositor());
            windowImpl.Setup(x => x.RenderScaling).Returns(1);
            windowImpl.Setup(x => x.TryGetFeature(It.Is<Type>(t => t == typeof(IScreenImpl)))).Returns(screens.Object);

            return windowImpl;
        }

        private class ChildControl : Control
        {
            public List<Size> MeasureSizes { get; } = new List<Size>();

            protected override Size MeasureOverride(Size availableSize)
            {
                MeasureSizes.Add(availableSize);
                return base.MeasureOverride(availableSize);
            }
        }

        private class AvailableSizeControl : Control
        {
            protected override Size MeasureOverride(Size availableSize) => availableSize;
        }

        [Fact]
        public void Show_Should_Apply_Default_Icon_When_No_Custom_Icon_Is_Set()
        {
            var windowImpl = MockWindowingPlatform.CreateWindowMock();
            var windowingPlatform = new MockWindowingPlatform(() => windowImpl.Object);

            using (UnitTestApplication.Start(TestServices.StyledWindow.With(windowingPlatform: windowingPlatform)))
            {
                var target = new Window();

                // Clear any SetIcon calls from construction.
                windowImpl.Invocations.Clear();

                target.Show();

                // ShowCore should apply the default icon when no custom icon was set.
                windowImpl.Verify(x => x.SetIcon(It.IsAny<IWindowIconImpl?>()), Times.AtLeastOnce());
            }
        }

        [Fact]
        public void WindowState_UsableGetter_Setter_Updates_Only_After_Platform_Callback()
        {
            var windowImpl = MockWindowingPlatform.CreateWindowMock();

            // Simulate a platform where the getter is usable and the setter is accepted
            var platformState = WindowState.Normal;
            windowImpl.Setup(x => x.WindowStateGetterIsUsable).Returns(true);
            windowImpl.Setup(x => x.WindowState).Returns(() => platformState);
            windowImpl.SetupSet(x => x.WindowState = It.IsAny<WindowState>())
                .Callback<WindowState>(v =>
                {
                    platformState = v;
                    // Platform accepts the state and fires the callback
                    windowImpl.Object.WindowStateChanged?.Invoke(v);
                });

            var windowingPlatform = new MockWindowingPlatform(() => windowImpl.Object);
            using (UnitTestApplication.Start(new TestServices(windowingPlatform: windowingPlatform)))
            {
                var target = new Window();
                target.Show();

                var raised = new List<WindowState>();
                target.GetObservable(Window.WindowStateProperty).Skip(1).Subscribe(s => raised.Add(s));

                // Set to Maximized - platform accepts and fires callback
                target.WindowState = WindowState.Maximized;
                Assert.Equal(WindowState.Maximized, target.WindowState);
                Assert.Contains(WindowState.Maximized, raised);

                // Set to FullScreen - platform accepts and fires callback
                raised.Clear();
                target.WindowState = WindowState.FullScreen;
                Assert.Equal(WindowState.FullScreen, target.WindowState);
                Assert.Contains(WindowState.FullScreen, raised);
            }
        }

        [Fact]
        public void WindowState_UsableGetter_Setter_Raises_Synthetic_Notification_When_Platform_Refuses()
        {
            var windowImpl = MockWindowingPlatform.CreateWindowMock();

            // Simulate a platform where the getter is usable but refuses state change requests.
            // Start in Maximized state, then refuse a request to go Normal.
            var platformState = WindowState.Normal;
            windowImpl.Setup(x => x.WindowStateGetterIsUsable).Returns(true);
            windowImpl.Setup(x => x.WindowState).Returns(() => platformState);
            windowImpl.SetupSet(x => x.WindowState = It.IsAny<WindowState>())
                .Callback<WindowState>(v =>
                {
                    // Platform accepts Maximized but refuses everything else
                    if (v == WindowState.Maximized)
                    {
                        platformState = v;
                        windowImpl.Object.WindowStateChanged?.Invoke(v);
                    }
                    // else: platform refuses, does not change state
                });

            var windowingPlatform = new MockWindowingPlatform(() => windowImpl.Object);
            using (UnitTestApplication.Start(new TestServices(windowingPlatform: windowingPlatform)))
            {
                var target = new Window();
                target.Show();

                // First, go to Maximized (accepted by platform)
                target.WindowState = WindowState.Maximized;
                Assert.Equal(WindowState.Maximized, target.WindowState);

                var raised = new List<AvaloniaPropertyChangedEventArgs>();
                target.PropertyChanged += (_, e) =>
                {
                    if (e.Property == Window.WindowStateProperty)
                        raised.Add(e);
                };

                // Now try to go to FullScreen - platform refuses, stays Maximized
                target.WindowState = WindowState.FullScreen;

                // The getter should still return Maximized because the platform refused
                Assert.Equal(WindowState.Maximized, target.WindowState);

                // A synthetic notification should have been raised so data bindings can recover
                Assert.NotEmpty(raised);
                Assert.Equal(WindowState.Maximized, raised[^1].GetNewValue<WindowState>());
            }
        }

        [Fact]
        public void WindowState_NonUsableGetter_Setter_Updates_Immediately()
        {
            var windowImpl = MockWindowingPlatform.CreateWindowMock();

            // Legacy behavior: WindowStateGetterIsUsable = false
            windowImpl.Setup(x => x.WindowStateGetterIsUsable).Returns(false);

            var windowingPlatform = new MockWindowingPlatform(() => windowImpl.Object);
            using (UnitTestApplication.Start(new TestServices(windowingPlatform: windowingPlatform)))
            {
                var target = new Window();
                target.Show();

                var raised = new List<WindowState>();
                target.GetObservable(Window.WindowStateProperty).Skip(1).Subscribe(s => raised.Add(s));

                // Set to Maximized - should update immediately regardless of platform behavior
                target.WindowState = WindowState.Maximized;

                Assert.Equal(WindowState.Maximized, target.WindowState);
                Assert.Contains(WindowState.Maximized, raised);

                // Verify the setter was forwarded to the platform impl
                windowImpl.VerifySet(x => x.WindowState = WindowState.Maximized);

                // Platform getter should never be called in legacy mode
                windowImpl.VerifyGet(x => x.WindowState, Times.Never());
            }
        }

        [Fact]
        public void WindowDecorationsTheme_Should_Apply_To_Decorations()
        {
            using var app = UnitTestApplication.Start(TestServices.StyledWindow);

            var windowImpl = MockWindowingPlatform.CreateWindowMock();
            windowImpl.Setup(x => x.NeedsManagedDecorations).Returns(true);
            windowImpl.Setup(x => x.RequestedDrawnDecorations).Returns(
                PlatformRequestedDrawnDecoration.TitleBar | PlatformRequestedDrawnDecoration.Border);

            var window = new Window(windowImpl.Object);

            var (theme1, content1) = CreateTheme();
            window.WindowDecorationsTheme = theme1;
            window.Show();

            var decorations = window.TopLevelHost.Decorations;
            Assert.NotNull(decorations);
            Assert.Same(theme1, decorations.Theme);
            Assert.Same(content1, decorations.Content);

            var (theme2, content2) = CreateTheme();
            window.WindowDecorationsTheme = theme2;

            Assert.Same(theme2, decorations.Theme);
            Assert.Same(content2, decorations.Content);

            static (ControlTheme theme, WindowDrawnDecorationsContent content) CreateTheme()
            {
                var content = new WindowDrawnDecorationsContent();

                var template = new WindowDrawnDecorationsTemplate
                {
                    Content = (IServiceProvider? _) => new TemplateResult<WindowDrawnDecorationsContent>(content, new NameScope())
                };

                var theme = new ControlTheme(typeof(WindowDrawnDecorations))
                {
                    Setters =
                    {
                        new Setter(WindowDrawnDecorations.TemplateProperty, template)
                    }
                };

                return (theme, content);
            }
        }

        [Fact]
        public void IsVisible_Setter_Should_Affect_Measurements_Inside_WindowDrawnDecorationsContent()
        {
            using var app = UnitTestApplication.Start(TestServices.StyledWindow);

            var windowImpl = MockWindowingPlatform.CreateWindowMock();
            windowImpl.Setup(x => x.NeedsManagedDecorations).Returns(true);
            windowImpl.Setup(x => x.RequestedDrawnDecorations).Returns(PlatformRequestedDrawnDecoration.TitleBar);

            var window = new Window(windowImpl.Object);

            var stackPanel = new StackPanel
            {
                Width = 32,
                Spacing = 2,
                Children =
                {
                    new Control { Height = 32 },
                    new Control
                    {
                        Height = 32,
                        Classes = { "hidden-by-style" }
                    },
                }
            };

            var contentControl = new ContentControl
            {
                Content = new Control
                {
                    Height = 32,
                    Width = 32,
                    Classes = { "hidden-by-style" }
                }
            };

            var content = new WindowDrawnDecorationsContent
            {
                Overlay = new ContentControl
                {
                    Content = new Panel
                    {
                        Children = { stackPanel, contentControl }
                    }
                }
            };

            var template = new WindowDrawnDecorationsTemplate
            {
                Content = (IServiceProvider? _) => new TemplateResult<WindowDrawnDecorationsContent>(content, new NameScope())
            };

            var theme = new ControlTheme(typeof(WindowDrawnDecorations))
            {
                Setters =
                {
                    new Setter(WindowDrawnDecorations.TemplateProperty, template)
                }
            };

            var style = new Style(x => x.Is<WindowDrawnDecorations>().Template().OfType<Control>().Class("hidden-by-style"))
            {
                Setters =
                {
                    new Setter(Visual.IsVisibleProperty, false)
                }
            };

            window.WindowDecorationsTheme = theme;
            window.Styles.Add(style);
            window.Show();
            window.Measure(Size.Infinity);

            Assert.Equal(new Size(), contentControl.DesiredSize);
            Assert.Equal(new Size(32, 32), stackPanel.DesiredSize);
        }

        public class TitleBarDecorationsTests : ScopedTestBase
        {
            private static Window CreateWindowWithDrawnDecorations(PlatformAllowedWindowActions allowedActions = PlatformAllowedWindowActions.All)
            {
                var windowImpl = MockWindowingPlatform.CreateWindowMock();
                windowImpl.Setup(x => x.NeedsManagedDecorations).Returns(true);
                windowImpl.Setup(x => x.RequestedDrawnDecorations).Returns(
                    PlatformRequestedDrawnDecoration.TitleBar | PlatformRequestedDrawnDecoration.Border);
                windowImpl.Setup(x => x.AllowedWindowActions).Returns(allowedActions);

                return new Window(windowImpl.Object);
            }

            private static void AssertClassDecorations(WindowDrawnDecorations drawnDecorations, TitleBarDecorations expected)
            {
                AssertClassDecoration(TitleBarDecorations.Title, ":has-title");
                AssertClassDecoration(TitleBarDecorations.MinimizeButton, ":has-minimize");
                AssertClassDecoration(TitleBarDecorations.MaximizeButton, ":has-maximize");
                AssertClassDecoration(TitleBarDecorations.CloseButton, ":has-close");
                AssertClassDecoration(TitleBarDecorations.FullScreenButton, ":has-fullscreen");

                void AssertClassDecoration(TitleBarDecorations decoration, string className)
                    => Assert.Equal(expected.HasFlag(decoration), drawnDecorations.Classes.Contains(className));
            }

            [Fact]
            public void All_Decorations_Should_Be_Visible_By_Default()
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var window = CreateWindowWithDrawnDecorations();
                window.Show();

                var decorations = window.TopLevelHost.Decorations;
                Assert.NotNull(decorations);
                Assert.Equal(TitleBarDecorations.All, decorations.TitleBarDecorations);
                AssertClassDecorations(decorations, TitleBarDecorations.All);
            }

            [Fact]
            public void Decorations_Set_Before_Show_Should_Apply_Correct_Classes()
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                const TitleBarDecorations decorations = TitleBarDecorations.Title | TitleBarDecorations.CloseButton;

                var window = CreateWindowWithDrawnDecorations();
                WindowDrawnDecorations.SetTitleBarDecorations(window, decorations);
                window.Show();

                var drawnDecorations = window.TopLevelHost.Decorations;
                Assert.NotNull(drawnDecorations);
                Assert.Equal(decorations, drawnDecorations.TitleBarDecorations);
                AssertClassDecorations(drawnDecorations, decorations);
            }

            [Fact]
            public void Decorations_Set_After_Show_Should_Apply_Correct_Classes()
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var window = CreateWindowWithDrawnDecorations();
                window.Show();

                var drawnDecorations = window.TopLevelHost.Decorations;
                Assert.NotNull(drawnDecorations);

                WindowDrawnDecorations.SetTitleBarDecorations(window, TitleBarDecorations.None);
                AssertClassDecorations(drawnDecorations, TitleBarDecorations.None);

                WindowDrawnDecorations.SetTitleBarDecorations(window, TitleBarDecorations.MinimizeButton);
                AssertClassDecorations(drawnDecorations, TitleBarDecorations.MinimizeButton);
            }

            [Fact]
            public void Decorations_Should_Not_Show_Buttons_Unsupported_By_The_Platform()
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var window = CreateWindowWithDrawnDecorations(PlatformAllowedWindowActions.Minimize);
                window.Show();

                var decorations = window.TopLevelHost.Decorations;
                Assert.NotNull(decorations);

                // Maximize and fullscreen are requested, but not allowed by the platform.
                AssertClassDecorations(
                    decorations,
                    TitleBarDecorations.Title | TitleBarDecorations.MinimizeButton | TitleBarDecorations.CloseButton);
            }
        }

        public class FullscreenPopoverTests : ScopedTestBase
        {
            private static Window CreateWindowWithDrawnDecorations(WindowDecorations windowDecorations)
            {
                var windowImpl = MockWindowingPlatform.CreateWindowMock();
                windowImpl.Setup(x => x.NeedsManagedDecorations).Returns(true);
                windowImpl.Setup(x => x.RequestedDrawnDecorations).Returns(
                    PlatformRequestedDrawnDecoration.TitleBar | PlatformRequestedDrawnDecoration.Border |
                    PlatformRequestedDrawnDecoration.ResizeGrips | PlatformRequestedDrawnDecoration.Shadow);

                var platformState = WindowState.Normal;
                windowImpl.Setup(x => x.WindowStateGetterIsUsable).Returns(true);
                windowImpl.Setup(x => x.WindowState).Returns(() => platformState);
                windowImpl.SetupSet(x => x.WindowState = It.IsAny<WindowState>())
                    .Callback<WindowState>(v =>
                    {
                        platformState = v;
                        windowImpl.Object.WindowStateChanged?.Invoke(v);
                    });

                return new Window(windowImpl.Object) { WindowDecorations = windowDecorations };
            }

            private static Control GetFullscreenPopover(Window window)
                => window.TopLevelHost.GetVisualChildren()
                    .OfType<Control>()
                    .Single(c => AutomationProperties.GetAutomationId(c) == "PopoverWindowChrome");

            private static void MovePointerToTopEdge(Window window)
                => new MouseTestHelper().Move(window.TopLevelHost, new Point(10, 0));

            [Theory]
            [InlineData(WindowDecorations.Full, false, true)]
            [InlineData(WindowDecorations.Full, true, true)]
            [InlineData(WindowDecorations.BorderOnly, false, false)]
            [InlineData(WindowDecorations.BorderOnly, true, false)]
            [InlineData(WindowDecorations.None, false, false)]
            [InlineData(WindowDecorations.None, true, false)]
            public void Popover_Should_Only_Show_In_Fullscreen_For_Windows_With_A_TitleBar(
                WindowDecorations windowDecorations,
                bool fullscreenBeforeShow,
                bool expectedVisible)
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var window = CreateWindowWithDrawnDecorations(windowDecorations);

                if (fullscreenBeforeShow)
                    window.WindowState = WindowState.FullScreen;

                window.Show();

                if (!fullscreenBeforeShow)
                    window.WindowState = WindowState.FullScreen;

                // The titlebar itself is never displayed in fullscreen.
                var decorations = window.TopLevelHost.Decorations;
                Assert.NotNull(decorations);
                Assert.False(decorations.HasTitleBar);
                Assert.Equal(0, decorations.TitleBarHeight);
                Assert.Equal(default, window.TopLevelHost.DecorationInset);

                var popover = GetFullscreenPopover(window);
                Assert.False(popover.IsVisible);

                MovePointerToTopEdge(window);

                Assert.Equal(expectedVisible, popover.IsVisible);
            }

            [Fact]
            public void Popover_Should_Not_Show_Outside_Of_Fullscreen()
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var window = CreateWindowWithDrawnDecorations(WindowDecorations.Full);
                window.Show();

                MovePointerToTopEdge(window);

                Assert.False(GetFullscreenPopover(window).IsVisible);
            }

            [Fact]
            public void Popover_Should_Follow_WindowDecorations_Changes_While_Fullscreen()
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow);

                var window = CreateWindowWithDrawnDecorations(WindowDecorations.Full);
                window.WindowState = WindowState.FullScreen;
                window.Show();

                var popover = GetFullscreenPopover(window);
                MovePointerToTopEdge(window);
                Assert.True(popover.IsVisible);

                window.WindowDecorations = WindowDecorations.None;
                Assert.False(popover.IsVisible);

                MovePointerToTopEdge(window);
                Assert.False(popover.IsVisible);

                window.WindowDecorations = WindowDecorations.Full;
                MovePointerToTopEdge(window);
                Assert.True(popover.IsVisible);
            }
        }

        private class TopmostWindow : Window
        {
            static TopmostWindow()
            {
                TopmostProperty.OverrideDefaultValue<TopmostWindow>(true);
            }
        }
    }
}
