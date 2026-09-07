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
using Avalonia.Controls.Automation.Peers;
using Avalonia.Threading;
using Avalonia.VisualTree;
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

        private static readonly int s_pid = GetProcessId();

        public AutomationNode(AutomationPeer peer)
        {
            _runtimeId = new int[] { 3, GetHashCode() };
            _peer = new WeakReference<AutomationPeer>(peer);
            s_nodes.Add(peer, this);
            peer.ChildrenChanged += OnPeerChildrenChanged;
            peer.PropertyChanged += OnPeerPropertyChanged;
            peer.TextChanged += OnPeerTextChanged;
            peer.TextSelectionChanged += OnPeerTextSelectionChanged;

            if (peer.GetProvider<AAP.IEmbeddedRootProvider>() is { } embeddedRoot)
                embeddedRoot.FocusChanged += OnEmbeddedRootFocusChanged;
        }

        public AutomationPeer Peer => _peer.TryGetTarget(out var peer) ? peer :
            throw new COMException("Element not available.", UiaCoreTypesApi.UIA_E_ELEMENTNOTAVAILABLE);

        public virtual Rect GetBoundingRectangle()
        {
            return InvokeSync(() => Peer.ToScreen(Peer.GetBoundingRectangle()) ?? default);
        }

        // Converts text-range rectangles (in the coordinates of the visual root) to a flat screen-pixel
        // [x, y, w, h, ...] array, as UIA GetBoundingRectangles expects.
        internal double[] PointsToScreen(IReadOnlyList<Rect> rects)
        {
            return InvokeSync(() =>
            {
                if (Peer.GetVisualRoot() is not { } root)
                    return Array.Empty<double>();

                var result = new double[rects.Count * 4];
                for (var i = 0; i < rects.Count; i++)
                {
                    if (root.ToScreen(rects[i]) is not { } screen)
                        return Array.Empty<double>();

                    result[i * 4] = screen.X;
                    result[i * 4 + 1] = screen.Y;
                    result[i * 4 + 2] = screen.Width;
                    result[i * 4 + 3] = screen.Height;
                }

                return result;
            });
        }

        // Converts a screen-pixel point to the coordinates of the visual root (the inverse of
        // PointsToScreen), for UIA RangeFromPoint hit-testing. Null when the element is not on screen.
        internal Point? PointFromScreen(double x, double y)
        {
            return InvokeSync<Point?>(() =>
            {
                if (Peer.GetVisualRoot() is not ControlAutomationPeer root ||
                    root.Owner.GetPresentationSource()?.RootVisual is not { } rootVisual)
                {
                    return null;
                }

                // The visual root and not the window, which can have a transform of its own.
                return rootVisual.PointToClient(new PixelPoint((int)x, (int)y));
            });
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

            AutomationNode? ThisIfTextIsAvailable<T>() => InvokeSync(() => !Peer.IsPassword() && Peer.GetProvider<T>() is not null) ? this : null;

            return (UiaPatternId)patternId switch
            {
                UiaPatternId.ExpandCollapse => ThisIfPeerImplementsProvider<AAP.IExpandCollapseProvider>(),
                UiaPatternId.Invoke => ThisIfPeerImplementsProvider<AAP.IInvokeProvider>(),
                UiaPatternId.RangeValue => ThisIfPeerImplementsProvider<AAP.IRangeValueProvider>(),
                UiaPatternId.Scroll => ThisIfPeerImplementsProvider<AAP.IScrollProvider>(),
                UiaPatternId.ScrollItem => this,
                UiaPatternId.Selection => ThisIfPeerImplementsProvider<AAP.ISelectionProvider>(),
                UiaPatternId.SelectionItem => ThisIfPeerImplementsProvider<AAP.ISelectionItemProvider>(),
                UiaPatternId.Text => ThisIfTextIsAvailable<AAP.ITextProvider>(),
                UiaPatternId.Text2 => ThisIfTextIsAvailable<AAP.ITextProvider2>(),
                UiaPatternId.Toggle => ThisIfPeerImplementsProvider<AAP.IToggleProvider>(),
                UiaPatternId.Value => ThisIfPeerImplementsProvider<AAP.IValueProvider>(),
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
                UiaPropertyId.IsControlElement => InvokeSync(() => Peer.IsControlElement()),
                UiaPropertyId.IsEnabled => InvokeSync(() => Peer.IsEnabled()),
                UiaPropertyId.IsKeyboardFocusable => InvokeSync(() => Peer.IsKeyboardFocusable()),
                UiaPropertyId.IsOffscreen => InvokeSync(() => Peer.IsOffscreen()),
                UiaPropertyId.IsPassword => InvokeSync(() => Peer.IsPassword()),
                UiaPropertyId.ItemType => InvokeSync(() => Peer.GetItemType()),
                UiaPropertyId.ItemStatus => InvokeSync(() => Peer.GetItemStatus()),
                UiaPropertyId.LabeledBy => InvokeSync(() => GetOrCreate(Peer.GetLabeledBy())),
                UiaPropertyId.LocalizedControlType => InvokeSync(() => Peer.GetLocalizedControlType()),
                UiaPropertyId.Name => InvokeSync(() => Peer.GetName()),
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

        // protected internal so the text-range provider (a separate COM object) can marshal its
        // cross-platform calls onto the UI thread - UIA invokes those on its own thread.
        protected internal void InvokeSync(Action action)
        {
            if (Dispatcher.UIThread.CheckAccess())
                action();
            else
                Dispatcher.UIThread.InvokeAsync(action).Wait();
        }

        protected internal T InvokeSync<T>(Func<T> func)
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

        // UIA text events carry no payload; clients re-query the text pattern after the event.
        private void OnPeerTextChanged(object? sender, EventArgs e) => RaiseTextEvent(UiaEventId.Text_TextChanged);

        private void OnPeerTextSelectionChanged(object? sender, EventArgs e) => RaiseTextEvent(UiaEventId.Text_TextSelectionChanged);

        private void RaiseTextEvent(UiaEventId id)
        {
            // Masked text has no text pattern to query again.
            if (!Peer.IsPassword())
                UiaCoreProviderApi.UiaRaiseAutomationEvent(this, (int)id);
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
