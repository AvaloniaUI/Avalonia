using System;
using System.Linq;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.FreeDesktop.AtSpi;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.Automation.AtSpi;

public class AtSpiPopupWindowTests : ScopedTestBase
{
    [Fact]
    public void IsSelectionContainerPopup_Is_True_For_ComboBox_DropDown()
    {
        using var app = CreateServices();

        var comboBox = new ComboBox
        {
            Template = CreateComboBoxTemplate(),
            ItemsSource = new[] { "a", "b" }
        };
        ShowWindow(comboBox);

        comboBox.IsDropDownOpen = true;

        Assert.True(AtSpiServer.IsSelectionContainerPopup(GetPopupRootPeer(comboBox)));
    }

    [Fact]
    public void IsSelectionContainerPopup_Is_False_For_Popup_Outside_A_Selection_Container()
    {
        using var app = CreateServices();

        var popup = new Popup { Child = new Button() };
        ShowWindow(new StackPanel { Children = { popup } });

        popup.Open();

        Assert.False(AtSpiServer.IsSelectionContainerPopup(GetPeer(Assert.IsType<PopupRoot>(popup.Host))));
    }

    [Fact]
    public void IsSelectionContainerPopup_Is_False_For_Popup_Inside_A_Selection_Item()
    {
        using var app = CreateServices();

        // The outer ComboBox presents the inner one as its item, and doesn't look inside it.
        var popup = new Popup
        {
            Child = new Button()
        };
        var item = new ComboBoxItem
        {
            Template = new FuncControlTemplate<ComboBoxItem>((_, _) => new StackPanel { Children = { popup } })
        };
        var comboBox = new ComboBox
        {
            Template = CreateComboBoxTemplate(),
            Items = { item }
        };
        ShowWindow(comboBox);

        comboBox.IsDropDownOpen = true;
        item.ApplyTemplate();
        popup.Open();

        Assert.True(AtSpiServer.IsSelectionContainerPopup(GetPopupRootPeer(comboBox)));
        Assert.False(AtSpiServer.IsSelectionContainerPopup(GetPeer(Assert.IsType<PopupRoot>(popup.Host))));
    }

    [Fact]
    public void IsSelectionContainerPopup_Is_False_For_Window()
    {
        using var app = CreateServices();

        Assert.False(AtSpiServer.IsSelectionContainerPopup(GetPeer(ShowWindow(new Button()))));
    }

    private static AutomationPeer GetPopupRootPeer(ComboBox comboBox)
    {
        var popup = Assert.IsType<Popup>(comboBox.GetTemplateDescendants().Single(x => x.Name == "PART_Popup"));
        return GetPeer(Assert.IsType<PopupRoot>(popup.Host));
    }

    private static FuncControlTemplate CreateComboBoxTemplate()
    {
        return new FuncControlTemplate<ComboBox>((parent, scope) => new Panel
        {
            Children =
            {
                new Popup
                {
                    Name = "PART_Popup",
                    [!!Popup.IsOpenProperty] = parent[!!ComboBox.IsDropDownOpenProperty],
                    Child = new ItemsPresenter { Name = "PART_ItemsPresenter" }.RegisterInNameScope(scope)
                }.RegisterInNameScope(scope)
            }
        });
    }

    private static IDisposable CreateServices()
        => UnitTestApplication.Start(TestServices.StyledWindow.With(
            windowingPlatform: new MockWindowingPlatform(() =>
            {
                var mock = MockWindowingPlatform.CreateWindowMock();
                mock.Setup(x => x.CreatePopup()).Returns(() => CreatePopupImpl(mock.Object));
                return mock.Object;
            })));

    private static IPopupImpl CreatePopupImpl(IWindowBaseImpl parent)
    {
        var mock = MockWindowingPlatform.CreatePopupMock(parent);
        mock.Setup(x => x.CreatePopup()).Returns(() => CreatePopupImpl(mock.Object));
        return mock.Object;
    }

    private static Window ShowWindow(Control content)
    {
        var window = new Window { Content = content };
        window.Show();
        return window;
    }

    private static AutomationPeer GetPeer(Control control)
        => ControlAutomationPeer.CreatePeerForElement(control);
}
