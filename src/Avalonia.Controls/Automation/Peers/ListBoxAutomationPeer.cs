using Avalonia.Automation.Provider;
using Avalonia.Controls;

namespace Avalonia.Automation.Peers;

public class ListBoxAutomationPeer(ListBox owner) : SelectingItemsControlAutomationPeer(owner)
{
    private IScrollProvider? _scroller;
    private bool _isScrollerValid;

    public new ListBox Owner => (ListBox)base.Owner;

    protected override IScrollProvider? Scroller
    {
        get
        {
            if (!_isScrollerValid)
            {
                _scroller = Owner.Scroll is Control scrollable ?
                    GetOrCreate(scrollable).GetProvider<IScrollProvider>() :
                    null;
                _isScrollerValid = true;
            }

            return _scroller;
        }
    }

    protected override void OwnerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        base.OwnerPropertyChanged(sender, e);

        if (e.Property == ListBox.ScrollProperty)
        {
            _isScrollerValid = false;
            _scroller = null;
        }
    }
}
