using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ControlCatalog.Pages
{
    public partial class WindowCustomizationsPage : ContentPage
    {
        public WindowCustomizationsPage()
        {
            InitializeComponent();
        }

        private void ShowBackdropGeometry(object? sender, RoutedEventArgs e)
        {
            if (TopLevel.GetTopLevel(this) is Window owner)
                new BackdropGeometryWindow().Show(owner);
        }
    }
}
