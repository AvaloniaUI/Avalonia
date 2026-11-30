using System;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Input;

namespace Sandbox
{
    // Repro: on X11, BeginResizeDrag and BeginMoveDrag anchor the drag at the pointer's position when
    // the app handles the press, not where the press happened. If the pointer moves before the press
    // is handled, the window lags the pointer by that distance for the rest of the drag.
    //
    // The press handler stalls to make the delay easy to hit by hand. Without the stall it still
    // happens, but only when the press is handled late, e.g. on a busy UI thread or with synthesized
    // input.
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
        }

        private void MoveHandle_PointerPressed(object? sender, PointerPressedEventArgs e)
            => Begin(e, () => BeginMoveDrag(e));

        private void ResizeGrip_PointerPressed(object? sender, PointerPressedEventArgs e)
            => Begin(e, () => BeginResizeDrag(WindowEdge.East, e));

        private void Begin(PointerPressedEventArgs e, Action begin)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                return;

            // Stands in for a press that's handled late. The pointer keeps moving meanwhile.
            if (Stall.IsChecked == true)
                Thread.Sleep(300);

            begin();
        }
    }
}
