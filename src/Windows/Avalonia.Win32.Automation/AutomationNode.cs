using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Automation.Peers;
using Avalonia.Threading;
using Avalonia.Win32.Automation.Interop;
using AAP = Avalonia.Automation.Provider;
using UIA = Avalonia.Win32.Automation.Interop;

namespace Avalonia.Win32.Automation
{
    [GeneratedComClass]
    internal partial class AutomationNode :
        IRawElementProviderSimple,
        IRawElementProviderSimple2,
        IRawElementProviderFragment,
        IInvokeProvider
    {
        private static Dictionary<AutomationProperty, UiaPropertyId> s_propertyMap = new()
        {
            { AutomationElementIdentifiers.AutomationIdProperty, UiaPropertyId.AutomationId },
            { AutomationElementIdentifiers.ClassNameProperty, UiaPropertyId.ClassName },
            { AutomationElementIdentifiers.NameProperty, UiaPropertyId.Name },
            { AutomationElementIdentifiers.HelpTextProperty, UiaPropertyId.HelpText },
            { AutomationElementIdentifiers.LandmarkTypeProperty, UiaPropertyId.LandmarkType },
            { AutomationElementIdentifiers.HeadingLevelProperty, UiaPropertyId.HeadingLevel },
            { AutomationElementIdentifiers.ItemStatusProperty, UiaPropertyId.ItemStatus },
            { AutomationElementIdentifiers.IsPasswordProperty, UiaPropertyId.IsPassword },
            { AutomationElementIdentifiers.PositionInSetProperty, UiaPropertyId.PositionInSet },
            { AutomationElementIdentifiers.SizeOfSetProperty, UiaPropertyId.SizeOfSet },
            { ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, UiaPropertyId.ExpandCollapseExpandCollapseState },
            { RangeValuePatternIdentifiers.IsReadOnlyProperty, UiaPropertyId.RangeValueIsReadOnly},
            { RangeValuePatternIdentifiers.MaximumProperty, UiaPropertyId.RangeValueMaximum },
            { RangeValuePatternIdentifiers.MinimumProperty, UiaPropertyId.RangeValueMinimum },
            { RangeValuePatternIdentifiers.ValueProperty, UiaPropertyId.RangeValueValue },
            { ScrollPatternIdentifiers.HorizontallyScrollableProperty, UiaPropertyId.ScrollHorizontallyScrollable },
            { ScrollPatternIdentifiers.HorizontalScrollPercentProperty, UiaPropertyId.ScrollHorizontalScrollPercent },
            { ScrollPatternIdentifiers.HorizontalViewSizeProperty, UiaPropertyId.ScrollHorizontalViewSize },
            { ScrollPatternIdentifiers.VerticallyScrollableProperty, UiaPropertyId.ScrollVerticallyScrollable },
            { ScrollPatternIdentifiers.VerticalScrollPercentProperty, UiaPropertyId.ScrollVerticalScrollPercent },
            { ScrollPatternIdentifiers.VerticalViewSizeProperty, UiaPropertyId.ScrollVerticalViewSize },
            { SelectionPatternIdentifiers.CanSelectMultipleProperty, UiaPropertyId.SelectionCanSelectMultiple },
            { SelectionPatternIdentifiers.IsSelectionRequiredProperty, UiaPropertyId.SelectionIsSelectionRequired },
            { SelectionPatternIdentifiers.SelectionProperty, UiaPropertyId.SelectionSelection },
            { SelectionItemPatternIdentifiers.IsSelectedProperty, UiaPropertyId.SelectionItemIsSelected },
            { SelectionItemPatternIdentifiers.SelectionContainerProperty, UiaPropertyId.SelectionItemSelectionContainer },
            { TogglePatternIdentifiers.ToggleStateProperty, UiaPropertyId.ToggleToggleState },
        };

        private static ConditionalWeakTable<AutomationPeer, AutomationNode> s_nodes = new();

        // A UIA client can keep a provider alive long after its control leaves the tree.
        // The control owns the peer, not the native provider.
        private readonly WeakReference<AutomationPeer> _peer;
        private readonly int[] _runtimeId;
        private TextBoxTextProvider? _textBoxTextProvider;
        private bool _textSelectionChangedPending;

        private static readonly int s_pid = GetProcessId();

        public AutomationNode(AutomationPeer peer)
        {
            _runtimeId = new int[] { 3, GetHashCode() };
            _peer = new WeakReference<AutomationPeer>(peer);
            s_nodes.Add(peer, this);
            peer.ChildrenChanged += OnPeerChildrenChanged;
            peer.PropertyChanged += OnPeerPropertyChanged;

            if (peer is TextBoxAutomationPeer textBoxPeer)
            {
                textBoxPeer.Owner.PropertyChanged += TextBoxPropertyChanged;
            }

            if (Peer.GetProvider<AAP.IEmbeddedRootProvider>() is { } embeddedRoot)
            if (peer.GetProvider<AAP.IEmbeddedRootProvider>() is { } embeddedRoot)
                embeddedRoot.FocusChanged += OnEmbeddedRootFocusChanged;
        }

        public AutomationPeer Peer => _peer.TryGetTarget(out var peer) ? peer :
            throw new COMException("Element not available.", UiaCoreTypesApi.UIA_E_ELEMENTNOTAVAILABLE);

        private void TextBoxPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == TextBox.AcceptsReturnProperty || e.Property == TextBox.AcceptsTabProperty)
            {
                var owner = (TextBox)sender!;
                var wasMultiline = e.Property == TextBox.AcceptsReturnProperty
                    ? e.GetOldValue<bool>() || owner.AcceptsTab
                    : owner.AcceptsReturn || e.GetOldValue<bool>();
                var isMultiline = owner.AcceptsReturn || owner.AcceptsTab;

                if (wasMultiline != isMultiline)
                {
                    if (Peer is TextBoxAutomationPeer textBoxPeer)
                    {
                        var oldHelpText = InvokeSync(() => textBoxPeer.GetHelpTextForMultiline(wasMultiline));
                        var newHelpText = InvokeSync(() => textBoxPeer.GetHelpTextForMultiline(isMultiline));
                        UiaCoreProviderApi.UiaRaiseAutomationPropertyChangedEvent(
                            this,
                            (int)UiaPropertyId.HelpText,
                            oldHelpText,
                            newHelpText);
                    }
                }
            }
            else if (e.Property == TextBox.TextProperty)
            {
                UiaCoreProviderApi.UiaRaiseAutomationEvent(this, (int)UiaEventId.Text_TextChanged);
            }
            else if ((e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty ||
                      e.Property == TextBox.CaretIndexProperty) && !_textSelectionChangedPending)
            {
                // Avalonia may update CaretIndex and both selection endpoints for one key press.
                // Coalesce those property notifications into the single event expected by UIA clients.
                _textSelectionChangedPending = true;
                Dispatcher.UIThread.Post(() =>
                {
                    _textSelectionChangedPending = false;
                    UiaCoreProviderApi.UiaRaiseAutomationEvent(this, (int)UiaEventId.Text_TextSelectionChanged);
                }, DispatcherPriority.Input);
            }
        }

        public virtual Rect GetBoundingRectangle()
        {
            return InvokeSync(() => Peer.ToScreen(Peer.GetBoundingRectangle()) ?? default);
        }

        public virtual IRawElementProviderFragmentRoot? GetFragmentRoot()
        {
            return InvokeSync(() => GetRoot());
        }

        public virtual IRawElementProviderSimple? GetHostRawElementProvider() => null;
        public virtual ProviderOptions GetProviderOptions() => ProviderOptions.ServerSideProvider;

        public virtual object? GetPatternProvider(int patternId)
        {
            AutomationNode? ThisIfPeerImplementsProvider<T>() => InvokeSync(() => Peer.GetProvider<T>()) is object ? this : null;

            return (UiaPatternId)patternId switch
            {
                UiaPatternId.ExpandCollapse => ThisIfPeerImplementsProvider<AAP.IExpandCollapseProvider>(),
                UiaPatternId.Invoke => ThisIfPeerImplementsProvider<AAP.IInvokeProvider>(),
                UiaPatternId.RangeValue => ThisIfPeerImplementsProvider<AAP.IRangeValueProvider>(),
                UiaPatternId.Scroll => ThisIfPeerImplementsProvider<AAP.IScrollProvider>(),
                UiaPatternId.ScrollItem => this,
                UiaPatternId.Selection => ThisIfPeerImplementsProvider<AAP.ISelectionProvider>(),
                UiaPatternId.SelectionItem => ThisIfPeerImplementsProvider<AAP.ISelectionItemProvider>(),
                UiaPatternId.Toggle => ThisIfPeerImplementsProvider<AAP.IToggleProvider>(),
                UiaPatternId.Value => ThisIfPeerImplementsProvider<AAP.IValueProvider>(),
                UiaPatternId.Text => InvokeSync(() => Peer is TextBoxAutomationPeer textBoxPeer
                    ? _textBoxTextProvider ??= new TextBoxTextProvider(this, textBoxPeer.Owner)
                    : null),
                _ => null,
            };
        }

        public virtual object? GetPropertyValue(int propertyId)
        {
            object? value = (UiaPropertyId)propertyId switch
            {
                UiaPropertyId.AcceleratorKey => InvokeSync(() => Peer.GetAcceleratorKey()),
                UiaPropertyId.AccessKey => InvokeSync(() => Peer.GetAccessKey()),
                UiaPropertyId.AutomationId => InvokeSync(() => Peer.GetAutomationId()),
                UiaPropertyId.ClassName => InvokeSync(() => Peer.GetClassName()),
                UiaPropertyId.ClickablePoint => GetBoundingRectangle() is var rect ?
                    new[] { rect.Center.X, rect.Center.Y } :
                    default,
                UiaPropertyId.ControlType => InvokeSync(() => ToUiaControlType(Peer.GetAutomationControlType())),
                UiaPropertyId.Culture => CultureInfo.CurrentCulture.LCID,
                UiaPropertyId.FrameworkId => "Avalonia",
                UiaPropertyId.HasKeyboardFocus => InvokeSync(() => Peer.HasKeyboardFocus()),
                UiaPropertyId.IsContentElement => InvokeSync(() => Peer.IsContentElement()),
                UiaPropertyId.LabeledBy => InvokeSync(() => GetOrCreate(Peer.GetLabeledBy())),
                UiaPropertyId.IsControlElement => InvokeSync(() => Peer.IsControlElement()),
                UiaPropertyId.IsEnabled => InvokeSync(() => Peer.IsEnabled()),
                UiaPropertyId.IsKeyboardFocusable => InvokeSync(() => Peer.IsKeyboardFocusable()),
                UiaPropertyId.IsOffscreen => InvokeSync(() => Peer.IsOffscreen()),
                UiaPropertyId.IsPassword => InvokeSync(() => Peer.IsPassword()),
                UiaPropertyId.ItemType => InvokeSync(() => Peer.GetItemType()),
                UiaPropertyId.ItemStatus => InvokeSync(() => Peer.GetItemStatus()),
                UiaPropertyId.LocalizedControlType => InvokeSync(() => Peer.GetLocalizedControlType()),
                UiaPropertyId.Name => InvokeSync(() => Peer.GetName()),
                UiaPropertyId.IsTextPatternAvailable => Peer is TextBoxAutomationPeer,
                UiaPropertyId.IsValuePatternAvailable => Peer.GetProvider<AAP.IValueProvider>() is not null,
                UiaPropertyId.HelpText => InvokeSync(() => Peer.GetHelpText()),
                UiaPropertyId.LandmarkType => InvokeSync(() => ToUiaLandmarkType(Peer.GetLandmarkType())),
                UiaPropertyId.LocalizedLandmarkType => InvokeSync(() => ToUiaLocalizedLandmarkType(Peer.GetLandmarkType())),
                UiaPropertyId.HeadingLevel => InvokeSync(() => ToUiaHeadingLevel(Peer.GetHeadingLevel())),
                UiaPropertyId.LiveSetting => InvokeSync(() => ToUiaLiveSetting(Peer.GetLiveSetting())),
                UiaPropertyId.PositionInSet => InvokeSync(() => ToUiaPositionOrSizeOfSet(Peer.GetPositionInSet())),
                UiaPropertyId.SizeOfSet => InvokeSync(() => ToUiaPositionOrSizeOfSet(Peer.GetSizeOfSet())),
                UiaPropertyId.ProcessId => s_pid,
                UiaPropertyId.RuntimeId => _runtimeId,
                _ => null,
            };

            if (value?.GetType().IsEnum == true)
            {
                return Convert.ToInt32(value!);
            }

            return value;
        }

        public int[] GetRuntimeId() => _runtimeId;

        public virtual IRawElementProviderFragment? Navigate(NavigateDirection direction)
        {
            AutomationNode? GetSibling(int direction)
            {
                var children = Peer.GetParent()?.GetChildren();

                for (var i = 0; i < (children?.Count ?? 0); ++i)
                {
                    if (ReferenceEquals(children![i], Peer))
                    {
                        var j = i + direction;
                        if (j >= 0 && j < children.Count)
                            return GetOrCreate(children[j]);
                    }
                }

                return null;
            }

            return InvokeSync(() =>
            {
                return direction switch
                {
                    NavigateDirection.Parent => GetOrCreate(Peer.GetParent()),
                    NavigateDirection.NextSibling => GetSibling(1),
                    NavigateDirection.PreviousSibling => GetSibling(-1),
                    NavigateDirection.FirstChild => GetOrCreate(Peer.GetChildren().FirstOrDefault()),
                    NavigateDirection.LastChild => GetOrCreate(Peer.GetChildren().LastOrDefault()),
                    _ => null,
                };
            });
        }

        public void SetFocus() => InvokeSync(() => Peer.SetFocus());

        [return: NotNullIfNotNull(nameof(peer))]
        public static AutomationNode? GetOrCreate(AutomationPeer? peer)
        {
            return peer is null ? null : s_nodes.GetValue(peer, Create);
        }

        public static void Release(AutomationPeer peer) => s_nodes.Remove(peer);

        IRawElementProviderSimple[]? IRawElementProviderFragment.GetEmbeddedFragmentRoots() => null;
        void IRawElementProviderSimple2.ShowContextMenu() => InvokeSync(() => Peer.ShowContextMenu());

        void IInvokeProvider.Invoke()
        {
            var (provider, isEnabled) = InvokeSync(() => (Peer.GetProvider<AAP.IInvokeProvider>(), Peer.IsEnabled()));

            if (provider is null)
                throw new NotSupportedException();

            if (!isEnabled)
                throw new COMException("Element not enabled.", UiaCoreProviderApi.UIA_E_ELEMENTNOTENABLED);

            // https://learn.microsoft.com/en-us/windows/win32/api/uiautomationcore/nf-uiautomationcore-iinvokeprovider-invoke
            // The IInvokeProvider.Invoke documentation states:
            //   IInvokeProvider::Invoke is an asynchronous call and must return immediately without blocking.
            //   This is particularly critical for controls that, directly or indirectly, launch a modal dialog when invoked.
            //   Any Microsoft UI Automation client that instigated the event will remain blocked until the modal dialog is closed.
            Dispatcher.UIThread.Post(
                () =>
                {
                    try
                    {
                        provider.Invoke();
                    }
                    catch (ElementNotEnabledException)
                    {
                    }
                },
                DispatcherPriority.Input);
        }

        protected void InvokeSync(Action action)
        {
            if (Dispatcher.UIThread.CheckAccess())
                action();
            else
                Dispatcher.UIThread.InvokeAsync(action).Wait();
        }

        protected T InvokeSync<T>(Func<T> func)
        {
            if (Dispatcher.UIThread.CheckAccess())
                return func();
            else
                return Dispatcher.UIThread.InvokeAsync(func).Result;
        }

        protected void InvokeSync<TInterface>(Action<TInterface> action)
        {
            if (InvokeSync(() => Peer.GetProvider<TInterface>()) is TInterface i)
            {
                try
                {
                    InvokeSync(() => action(i));
                }
                catch (ElementNotEnabledException e)
                {
                    throw new COMException(e.Message, UiaCoreProviderApi.UIA_E_ELEMENTNOTENABLED);
                }
            }
            else
            {
                throw new NotSupportedException();
            }
        }

        protected TResult InvokeSync<TInterface, TResult>(Func<TInterface, TResult> func)
        {
            if (InvokeSync(() => Peer.GetProvider<TInterface>()) is TInterface i)
            {
                try
                {
                    return InvokeSync(() => func(i));
                }
                catch (ElementNotEnabledException e)
                {
                    throw new COMException(e.Message, UiaCoreProviderApi.UIA_E_ELEMENTNOTENABLED);
                }
            }

            throw new NotSupportedException();
        }

        protected void RaiseChildrenChanged()
        {
            UiaCoreProviderApi.UiaRaiseStructureChangedEvent(
                this,
                StructureChangeType.ChildrenInvalidated,
                null,
                0);
        }

        protected void RaiseFocusChanged(AutomationNode? focused)
        {
            UiaCoreProviderApi.UiaRaiseAutomationEvent(
                focused,
                (int)UiaEventId.AutomationFocusChanged);
        }

        protected void RaiseLiveRegionChanged()
        {
            UiaCoreProviderApi.UiaRaiseAutomationEvent(
                this,
                (int)UiaEventId.LiveRegionChanged);
        }

        private RootAutomationNode? GetRoot()
        {
            Dispatcher.UIThread.VerifyAccess();
            return GetOrCreate(Peer.GetAutomationRoot()) as RootAutomationNode;
        }

        private void OnPeerChildrenChanged(object? sender, EventArgs e)
        {
            RaiseChildrenChanged();
        }

        private void OnPeerPropertyChanged(object? sender, AutomationPropertyChangedEventArgs e)
        {
            if (s_propertyMap.TryGetValue(e.Property, out var id))
            {
                UiaCoreProviderApi.UiaRaiseAutomationPropertyChangedEvent(
                    this,
                    (int)id,
                    ToUiaPropertyValue(id, e.OldValue),
                    ToUiaPropertyValue(id, e.NewValue));
            }

            if (id == UiaPropertyId.Name && Peer.GetLiveSetting() != AutomationLiveSetting.Off)
            {
                RaiseLiveRegionChanged();
            }
        }

        private void OnEmbeddedRootFocusChanged(object? sender, EventArgs e)
        {
            if (Peer.GetProvider<AAP.IEmbeddedRootProvider>() is { } embeddedRoot)
                RaiseFocusChanged(GetOrCreate(embeddedRoot.GetFocus()));
        }

        private static AutomationNode Create(AutomationPeer peer)
        {
            if (peer is InteropAutomationPeer interop)
                return new InteropAutomationNode(interop);
            else if (peer.GetProvider<AAP.IRootProvider>() is not null)
                return new RootAutomationNode(peer);
            else 
                return new AutomationNode(peer);
        }

        private static UiaControlTypeId ToUiaControlType(AutomationControlType role)
        {
            return role switch
            {
                AutomationControlType.None => UiaControlTypeId.Group,
                AutomationControlType.Button => UiaControlTypeId.Button,
                AutomationControlType.Calendar => UiaControlTypeId.Calendar,
                AutomationControlType.CheckBox => UiaControlTypeId.CheckBox,
                AutomationControlType.ComboBox => UiaControlTypeId.ComboBox,
                AutomationControlType.ComboBoxItem => UiaControlTypeId.ListItem,
                AutomationControlType.Edit => UiaControlTypeId.Edit,
                AutomationControlType.Hyperlink => UiaControlTypeId.Hyperlink,
                AutomationControlType.Image => UiaControlTypeId.Image,
                AutomationControlType.ListItem => UiaControlTypeId.ListItem,
                AutomationControlType.List => UiaControlTypeId.List,
                AutomationControlType.Menu => UiaControlTypeId.Menu,
                AutomationControlType.MenuBar => UiaControlTypeId.MenuBar,
                AutomationControlType.MenuItem => UiaControlTypeId.MenuItem,
                AutomationControlType.ProgressBar => UiaControlTypeId.ProgressBar,
                AutomationControlType.RadioButton => UiaControlTypeId.RadioButton,
                AutomationControlType.ScrollBar => UiaControlTypeId.ScrollBar,
                AutomationControlType.Slider => UiaControlTypeId.Slider,
                AutomationControlType.Spinner => UiaControlTypeId.Spinner,
                AutomationControlType.StatusBar => UiaControlTypeId.StatusBar,
                AutomationControlType.Tab => UiaControlTypeId.Tab,
                AutomationControlType.TabItem => UiaControlTypeId.TabItem,
                AutomationControlType.Text => UiaControlTypeId.Text,
                AutomationControlType.ToolBar => UiaControlTypeId.ToolBar,
                AutomationControlType.ToolTip => UiaControlTypeId.ToolTip,
                AutomationControlType.Tree => UiaControlTypeId.Tree,
                AutomationControlType.TreeItem => UiaControlTypeId.TreeItem,
                AutomationControlType.Custom => UiaControlTypeId.Custom,
                AutomationControlType.Group => UiaControlTypeId.Group,
                AutomationControlType.Thumb => UiaControlTypeId.Thumb,
                AutomationControlType.DataGrid => UiaControlTypeId.DataGrid,
                AutomationControlType.DataItem => UiaControlTypeId.DataItem,
                AutomationControlType.Document => UiaControlTypeId.Document,
                AutomationControlType.SplitButton => UiaControlTypeId.SplitButton,
                AutomationControlType.Window => UiaControlTypeId.Window,
                AutomationControlType.Pane => UiaControlTypeId.Pane,
                AutomationControlType.Header => UiaControlTypeId.Header,
                AutomationControlType.HeaderItem => UiaControlTypeId.HeaderItem,
                AutomationControlType.Table => UiaControlTypeId.Table,
                AutomationControlType.TitleBar => UiaControlTypeId.TitleBar,
                AutomationControlType.Separator => UiaControlTypeId.Separator,
                AutomationControlType.Expander => UiaControlTypeId.Group,
                AutomationControlType.ScrollViewer => UiaControlTypeId.Pane,
                _ => UiaControlTypeId.Custom,
            };
        }

        private static UiaLandmarkType? ToUiaLandmarkType(AutomationLandmarkType? landmarkType)
        {
            return landmarkType switch
            {
                AutomationLandmarkType.Banner or
                AutomationLandmarkType.Complementary or
                AutomationLandmarkType.ContentInfo or
                AutomationLandmarkType.Region => UiaLandmarkType.Custom,
                AutomationLandmarkType.Form => UiaLandmarkType.Form,
                AutomationLandmarkType.Main => UiaLandmarkType.Main,
                AutomationLandmarkType.Navigation => UiaLandmarkType.Navigation,
                AutomationLandmarkType.Search => UiaLandmarkType.Search,
                _ => null,
            };
        }

        private static string? ToUiaLocalizedLandmarkType(AutomationLandmarkType? landmarkType)
        {
            return landmarkType switch
            {
                AutomationLandmarkType.Banner => "banner",
                AutomationLandmarkType.Complementary => "complementary",
                AutomationLandmarkType.ContentInfo => "content information",
                AutomationLandmarkType.Region => "region",
                _ => null,
            };
        }

        private static UiaHeadingLevel ToUiaHeadingLevel(int level)
        {
            return level switch
            {
                1 => UiaHeadingLevel.Level1,
                2 => UiaHeadingLevel.Level2,
                3 => UiaHeadingLevel.Level3,
                4 => UiaHeadingLevel.Level4,
                5 => UiaHeadingLevel.Level5,
                6 => UiaHeadingLevel.Level6,
                7 => UiaHeadingLevel.Level7,
                8 => UiaHeadingLevel.Level8,
                9 => UiaHeadingLevel.Level9,
                _ => UiaHeadingLevel.None,
            };
        }

        private static UiaLiveSetting ToUiaLiveSetting(AutomationLiveSetting liveSetting) => (UiaLiveSetting)liveSetting;

        private static int? ToUiaPositionOrSizeOfSet(int value)
            => value > 0 ? value : null;

        private static object? ToUiaPropertyValue(UiaPropertyId id, object? value)
        {
            return value switch
            {
                ExpandCollapseState state => ToUiaExpandCollapseState(state),
                int i when id is UiaPropertyId.PositionInSet or UiaPropertyId.SizeOfSet => ToUiaPositionOrSizeOfSet(i),
                _ => value as IConvertible,
            };
        }

        private static int GetProcessId()
        {
            return Environment.ProcessId;
        }
    }
}
