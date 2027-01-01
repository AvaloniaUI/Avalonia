using Avalonia;
using Avalonia.Controls;

namespace ControlCatalog
{
    public partial class TrafficLightsPlaceholderWindow : Window
    {
        public TrafficLightsPlaceholderWindow()
        {
            InitializeComponent();

            foreach (var slider in new[] { PlaceholderWidth, PlaceholderHeight, HorizontalOffset, VerticalOffset })
                slider.ValueChanged += (_, _) => UpdatePlaceholder();

            CustomSize.IsCheckedChanged += (_, _) => UpdatePlaceholder();
            LayoutUpdated += (_, _) =>
                TrafficLightsSizeText.Text = $"Traffic lights size: {MacOSTrafficLightsHost.GetTrafficLightsSize(this)}";

            UpdatePlaceholder();
        }

        private void UpdatePlaceholder()
        {
            var isCustomSize = CustomSize.IsChecked == true;
            TrafficLightsHost.Width = isCustomSize ? PlaceholderWidth.Value : double.NaN;
            TrafficLightsHost.Height = isCustomSize ? PlaceholderHeight.Value : double.NaN;
            HostHighlight.Margin = new Thickness(HorizontalOffset.Value, VerticalOffset.Value, 0, 0);
        }
    }
}
