using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace ControlCatalog;

public partial class BackdropGeometryWindow : Window
{
    public BackdropGeometryWindow() => InitializeComponent();

    private void ChangeWindowRadius(object? sender, RoutedEventArgs e)
    {
        var radius = WindowBorder.CornerRadius.TopLeft == 14 ? 4d : 14d;
        WindowBorder.CornerRadius = new CornerRadius(radius);
        Win32Properties.SetBackdropCornerRadius(this, radius);
    }

    private void ChangePopupRadius(object? sender, RoutedEventArgs e)
    {
        if (GetTopLevel(PopupBorder) is PopupRoot root)
        {
            var radius = PopupBorder.CornerRadius.TopLeft == 6 ? 0d : 6d;
            PopupBorder.CornerRadius = new CornerRadius(radius);
            Win32Properties.SetBackdropCornerRadius(root, radius);
        }
    }

    private void TogglePopupBackdropInset(object? sender, RoutedEventArgs e)
    {
        if (GetTopLevel(PopupBorder) is not PopupRoot root)
            return;

        var emptyBackdropInset = new Thickness(200);
        if (Win32Properties.GetBackdropInset(root) == emptyBackdropInset)
            root.ClearValue(Win32Properties.BackdropInsetProperty);
        else
            Win32Properties.SetBackdropInset(root, emptyBackdropInset);
    }

    private void TogglePopup(object? sender, RoutedEventArgs e)
    {
        SamplePopup.IsOpen = !SamplePopup.IsOpen;
        if (SamplePopup.IsOpen && GetTopLevel(PopupBorder) is PopupRoot root)
        {
            Win32Properties.SetBackdropCornerRadius(root, PopupBorder.CornerRadius.TopLeft);
            root.TransparencyLevelHint = TransparencyLevelHint;
        }
    }

    private void ToggleMaterial(object? sender, RoutedEventArgs e)
    {
        var level = TransparencyLevelHint[0] == WindowTransparencyLevel.Mica
            ? WindowTransparencyLevel.AcrylicBlur
            : WindowTransparencyLevel.Mica;
        TransparencyLevelHint = [level, WindowTransparencyLevel.Transparent];
        if (GetTopLevel(PopupBorder) is PopupRoot root)
            root.TransparencyLevelHint = TransparencyLevelHint;
    }

    private void CloseSample(object? sender, RoutedEventArgs e) => Close();
}
