using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Android;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Xunit;

#nullable enable

namespace Avalonia.Controls.UnitTests.Automation
{
    public class ControlAutomationPeerTests
    {
        public class Children : ScopedTestBase
        {
            [Fact]
            public void Creates_Children_For_Controls_In_Visual_Tree()
            {
                var panel = new Panel
                {
                    Children =
                    {
                        new Border(),
                        new Border(),
                    },
                };

                var target = CreatePeer(panel);

                Assert.Equal(
                    panel.GetVisualChildren(),
                    target.GetChildren().Cast<ControlAutomationPeer>().Select(x => x.Owner));
            }

            [Fact]
            public void Creates_Children_when_Controls_Attached_To_Visual_Tree()
            {
                var contentControl = new ContentControl
                {
                    Template = new FuncControlTemplate<ContentControl>((o, _) =>
                        new ContentPresenter
                        {
                            Name = "PART_ContentPresenter",
                            [!ContentPresenter.ContentProperty] = o[!ContentControl.ContentProperty],
                        }),
                    Content = new Border(),
                };

                var target = CreatePeer(contentControl);

                Assert.Empty(target.GetChildren());

                contentControl.Measure(Size.Infinity);

                Assert.Equal(1, target.GetChildren().Count);
            }

            [Fact]
            public void Updates_Children_When_VisualChildren_Added()
            {
                var panel = new Panel
                {
                    Children =
                    {
                        new Border(),
                        new Border(),
                    },
                };

                var target = CreatePeer(panel);
                var children = target.GetChildren();

                Assert.Equal(2, children.Count);

                panel.Children.Add(new Decorator());

                children = target.GetChildren();
                Assert.Equal(3, children.Count);
            }

            [Fact]
            public void Updates_Children_When_VisualChildren_Removed()
            {
                var panel = new Panel
                {
                    Children =
                    {
                        new Border(),
                        new Border(),
                    },
                };

                var target = CreatePeer(panel);
                var children = target.GetChildren();

                Assert.Equal(2, children.Count);

                panel.Children.RemoveAt(1);

                children = target.GetChildren();
                Assert.Equal(1, children.Count);
            }

            [Fact]
            public void Updates_Children_When_Visibility_Changes_From_Visible_To_Invisible()
            {
                var panel = new Panel
                {
                    Children =
                    {
                        new Border(),
                        new Border(),
                    },
                };

                var target = CreatePeer(panel);
                var children = target.GetChildren();

                Assert.Equal(2, children.Count);

                panel.Children[1].IsVisible = false;
                children = target.GetChildren();
                Assert.Equal(1, children.Count);

                panel.Children[1].IsVisible = true;
                children = target.GetChildren();
                Assert.Equal(2, children.Count);
            }

            [Fact]
            public void Updates_Children_When_Visibility_Changes_From_Invisible_To_Visible()
            {
                var panel = new Panel
                {
                    Children =
                    {
                        new Border(),
                        new Border { IsVisible = false },
                    },
                };

                var target = CreatePeer(panel);
                var children = target.GetChildren();
                Assert.Equal(1, children.Count);

                panel.Children[1].IsVisible = true;
                children = target.GetChildren();
                Assert.Equal(2, children.Count);
            }
        }

        public class Parent : ScopedTestBase
        {
            [Fact]
            public void Connects_Peer_To_Tree_When_GetParent_Called()
            {
                var border = new Border();
                var tree = new Decorator
                {
                    Child = new Decorator
                    {
                        Child = border,
                    }
                };

                // We're accessing Border directly without going via its ancestors. Because the tree
                // is built lazily, ensure that calling GetParent causes the ancestor tree to be built.
                var target = CreatePeer(border);

                var parentPeer = Assert.IsAssignableFrom<ControlAutomationPeer>(target.GetParent());
                Assert.Same(border.GetVisualParent(), parentPeer.Owner);
            }

            [Fact]
            public void Parent_Updated_When_Moved_To_Separate_Visual_Tree()
            {
                var border = new Border();
                var root1 = new Decorator { Child = border };
                var root2 = new Decorator();
                var target = CreatePeer(border);

                var parentPeer = Assert.IsAssignableFrom<ControlAutomationPeer>(target.GetParent());
                Assert.Same(root1, parentPeer.Owner);

                root1.Child = null;

                Assert.Null(target.GetParent());

                root2.Child = border;

                parentPeer = Assert.IsAssignableFrom<ControlAutomationPeer>(target.GetParent());
                Assert.Same(root2, parentPeer.Owner);
            }

            [Fact]
            public void Parent_Updated_When_Visibility_Changes_And_Children_Are_Read_Again()
            {
                var child = new Border();
                var panel = new StackPanel { Children = { child, new Border() } };
                var parent = CreatePeer(panel);
                var target = CreatePeer(child);
                Assert.Same(parent, target.GetParent());

                panel.Children.RemoveAt(1);
                Assert.Same(parent, target.GetParent());

                child.IsVisible = false;
                Assert.Empty(parent.GetChildren());
                Assert.Null(target.GetParent());

                child.IsVisible = true;
                Assert.Same(target, Assert.Single(parent.GetChildren()));
                Assert.Same(parent, target.GetParent());
            }

            [Fact]
            public void PopupRoot_Parent_Kept_When_Popup_Children_Read_Before_Opened()
            {
                using var app = UnitTestApplication.Start(TestServices.StyledWindow.With(
                    windowingPlatform: new MockWindowingPlatform(null, x => MockWindowingPlatform.CreatePopupMock(x).Object)));

                var placementTarget = new Button();
                var popup = new Popup { PlacementTarget = placementTarget, Child = new Button() };
                var window = new Window { Content = new StackPanel { Children = { placementTarget, popup } } };
                window.Show();

                var popupPeer = CreatePeer(popup);
                popup.PropertyChanged += (_, e) =>
                {
                    if (e.Property == Popup.IsOpenProperty && popup.IsOpen)
                        popupPeer.GetChildren();
                };

                popup.Open();

                var target = CreatePeer(Assert.IsType<PopupRoot>(popup.Host));
                Assert.Same(popupPeer, target.GetParent());
                Assert.Same(target, Assert.Single(popupPeer.GetChildren()));
            }

            [Fact]
            public void NonVisual_Child_Keeps_Parent_Until_Removed_From_Automation_Tree()
            {
                var child = CreatePeer(new Button());
                var parent = new CustomParentPeer { Child = child };
                Assert.Same(child, Assert.Single(parent.GetChildren()));

                parent.Refresh();
                Assert.Same(parent, child.GetParent());
                Assert.Same(child, Assert.Single(parent.GetChildren()));

                parent.Child = null;
                parent.Refresh();
                Assert.Empty(parent.GetChildren());
                Assert.Null(child.GetParent());
            }

            [Theory]
            [InlineData(false)]
            [InlineData(true)]
            public void Parent_Restored_When_Control_Shown_Before_Children_Are_Read(bool readParentWhileHidden)
            {
                var border = new Border();
                var parent = CreatePeer(new StackPanel { Children = { border } });
                var target = CreatePeer(border);
                Assert.Same(parent, target.GetParent());

                border.IsVisible = false;
                Assert.Empty(parent.GetChildren());

                if (readParentWhileHidden)
                    Assert.Null(target.GetParent());

                border.IsVisible = true;
                Assert.Same(parent, target.GetParent());
            }

            [Fact]
            public void NonVisual_Child_Keeps_Parent_When_Hidden_And_Shown()
            {
                var border = new Border();
                var child = CreatePeer(border);
                var parent = new CustomParentPeer { Child = child };
                Assert.Same(child, Assert.Single(parent.GetChildren()));

                border.IsVisible = false;
                border.IsVisible = true;
                Assert.Same(parent, child.GetParent());
            }

            private sealed class CustomParentPeer() : ControlAutomationPeer(new Border())
            {
                public AutomationPeer? Child { get; set; }
                public void Refresh() => InvalidateChildren();
                protected override IReadOnlyList<AutomationPeer>? GetChildrenCore() => Child is { } child ? [child] : null;
            }

            [Fact]
            public void Parent_Kept_When_New_Parent_Reads_Children_Before_Old_Parent()
            {
                var border = new Border();
                var oldParent = new Decorator { Child = border };
                var newParent = new Decorator();
                var root = new StackPanel { Children = { oldParent, newParent } };
                var oldParentPeer = CreatePeer(oldParent);
                var newParentPeer = CreatePeer(newParent);
                var target = CreatePeer(border);

                CreatePeer(root).GetChildren();
                Assert.Same(oldParentPeer, target.GetParent());

                oldParent.Child = null;
                newParent.Child = border;

                // An automation client may read the new parent's children before the old parent's.
                Assert.Contains(target, newParentPeer.GetChildren());
                Assert.DoesNotContain(target, oldParentPeer.GetChildren());

                Assert.Same(newParentPeer, target.GetParent());
            }
        }

        public class AutomationIdNotifications : ScopedTestBase
        {
            [Fact]
            public void Raises_PropertyChanged_When_AutomationId_Set()
            {
                var button = new Button();
                var peer = CreatePeer(button);
                var raised = new List<AutomationPropertyChangedEventArgs>();
                peer.PropertyChanged += (_, e) => raised.Add(e);

                AutomationProperties.SetAutomationId(button, "btn1");

                Assert.Single(raised);
                Assert.Same(AutomationElementIdentifiers.AutomationIdProperty, raised[0].Property);
                Assert.Equal("btn1", raised[0].NewValue);
            }

            [Fact]
            public void AutomationId_Overrides_Name_Fallback_In_Notification()
            {
                // Name="fallback" is set before styles apply (the only valid window),
                // then AutomationId is set at runtime and the notification should reflect
                // the explicit AutomationId, not the Name fallback.
                var button = new Button { Name = "fallback" };
                var peer = CreatePeer(button);
                var raised = new List<AutomationPropertyChangedEventArgs>();
                peer.PropertyChanged += (_, e) => raised.Add(e);

                AutomationProperties.SetAutomationId(button, "explicit");

                Assert.Single(raised);
                Assert.Same(AutomationElementIdentifiers.AutomationIdProperty, raised[0].Property);
                Assert.Equal("explicit", raised[0].NewValue);
            }
        }

        public class PositionAndSizeOfSet : ScopedTestBase
        {
            [Fact]
            public void Returns_Unset_Values_By_Default()
            {
                var peer = CreatePeer(new Button());

                Assert.Equal(-1, peer.GetPositionInSet());
                Assert.Equal(-1, peer.GetSizeOfSet());
            }

            [Fact]
            public void Returns_Attached_Property_Values()
            {
                var button = new Button();
                AutomationProperties.SetPositionInSet(button, 2);
                AutomationProperties.SetSizeOfSet(button, 3);

                var peer = CreatePeer(button);

                Assert.Equal(2, peer.GetPositionInSet());
                Assert.Equal(3, peer.GetSizeOfSet());
            }

            [Fact]
            public void Raises_PropertyChanged_When_PositionInSet_Changes()
            {
                var button = new Button();
                var peer = CreatePeer(button);
                var raised = new List<AutomationPropertyChangedEventArgs>();
                peer.PropertyChanged += (_, e) => raised.Add(e);

                AutomationProperties.SetPositionInSet(button, 2);

                Assert.Single(raised);
                Assert.Same(AutomationElementIdentifiers.PositionInSetProperty, raised[0].Property);
                Assert.Equal(-1, raised[0].OldValue);
                Assert.Equal(2, raised[0].NewValue);
            }

            [Fact]
            public void Raises_PropertyChanged_When_SizeOfSet_Changes()
            {
                var button = new Button();
                var peer = CreatePeer(button);
                var raised = new List<AutomationPropertyChangedEventArgs>();
                peer.PropertyChanged += (_, e) => raised.Add(e);

                AutomationProperties.SetSizeOfSet(button, 3);

                Assert.Single(raised);
                Assert.Same(AutomationElementIdentifiers.SizeOfSetProperty, raised[0].Property);
                Assert.Equal(-1, raised[0].OldValue);
                Assert.Equal(3, raised[0].NewValue);
            }
        }

        public class ToScreen : ScopedTestBase
        {
            [Fact]
            public void Converts_Rect_When_Attached_To_Rooted_Tree()
            {
                var border = new Border();
                var root = new TestRoot(border);
                var peer = CreatePeer(border);

                Assert.Equal(new Rect(10, 20, 30, 40), peer.ToScreen(new Rect(10, 20, 30, 40)));
            }

            [Fact]
            public void Returns_Null_When_Detached()
            {
                var border = new Border();
                var root = new TestRoot(border);
                var peer = CreatePeer(border);

                root.Child = null;

                Assert.Null(peer.ToScreen(new Rect(10, 20, 30, 40)));
            }
        }

        public class ShowContextMenu : ScopedTestBase
        {
            [Fact]
            public void Opens_ContextMenu()
            {
                using var app = Start();

                var menu = new ContextMenu();
                var target = new Border { ContextMenu = menu };
                var window = new Window { Content = target };
                window.Show();

                Assert.True(CreatePeer(target).ShowContextMenu());
                Assert.True(menu.IsOpen);
            }

            [Fact]
            public void Opens_ContextFlyout()
            {
                using var app = Start();

                var flyout = new MenuFlyout();
                var target = new Border { ContextFlyout = flyout };
                var window = new Window { Content = target };
                window.Show();

                Assert.True(CreatePeer(target).ShowContextMenu());
                Assert.True(flyout.IsOpen);
            }

            [Fact]
            public void Opens_ContextFlyout_Of_Ancestor()
            {
                using var app = Start();

                var flyout = new MenuFlyout();
                var target = new Border();
                var window = new Window { Content = new Panel { ContextFlyout = flyout, Children = { target } } };
                window.Show();

                Assert.True(CreatePeer(target).ShowContextMenu());
                Assert.True(flyout.IsOpen);
            }

            [Fact]
            public void Raises_ContextRequested()
            {
                using var app = Start();

                var target = new Border();
                var window = new Window { Content = target };
                window.Show();
                var peer = CreatePeer(target);

                Assert.False(peer.ShowContextMenu());

                target.ContextRequested += (_, e) => e.Handled = true;

                Assert.True(peer.ShowContextMenu());
            }

            private static IDisposable Start()
                => UnitTestApplication.Start(TestServices.StyledWindow.With(
                    keyboardDevice: () => new KeyboardDevice(),
                    windowingPlatform: new MockWindowingPlatform(null, x => MockWindowingPlatform.CreatePopupMock(x).Object)));
        }

        public class HasContextMenu : ScopedTestBase
        {
            [Fact]
            public void False_Without_ContextRequested_Handler()
            {
                var target = new Border();
                var parent = new Panel { Children = { target } };

                Assert.False(GetHasContextMenu(target));
                Assert.False(GetHasContextMenu(parent));
            }

            [Fact]
            public void True_With_ContextMenu()
            {
                var target = new Border { ContextMenu = new ContextMenu() };

                Assert.True(GetHasContextMenu(target));
            }

            [Fact]
            public void True_With_ContextFlyout()
            {
                var target = new Border { ContextFlyout = new MenuFlyout() };

                Assert.True(GetHasContextMenu(target));
            }

            [Fact]
            public void True_With_ContextRequested_Handler()
            {
                var target = new Border();
                target.ContextRequested += (_, _) => { };

                Assert.True(GetHasContextMenu(target));
            }

            [Fact]
            public void True_With_ContextRequested_Handler_On_Ancestor()
            {
                var target = new Border();
                var parent = new Panel { Children = { target } };
                parent.ContextRequested += (_, _) => { };

                Assert.True(GetHasContextMenu(target));
            }

            private static bool GetHasContextMenu(Control control)
                => ((ControlAutomationPeer)CreatePeer(control)).HasContextMenu;
        }

        private static AutomationPeer CreatePeer(Control control)
        {
            return ControlAutomationPeer.CreatePeerForElement(control);
        }

        /// <summary>
        /// Tests <see cref="AndroidAccessRoleHelper.GetClassName"/>, which maps automation peers
        /// to the Android widget class names TalkBack uses to announce roles.
        /// </summary>
        public class AndroidRoles : ScopedTestBase
        {
            [Theory]
            [InlineData(typeof(Button), "android.widget.Button")]
            [InlineData(typeof(ToggleButton), "android.widget.ToggleButton")]
            [InlineData(typeof(ToggleSwitch), "android.widget.Switch")]
            [InlineData(typeof(ToggleSplitButton), "android.widget.ToggleButton")]
            [InlineData(typeof(CheckBox), "android.widget.CheckBox")]
            [InlineData(typeof(RadioButton), "android.widget.RadioButton")]
            [InlineData(typeof(TextBox), "android.widget.EditText")]
            [InlineData(typeof(MaskedTextBox), "android.widget.EditText")]
            [InlineData(typeof(TextBlock), "android.widget.TextView")]
            [InlineData(typeof(Label), "android.widget.TextView")]
            [InlineData(typeof(NumericUpDown), "android.widget.NumberPicker")]
            [InlineData(typeof(Calendar), "android.widget.DatePicker")]
            [InlineData(typeof(CalendarDatePicker), "android.widget.DatePicker")]
            [InlineData(typeof(DatePicker), "android.widget.DatePicker")]
            [InlineData(typeof(TimePicker), "android.widget.TimePicker")]
            public void GetClassName_Returns_Android_Widget_Class(Type controlType, string expectedRole)
            {
                var control = (Control)Activator.CreateInstance(controlType)!;
                var peer = CreatePeer(control);

                var role = AndroidAccessRoleHelper.GetClassName(peer);

                Assert.Equal(expectedRole, role);
            }

            [Theory]
            [InlineData(typeof(Border), AutomationControlType.Button, "android.widget.Button")]
            [InlineData(typeof(ToggleButton), AutomationControlType.RadioButton, "android.widget.RadioButton")]
            public void ControlTypeOverride_Determines_Role(Type controlType, AutomationControlType controlTypeOverride, string expectedRole)
            {
                var control = (Control)Activator.CreateInstance(controlType)!;
                AutomationProperties.SetControlTypeOverride(control, controlTypeOverride);
                var peer = CreatePeer(control);

                var role = AndroidAccessRoleHelper.GetClassName(peer);

                Assert.Equal(expectedRole, role);
            }

            [Fact]
            public void ClassNameOverride_Takes_Precedence_Over_Role()
            {
                var control = new Button();
                AutomationProperties.SetClassNameOverride(control, "com.example.CustomButton");
                var peer = CreatePeer(control);

                var role = AndroidAccessRoleHelper.GetClassName(peer);

                Assert.Equal("com.example.CustomButton", role);
            }

            [Fact]
            public void Unmapped_Control_Type_Uses_Peer_Class_Name()
            {
                var peer = CreatePeer(new Border());

                var role = AndroidAccessRoleHelper.GetClassName(peer);

                Assert.Equal("Border", role);
            }
        }
    }
}
