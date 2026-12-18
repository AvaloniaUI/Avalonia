namespace Avalonia.Controls.Platform;

internal interface IWin32BackdropImpl
{
    void SetBackdropGeometry(Thickness inset, double? cornerRadius);
}
