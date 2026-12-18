using System;
using System.Collections.Generic;
using Avalonia.Controls.Platform;
using Avalonia.Media;

namespace Avalonia.Controls;

/// <summary>
/// Reserves space for and positions the native macOS window buttons (close, minimize, and zoom) inside a custom title bar.
/// </summary>
/// <remarks>
/// <para>
/// During layout, this control measures to the size of the native window button group on macOS while the buttons can be
/// placed in the client area, or <c>(0, 0)</c> otherwise (including on other platforms). If the arranged bounds are
/// larger than the button group, the buttons are centered within the control.
/// </para>
/// <para>
/// Because the buttons are native views, they do not follow the control's clipping, opacity, or render transforms.
/// They follow the control's position in the window, even when the content's flow direction differs from the native
/// title bar's direction.
/// </para>
/// <para>
/// If a window contains several visible <see cref="MacOSTrafficLightsHost"/> controls, the first attached one is used.
/// Hiding or removing the active host restores the system layout.
/// </para>
/// </remarks>
public class MacOSTrafficLightsHost : Control
{
    private static readonly AttachedProperty<WindowTrafficLightsLayout?> LayoutProperty =
        AvaloniaProperty.RegisterAttached<MacOSTrafficLightsHost, Window, WindowTrafficLightsLayout?>("Layout");

    private WindowTrafficLightsLayout? _layout;

    /// <summary>
    /// Gets the size of the native macOS window button group in device-independent pixels.
    /// </summary>
    /// <param name="window">The window that contains the buttons.</param>
    /// <returns>
    /// The size of the button group, or a zero <see cref="Size"/> when not on macOS or while the buttons cannot be
    /// placed in the client area.
    /// </returns>
    /// <remarks>
    /// The size is zero on other platforms, when the client area is not extended, when the window is not fully
    /// decorated, and while the window is in native full-screen mode.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
    public static Size GetTrafficLightsSize(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return window.GetValue(LayoutProperty)?.TrafficLightsSize ?? default;
    }

    internal static void Attach(Window window, IMacOSOptionsTopLevelImpl impl) =>
        window.SetValue(LayoutProperty, new WindowTrafficLightsLayout(window, impl));

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => _layout?.TrafficLightsSize ?? default;

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        _layout = TopLevel.GetTopLevel(this) is Window window ? window.GetValue(LayoutProperty) : null;
        _layout?.AddHost(this);
        InvalidateMeasure();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _layout?.RemoveHost(this);
        _layout = null;
        InvalidateMeasure();

        base.OnDetachedFromVisualTree(e);
    }

    private sealed class WindowTrafficLightsLayout
    {
        private readonly Window _window;
        private readonly IMacOSOptionsTopLevelImpl _impl;
        private readonly List<MacOSTrafficLightsHost> _hosts = new();
        private Size _trafficLightsSize;
        private Point? _position;

        public WindowTrafficLightsLayout(Window window, IMacOSOptionsTopLevelImpl impl)
        {
            _window = window;
            _impl = impl;
            _trafficLightsSize = impl.TrafficLightsSize;
            impl.TrafficLightsSizeChanged += OnTrafficLightsSizeChanged;
            window.Closed += OnWindowClosed;
        }

        public Size TrafficLightsSize => _trafficLightsSize;

        public void AddHost(MacOSTrafficLightsHost host)
        {
            if (_hosts.Contains(host))
                return;

            _hosts.Add(host);

            if (_hosts.Count == 1)
                _window.LayoutUpdated += OnWindowLayoutUpdated;

            Update();
        }

        public void RemoveHost(MacOSTrafficLightsHost host)
        {
            if (!_hosts.Remove(host))
                return;

            if (_hosts.Count == 0)
                _window.LayoutUpdated -= OnWindowLayoutUpdated;

            Update();
        }

        private void OnTrafficLightsSizeChanged(Size size)
        {
            if (_trafficLightsSize == size)
                return;

            _trafficLightsSize = size;

            foreach (var host in _hosts)
                host.InvalidateMeasure();

            Update();
        }

        private void OnWindowLayoutUpdated(object? sender, EventArgs e) => Update();

        private void Update()
        {
            var position = CalculatePosition();
            if (position == _position)
                return;

            _position = position;
            _impl.SetTrafficLightsPosition(position);
        }

        private Point? CalculatePosition()
        {
            var size = _trafficLightsSize;
            if (size.Width <= 0 || size.Height <= 0)
                return null;

            foreach (var host in _hosts)
            {
                if (!TryGetHostBounds(host, out var bounds))
                    continue;

                // Host bounds are physical, but the native position is measured from the title bar's leading edge.
                var leading = _impl.TitlebarFlowDirection == FlowDirection.RightToLeft
                    ? _window.Bounds.Width - bounds.Right
                    : bounds.X;

                // Buttons keep their native size, so a host smaller than the group aligns them to its top-leading corner.
                return new Point(
                    leading + Math.Max(0, (bounds.Width - size.Width) / 2),
                    bounds.Y + Math.Max(0, (bounds.Height - size.Height) / 2));
            }

            return null;
        }

        private bool TryGetHostBounds(MacOSTrafficLightsHost host, out Rect bounds)
        {
            if (!host.IsEffectivelyVisible || !host.IsArrangeValid || host.TransformToVisual(_window) is not { } transform)
            {
                bounds = default;
                return false;
            }

            bounds = new Rect(host.Bounds.Size).TransformToAABB(transform);
            return true;
        }

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            // The native window is gone, so the hosts are released without restoring the system layout.
            foreach (var host in _hosts)
                host._layout = null;

            _hosts.Clear();
            _trafficLightsSize = default;
            _window.LayoutUpdated -= OnWindowLayoutUpdated;
            _window.Closed -= OnWindowClosed;
            _window.ClearValue(LayoutProperty);
            _impl.TrafficLightsSizeChanged -= OnTrafficLightsSizeChanged;
        }
    }
}
