using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.Input
{
    public class AccessKeyHandlerTests : ScopedTestBase
    {
        [Fact]
        public void Should_Raise_Key_Events_For_Unregistered_Access_Key()
        {
            var root = new TestRoot();
            var target = new AccessKeyHandler();
            var events = new List<string>();

            target.SetOwner(root);
            root.KeyDown += (s, e) => events.Add($"KeyDown {e.Key}");
            root.KeyUp += (s, e) => events.Add($"KeyUp {e.Key}");

            KeyDown(root, Key.LeftAlt);
            KeyDown(root, Key.A, "a", KeyModifiers.Alt);
            KeyUp(root, Key.A, "a", KeyModifiers.Alt);
            KeyUp(root, Key.LeftAlt);

            Assert.Equal(new[]
            {
                "KeyDown LeftAlt",
                "KeyDown A",
                "KeyUp A",
                "KeyUp LeftAlt",
            }, events);
        }

        [Fact]
        public void Should_Raise_Key_Events_For_Unregistered_Access_Key_With_MainMenu()
        {
            var root = new TestRoot();
            var target = new AccessKeyHandler();
            var menu = Mock.Of<IMainMenu>();
            var events = new List<string>();

            target.SetOwner(root);
            target.MainMenu = menu;
            root.KeyDown += (s, e) => events.Add($"KeyDown {e.Key}");
            root.KeyUp += (s, e) => events.Add($"KeyUp {e.Key}");

            KeyDown(root, Key.LeftAlt);
            KeyDown(root, Key.A, "a", KeyModifiers.Alt);
            KeyUp(root, Key.A, "a", KeyModifiers.Alt);
            KeyUp(root, Key.LeftAlt);

            Assert.Equal(new[]
            {
                "KeyDown LeftAlt",
                "KeyDown A",
                "KeyUp A",
                "KeyUp LeftAlt",
            }, events);
        }

        [Fact]
        public void Should_Raise_Key_Events_For_Alt_Key()
        {
            var root = new TestRoot();
            var target = new AccessKeyHandler();
            var events = new List<string>();

            target.SetOwner(root);
            root.KeyDown += (s, e) => events.Add($"KeyDown {e.Key}");
            root.KeyUp += (s, e) => events.Add($"KeyUp {e.Key}");

            KeyDown(root, Key.LeftAlt);
            KeyUp(root, Key.LeftAlt);

            Assert.Equal(new[]
            {
                "KeyDown LeftAlt",
                "KeyUp LeftAlt",
            }, events);
        }

        [Fact]
        public void Should_Raise_Key_Events_For_Alt_Key_With_MainMenu()
        {
            var root = new TestRoot();
            var target = new AccessKeyHandler();
            var menu = new Mock<IMainMenu>();
            var events = new List<string>();

            menu.SetupAllProperties();
            menu.Setup(x => x.Open()).Callback(() => menu.Setup(x => x.IsOpen).Returns(true));

            target.SetOwner(root);
            target.MainMenu = menu.Object;

            root.KeyDown += (s, e) => events.Add($"KeyDown {e.Key}");
            root.KeyUp += (s, e) => events.Add($"KeyUp {e.Key}");

            KeyDown(root, Key.LeftAlt);
            KeyUp(root, Key.LeftAlt);
            KeyDown(root, Key.LeftAlt);
            KeyUp(root, Key.LeftAlt);

            Assert.Equal(new[]
            {
                "KeyDown LeftAlt",
                "KeyUp LeftAlt",
                "KeyDown LeftAlt",
                "KeyUp LeftAlt",
            }, events);
        }

        [Fact]
        public void Should_Raise_Key_Events_For_Registered_Access_Key()
        {
            var button = new Button();
            var root = new TestRoot(button);
            var target = new AccessKeyHandler();
            var events = new List<string>();

            target.SetOwner(root);
            target.Register("A", button);
            root.KeyDown += (s, e) => events.Add($"KeyDown {e.Key}");
            root.KeyUp += (s, e) => events.Add($"KeyUp {e.Key}");

            KeyDown(root, Key.LeftAlt);
            KeyDown(root, Key.A, "a", KeyModifiers.Alt);
            KeyUp(root, Key.A, "a", KeyModifiers.Alt);
            KeyUp(root, Key.LeftAlt);

            // AccessKeyHandler marks the Alt+A KeyDown as Handled once it matches a registered
            // access key, so a plain KeyDown subscriber doesn't see it. KeyUp is unaffected: only
            // KeyUp for the Alt key itself is handled, not arbitrary registered access keys.
            Assert.Equal(new[]
            {
                "KeyDown LeftAlt",
                "KeyUp A",
                "KeyUp LeftAlt",
            }, events);
        }

        [Theory]
        [InlineData("A", Key.A, "a")]
        [InlineData("A", Key.Q, "a")]
        [InlineData("é", Key.D2, "é")]
        [InlineData("2", Key.D2, "2")]
        public void Should_Raise_AccessKey_For_Registered_Access_Key_Matching_KeySymbol(string registered, Key key, string keySymbol)
        {
            using (UnitTestApplication.Start(TestServices.RealFocus))
            {
                var button = new Button();
                var root = new TestRoot(button);
                var target = new AccessKeyHandler();
                var raised = 0;

                KeyboardDevice.Instance?.SetFocusedElement(button, NavigationMethod.Unspecified, KeyModifiers.None);

                target.SetOwner(root);
                target.Register(registered, button);
                button.AddHandler(AccessKeyHandler.AccessKeyEvent, (s, e) => ++raised);

                KeyDown(root, Key.LeftAlt);
                Assert.Equal(0, raised);

                KeyDown(root, key, keySymbol, KeyModifiers.Alt);
                Assert.Equal(1, raised);

                KeyUp(root, key, keySymbol, KeyModifiers.Alt);
                KeyUp(root, Key.LeftAlt);

                Assert.Equal(1, raised);
            }
        }

        [Fact]
        public void Should_Not_Raise_AccessKey_For_Registered_Access_Key_Not_Matching_KeySymbol()
        {
            using (UnitTestApplication.Start(TestServices.RealFocus))
            {
                var button = new Button();
                var root = new TestRoot(button);
                var target = new AccessKeyHandler();
                var raised = 0;

                KeyboardDevice.Instance?.SetFocusedElement(button, NavigationMethod.Unspecified, KeyModifiers.None);

                target.SetOwner(root);
                target.Register("A", button);
                button.AddHandler(AccessKeyHandler.AccessKeyEvent, (_, _) => ++raised);

                KeyDown(root, Key.LeftAlt);
                Assert.Equal(0, raised);

                KeyDown(root, Key.A, "q", KeyModifiers.Alt);
                Assert.Equal(0, raised);

                KeyUp(root, Key.A, "q", KeyModifiers.Alt);
                KeyUp(root, Key.LeftAlt);

                Assert.Equal(0, raised);
            }
        }

        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 1)]
        public void Should_Raise_AccessKey_For_Registered_Access_Key_When_Effectively_Enabled(bool enabled, int expected)
        {
            using (UnitTestApplication.Start(TestServices.RealFocus))
            {
                var button = new Button();
                var root = new TestRoot(button) { IsEnabled = enabled };
                var target = new AccessKeyHandler();
                var raised = 0;
                
                KeyboardDevice.Instance?.SetFocusedElement(button, NavigationMethod.Unspecified, KeyModifiers.None);
                
                target.SetOwner(root);
                target.Register("A", button);
                button.AddHandler(AccessKeyHandler.AccessKeyEvent, (s, e) => ++raised);

                KeyDown(root, Key.LeftAlt);
                Assert.Equal(0, raised);

                KeyDown(root, Key.A, "a", KeyModifiers.Alt);
                Assert.Equal(expected, raised);

                KeyUp(root, Key.A, "a", KeyModifiers.Alt);
                KeyUp(root, Key.LeftAlt);
                Assert.Equal(expected, raised);
            }
        }

        [Fact]
        public void Should_Raise_AccessKey_For_System_Key_Event_With_KeySymbol()
        {
            // Regression test for #20961: on Windows, WM_SYSKEYDOWN (Alt+key) previously
            // left KeySymbol null, breaking access keys. MapVirtualKey now provides KeySymbol.
            using (UnitTestApplication.Start(TestServices.RealFocus))
            {
                var button = new Button();
                var root = new TestRoot(button);
                var target = new AccessKeyHandler();
                var raised = 0;

                KeyboardDevice.Instance?.SetFocusedElement(button, NavigationMethod.Unspecified, KeyModifiers.None);

                target.SetOwner(root);
                target.Register("F", button);
                button.AddHandler(AccessKeyHandler.AccessKeyEvent, (s, e) => ++raised);

                KeyDown(root, Key.LeftAlt);
                Assert.Equal(0, raised);

                // MapVirtualKey provides lowercase KeySymbol for system key events
                KeyDown(root, Key.F, "f", KeyModifiers.Alt);
                Assert.Equal(1, raised);
            }
        }

        [Fact]
        public void Should_Open_MainMenu_On_Alt_KeyUp()
        {
            using (UnitTestApplication.Start(TestServices.RealFocus))
            {
                var target = new AccessKeyHandler();
                var menu = new FakeMenu();
                var root = new TestRoot(menu);

                KeyboardDevice.Instance?.SetFocusedElement(menu, NavigationMethod.Unspecified,
                    KeyModifiers.None);

                target.SetOwner(root);
                target.MainMenu = menu;

                KeyDown(root, Key.LeftAlt);
                Assert.Equal(0, menu.TimesOpenCalled);
                
                KeyUp(root, Key.LeftAlt);
                Assert.Equal(1, menu.TimesOpenCalled);
            }
        }

        [Theory]
        [InlineData(Key.LeftShift, KeyModifiers.Shift)]
        [InlineData(Key.LeftCtrl, KeyModifiers.Control)]
        [InlineData(Key.LWin, KeyModifiers.Meta)]
        public void Should_Not_Open_MainMenu_On_Alt_KeyUp_When_Alt_Is_Pressed_With_Another_Modifier(
            Key modifierKey,
            KeyModifiers modifier)
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);

            var target = new AccessKeyHandler();
            var menu = new FakeMenu();
            var root = new TestRoot(menu);

            target.SetOwner(root);
            target.MainMenu = menu;

            KeyDown(root, modifierKey, modifiers: modifier);
            KeyDown(root, Key.LeftAlt, modifiers: modifier | KeyModifiers.Alt);
            KeyUp(root, Key.LeftAlt, modifiers: modifier);
            KeyUp(root, modifierKey);

            Assert.Equal(0, menu.TimesOpenCalled);
        }

        [Fact]
        public void Should_Open_MainMenu_On_Alt_KeyUp_After_Alt_Was_Pressed_With_Another_Modifier()
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);

            var target = new AccessKeyHandler();
            var menu = new FakeMenu();
            var root = new TestRoot(menu);

            target.SetOwner(root);
            target.MainMenu = menu;

            KeyDown(root, Key.LeftShift, modifiers: KeyModifiers.Shift);
            KeyDown(root, Key.LeftAlt, modifiers: KeyModifiers.Shift | KeyModifiers.Alt);
            KeyUp(root, Key.LeftAlt, modifiers: KeyModifiers.Shift);
            KeyUp(root, Key.LeftShift);

            KeyDown(root, Key.LeftAlt, modifiers: KeyModifiers.Alt);
            KeyUp(root, Key.LeftAlt);

            Assert.Equal(1, menu.TimesOpenCalled);
        }

        [Fact]
        public void Should_Open_MainMenu_On_Alt_KeyUp_After_Chord_Whose_Alt_KeyUp_Was_Missed()
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);

            var target = new AccessKeyHandler();
            var menu = new FakeMenu();
            var root = new TestRoot(menu);

            target.SetOwner(root);
            target.MainMenu = menu;

            // Shift+Alt+Tab: the window is deactivated before it receives any key up.
            KeyDown(root, Key.LeftShift, modifiers: KeyModifiers.Shift);
            KeyDown(root, Key.LeftAlt, modifiers: KeyModifiers.Shift | KeyModifiers.Alt);

            KeyDown(root, Key.LeftAlt, modifiers: KeyModifiers.Alt);
            KeyUp(root, Key.LeftAlt);

            Assert.Equal(1, menu.TimesOpenCalled);
        }

        [Theory]
        [InlineData(Key.LeftShift, KeyModifiers.Shift)]
        [InlineData(Key.RightShift, KeyModifiers.Shift)]
        [InlineData(Key.LeftCtrl, KeyModifiers.Control)]
        [InlineData(Key.RightCtrl, KeyModifiers.Control)]
        [InlineData(Key.LWin, KeyModifiers.Meta)]
        [InlineData(Key.RWin, KeyModifiers.Meta)]
        public void Should_Not_Open_MainMenu_On_Alt_KeyUp_When_Modifier_Is_Released_Before_Alt(
            Key modifierKey,
            KeyModifiers modifier)
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);

            var target = new AccessKeyHandler();
            var menu = new FakeMenu();
            var root = new TestRoot(menu);

            target.SetOwner(root);
            target.MainMenu = menu;

            KeyDown(root, modifierKey, modifiers: modifier);
            KeyDown(root, Key.LeftAlt, modifiers: modifier | KeyModifiers.Alt);
            KeyUp(root, modifierKey, modifiers: KeyModifiers.Alt);
            KeyUp(root, Key.LeftAlt);

            Assert.Equal(0, menu.TimesOpenCalled);
        }

        [Fact]
        public void Should_Not_Open_MainMenu_On_Alt_KeyUp_When_Alt_Repeats_After_Modifier_Is_Released()
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);

            var target = new AccessKeyHandler();
            var menu = new FakeMenu();
            var root = new TestRoot(menu);

            target.SetOwner(root);
            target.MainMenu = menu;

            KeyDown(root, Key.LeftShift, modifiers: KeyModifiers.Shift);
            KeyDown(root, Key.LeftAlt, modifiers: KeyModifiers.Shift | KeyModifiers.Alt);
            KeyUp(root, Key.LeftShift, modifiers: KeyModifiers.Alt);
            KeyDown(root, Key.LeftAlt, modifiers: KeyModifiers.Alt);
            KeyUp(root, Key.LeftAlt);

            Assert.Equal(0, menu.TimesOpenCalled);
        }

        [Fact]
        public void Should_Not_Open_MainMenu_On_AltGr_KeyUp()
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);

            var target = new AccessKeyHandler();
            var menu = new FakeMenu();
            var root = new TestRoot(menu);

            target.SetOwner(root);
            target.MainMenu = menu;

            // Windows reports AltGr as LeftCtrl+RightAlt.
            KeyDown(root, Key.LeftCtrl, modifiers: KeyModifiers.Control);
            KeyDown(root, Key.RightAlt, modifiers: KeyModifiers.Control | KeyModifiers.Alt);
            KeyUp(root, Key.LeftCtrl, modifiers: KeyModifiers.Alt);
            KeyUp(root, Key.RightAlt);

            Assert.Equal(0, menu.TimesOpenCalled);
        }

        [Theory]
        [InlineData(Key.LeftShift, KeyModifiers.Shift)]
        [InlineData(Key.LeftCtrl, KeyModifiers.Control)]
        [InlineData(Key.LWin, KeyModifiers.Meta)]
        public void Should_Show_AccessKeys_When_Alt_Is_Pressed_With_Another_Modifier(
            Key modifierKey,
            KeyModifiers modifier)
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);

            var target = new AccessKeyHandler();
            var root = new TestRoot();

            target.SetOwner(root);

            KeyDown(root, modifierKey, modifiers: modifier);
            KeyDown(root, Key.LeftAlt, modifiers: modifier | KeyModifiers.Alt);

            Assert.True(root.GetValue(AccessKeyHandler.ShowAccessKeyProperty));
        }

        private sealed class RootWithPlatformSettings(Control child, IPlatformSettings platformSettings) : TestRoot(child), IPresentationSource
        {
            IPlatformSettings IPresentationSource.PlatformSettings => platformSettings;
        }

        [Fact]
        public void Should_Use_Owners_PlatformSettings_Instead_Of_Global_Settings()
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);

            // Ensure that we can configure a local scope with a different access key modifier.
            var globalAccessKeyModifier = Application.Current!.PlatformSettings!.HotkeyConfiguration.AccessKeyModifier;
            var localAccessKeyModifier = (globalAccessKeyModifier == KeyModifiers.Control) ? KeyModifiers.Alt : KeyModifiers.Control;

            static Key MapModifier(KeyModifiers modifier) =>
                modifier switch
                {
                    KeyModifiers.Alt => Key.LeftAlt,
                    KeyModifiers.Control => Key.LeftCtrl,
                    KeyModifiers.Shift => Key.LeftShift,
                    KeyModifiers.Meta => Key.LWin,
                    _ => throw new Exception("AccessKeyModifier is not a recognized KeyModifier")
                };

            var globalAccessKey = MapModifier(globalAccessKeyModifier);
            var localAccessKey = MapModifier(localAccessKeyModifier);

            var configuration =
                new PlatformHotkeyConfiguration
                {
                    AccessKeyModifier = localAccessKeyModifier
                };

            var settings = new Mock<IPlatformSettings>();
            settings.Setup(x => x.HotkeyConfiguration).Returns(configuration);

            var button = new Button();
            var root = new RootWithPlatformSettings(button, settings.Object);
            var target = new AccessKeyHandler();
            var clicks = 0;

            target.SetOwner(root);
            target.Register("N", button);
            button.Click += (_, _) => clicks++;

            // The globally configured modifier should not reveal or invoke access keys in this root.
            KeyDown(root, globalAccessKey, modifiers: globalAccessKeyModifier);
            Assert.False(root.GetValue(AccessKeyHandler.ShowAccessKeyProperty));

            KeyDown(root, Key.N, "n", globalAccessKeyModifier);
            KeyUp(root, Key.N, "n", globalAccessKeyModifier);
            KeyUp(root, globalAccessKey);

            Assert.Equal(0, clicks);

            // The root-specific modifier should reveal and invoke access keys.
            KeyDown(root, localAccessKey, modifiers: localAccessKeyModifier);
            Assert.True(root.GetValue(AccessKeyHandler.ShowAccessKeyProperty));

            KeyDown(root, Key.N, "n", localAccessKeyModifier);
            KeyUp(root, Key.N, "n", localAccessKeyModifier);
            KeyUp(root, localAccessKey);

            Assert.Equal(1, clicks);
        }
        [Theory]
        [InlineData(Key.LeftShift, KeyModifiers.Shift)]
        [InlineData(Key.LeftCtrl, KeyModifiers.Control)]
        [InlineData(Key.LWin, KeyModifiers.Meta)]
        public void Should_Close_Open_MainMenu_When_Alt_Is_Pressed_With_Another_Modifier(Key modifierKey,
            KeyModifiers modifier)
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);

            var target = new AccessKeyHandler();
            var menu = new Mock<IMainMenu>();
            var root = new TestRoot();

            menu.Setup(x => x.IsOpen).Returns(true);

            target.SetOwner(root);
            target.MainMenu = menu.Object;

            KeyDown(root, modifierKey, modifiers: modifier);
            KeyDown(root, Key.LeftAlt, modifiers: modifier | KeyModifiers.Alt);
            KeyUp(root, Key.LeftAlt, modifiers: modifier);
            KeyUp(root, modifierKey);

            menu.Verify(x => x.Close(), Times.Once);
            menu.Verify(x => x.Open(), Times.Never);
        }

        [Fact]
        public void Should_Raise_AccessKey_When_Nothing_Is_Focused()
        {
            using (UnitTestApplication.Start(TestServices.RealFocus))
            {
                var button = new Button();
                var root = new TestRoot(button);
                var target = new AccessKeyHandler();
                var raised = 0;

                Assert.Null(KeyboardDevice.Instance?.FocusedElement);

                target.SetOwner(root);
                target.Register("A", button);
                button.AddHandler(AccessKeyHandler.AccessKeyEvent, (s, e) => ++raised);

                KeyDown(root, Key.LeftAlt);
                KeyDown(root, Key.A, "a", KeyModifiers.Alt);

                Assert.Equal(1, raised);
            }
        }

        [Fact]
        public void Should_Raise_AccessKey_When_Owner_Itself_Is_Focused()
        {
            using (UnitTestApplication.Start(TestServices.RealFocus))
            {
                var button = new Button();
                var root = new TestRoot(button);
                var target = new AccessKeyHandler();
                var raised = 0;

                KeyboardDevice.Instance?.SetFocusedElement(root, NavigationMethod.Unspecified, KeyModifiers.None);

                target.SetOwner(root);
                target.Register("A", button);
                button.AddHandler(AccessKeyHandler.AccessKeyEvent, (s, e) => ++raised);

                KeyDown(root, Key.LeftAlt);
                KeyDown(root, Key.A, "a", KeyModifiers.Alt);

                Assert.Equal(1, raised);
            }
        }

        [Fact]
        public void Should_Open_MainMenu_On_Alt_KeyUp_When_Nothing_Is_Focused()
        {
            using (UnitTestApplication.Start(TestServices.RealFocus))
            {
                var target = new AccessKeyHandler();
                var menu = new FakeMenu();
                var root = new TestRoot(menu);

                Assert.Null(KeyboardDevice.Instance?.FocusedElement);

                target.SetOwner(root);
                target.MainMenu = menu;

                KeyDown(root, Key.LeftAlt);
                Assert.Equal(0, menu.TimesOpenCalled);

                KeyUp(root, Key.LeftAlt);
                Assert.Equal(1, menu.TimesOpenCalled);
            }
        }
        
        [Fact]
        public void Should_Raise_AccessKey_When_Focus_Is_On_Descendant()
        {
            using (UnitTestApplication.Start(TestServices.RealFocus))
            {
                var button = new Button();
                var root = new TestRoot(button);
                var target = new AccessKeyHandler();
                var raised = 0;

                KeyboardDevice.Instance?.SetFocusedElement(button, NavigationMethod.Unspecified, KeyModifiers.None);

                target.SetOwner(root);
                target.Register("A", button);
                button.AddHandler(AccessKeyHandler.AccessKeyEvent, (s, e) => ++raised);

                KeyDown(button, Key.LeftAlt);
                KeyDown(button, Key.A, "a", KeyModifiers.Alt);

                Assert.Equal(1, raised);
            }
        }

        [Theory]
        [InlineData(KeyModifiers.Alt, Key.LeftAlt)]
        [InlineData(KeyModifiers.Alt, Key.RightAlt)]
        [InlineData(KeyModifiers.Control, Key.LeftCtrl)]
        [InlineData(KeyModifiers.Control, Key.RightCtrl)]
        [InlineData(KeyModifiers.Meta, Key.LWin)]
        [InlineData(KeyModifiers.Meta, Key.RWin)]
        public void Should_Show_And_Invoke_AccessKeys_With_Configured_Modifier(KeyModifiers modifier, Key key)
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);
            Application.Current!.PlatformSettings!.HotkeyConfiguration.AccessKeyModifier = modifier;

            var button = new Button();
            var root = new TestRoot(button);
            var target = new AccessKeyHandler();
            var clicks = 0;
            target.SetOwner(root);
            target.Register("N", button);
            button.Click += (_, _) => clicks++;

            Assert.False(root.GetValue(AccessKeyHandler.ShowAccessKeyProperty));
            KeyDown(root, key, modifiers: modifier);
            Assert.True(root.GetValue(AccessKeyHandler.ShowAccessKeyProperty));

            KeyDown(root, Key.N, "n", modifier);
            KeyUp(root, Key.N, "n", modifier);
            KeyUp(root, key);

            Assert.Equal(1, clicks);
        }

        [Theory]
        [InlineData(KeyModifiers.None)]
        [InlineData(KeyModifiers.Alt)]
        [InlineData(KeyModifiers.Meta)]
        [InlineData(KeyModifiers.Control | KeyModifiers.Alt)]
        [InlineData(KeyModifiers.Control | KeyModifiers.Meta)]
        public void Should_Not_Invoke_AccessKeys_With_Conflicting_Modifiers_When_Configured_For_Control(
            KeyModifiers modifiers)
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);
            Application.Current!.PlatformSettings!.HotkeyConfiguration.AccessKeyModifier = KeyModifiers.Control;

            var button = new Button();
            var root = new TestRoot(button);
            var target = new AccessKeyHandler();
            var raised = 0;
            bool? handled = null;
            target.SetOwner(root);
            target.Register("N", button);
            button.AddHandler(AccessKeyHandler.AccessKeyEvent, (_, _) => raised++);
            root.AddHandler(InputElement.KeyDownEvent, (_, e) => handled = e.Handled, handledEventsToo: true);

            KeyDown(root, Key.N, "n", modifiers);

            Assert.Equal(0, raised);
            Assert.False(handled);
        }

        [Fact]
        public void Should_Match_KeySymbol_With_Control_And_Shift()
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);
            Application.Current!.PlatformSettings!.HotkeyConfiguration.AccessKeyModifier = KeyModifiers.Control;

            var button = new Button();
            var root = new TestRoot(button);
            var target = new AccessKeyHandler();
            var raised = 0;
            target.SetOwner(root);
            target.Register("N", button);
            button.AddHandler(AccessKeyHandler.AccessKeyEvent, (_, _) => raised++);

            KeyDown(root, Key.N, "Q", KeyModifiers.Control | KeyModifiers.Shift);
            Assert.Equal(0, raised);
            KeyDown(root, Key.Q, "N", KeyModifiers.Control | KeyModifiers.Shift);
            Assert.Equal(1, raised);
        }

        [Theory]
        [InlineData(KeyModifiers.Control, Key.LeftCtrl)]
        [InlineData(KeyModifiers.Control, Key.RightCtrl)]
        [InlineData(KeyModifiers.Meta, Key.LWin)]
        [InlineData(KeyModifiers.Meta, Key.RWin)]
        public void Should_Toggle_MainMenu_With_Configured_Modifier(KeyModifiers modifier, Key key)
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);
            Application.Current!.PlatformSettings!.HotkeyConfiguration.AccessKeyModifier = modifier;

            var root = new TestRoot();
            var target = new AccessKeyHandler();
            var menu = new Mock<IMainMenu>();
            menu.Setup(x => x.Open()).Callback(() => menu.Setup(x => x.IsOpen).Returns(true));
            menu.Setup(x => x.Close()).Callback(() => menu.Setup(x => x.IsOpen).Returns(false));
            target.SetOwner(root);
            target.MainMenu = menu.Object;

            // Alt is no longer the access key modifier.
            KeyDown(root, Key.LeftAlt, modifiers: KeyModifiers.Alt);
            Assert.False(root.GetValue(AccessKeyHandler.ShowAccessKeyProperty));
            KeyUp(root, Key.LeftAlt);
            menu.Verify(x => x.Open(), Times.Never);

            KeyDown(root, key, modifiers: modifier);
            menu.Verify(x => x.Open(), Times.Never);
            KeyUp(root, key);
            menu.Verify(x => x.Open(), Times.Once);

            KeyDown(root, key, modifiers: modifier);
            KeyUp(root, key);
            menu.Verify(x => x.Close(), Times.Once);
            menu.Verify(x => x.Open(), Times.Once);
        }

        [Theory]
        [InlineData(Key.Tab, KeyModifiers.None)]
        [InlineData(Key.LeftAlt, KeyModifiers.Alt)]
        [InlineData(Key.LWin, KeyModifiers.Meta)]
        public void Should_Not_Open_MainMenu_After_Control_Chord(Key otherKey, KeyModifiers otherModifier)
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);
            Application.Current!.PlatformSettings!.HotkeyConfiguration.AccessKeyModifier = KeyModifiers.Control;

            var menu = new FakeMenu();
            var root = new TestRoot(menu);
            var target = new AccessKeyHandler();
            target.SetOwner(root);
            target.MainMenu = menu;

            KeyDown(root, Key.LeftCtrl, modifiers: KeyModifiers.Control);
            KeyDown(root, otherKey, modifiers: KeyModifiers.Control | otherModifier);
            KeyUp(root, otherKey, modifiers: KeyModifiers.Control);
            KeyUp(root, Key.LeftCtrl);

            Assert.Equal(0, menu.TimesOpenCalled);

            KeyDown(root, Key.LeftCtrl, modifiers: KeyModifiers.Control);
            KeyUp(root, Key.LeftCtrl);
            Assert.Equal(1, menu.TimesOpenCalled);
        }

        [Fact]
        public void Should_Not_Open_MainMenu_When_Option_Is_Released_Before_Configured_Control()
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);
            Application.Current!.PlatformSettings!.HotkeyConfiguration.AccessKeyModifier = KeyModifiers.Control;

            var menu = new FakeMenu();
            var root = new TestRoot(menu);
            var target = new AccessKeyHandler();
            target.SetOwner(root);
            target.MainMenu = menu;

            KeyDown(root, Key.LeftAlt, modifiers: KeyModifiers.Alt);
            KeyDown(root, Key.LeftCtrl, modifiers: KeyModifiers.Alt | KeyModifiers.Control);
            KeyUp(root, Key.LeftAlt, modifiers: KeyModifiers.Control);
            KeyUp(root, Key.LeftCtrl);

            Assert.Equal(0, menu.TimesOpenCalled);
        }

        [Fact]
        public void Should_Default_To_Alt_For_All_Platforms()
        {
            Assert.Equal(KeyModifiers.Alt, new PlatformHotkeyConfiguration().AccessKeyModifier);
            Assert.Equal(KeyModifiers.Alt, PlatformHotkeyConfiguration.Apple.AccessKeyModifier);
        }

        [Theory]
        [InlineData(KeyModifiers.None)]
        [InlineData(KeyModifiers.Shift)]
        [InlineData(KeyModifiers.Control | KeyModifiers.Alt)]
        public void Should_Reject_Unsupported_AccessKey_Modifiers(KeyModifiers modifier)
        {
            var configuration = new PlatformHotkeyConfiguration();

            Assert.Throws<ArgumentOutOfRangeException>(() => configuration.AccessKeyModifier = modifier);
        }

        private static void KeyDown(IInputElement target, Key key, string? keySymbol = null, KeyModifiers modifiers = KeyModifiers.None)
        {
            target.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = key,
                KeySymbol = keySymbol,
                KeyModifiers = modifiers,
            });
        }

        private static void KeyUp(IInputElement target, Key key, string? keySymbol = null, KeyModifiers modifiers = KeyModifiers.None)
        {
            target.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyUpEvent,
                Key = key,
                KeySymbol = keySymbol,
                KeyModifiers = modifiers,
            });
        }
        
        class FakeMenu : Menu
        {
            public int TimesOpenCalled { get; set; }
            
            public override void Open()
            {
                TimesOpenCalled++;
            }
        }
    }
}
