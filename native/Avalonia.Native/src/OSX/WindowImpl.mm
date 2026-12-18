//
// Created by Dan Walmsley on 04/05/2022.
// Copyright (c) 2022 Avalonia. All rights reserved.
//

#import <AppKit/AppKit.h>
#include <algorithm>
#include "AutoFitContentView.h"
#include "AvnView.h"
#include "automation.h"
#include "WindowProtocol.h"
#include "WindowImpl.h"

// Tells WindowImpl when AppKit moves the standard window buttons. AppKit retiles the titlebar from many
// code paths, including deferred layout passes, so frame notifications are the only reliable hook.
@interface AvnTrafficLightsFrameObserver : NSObject
-(AvnTrafficLightsFrameObserver*) initWithParent: (const ComPtr<WindowImpl>&) parent;
-(void) observeViews: (NSArray<NSView*>*) views;
-(void) stopObserving;
@end

@implementation AvnTrafficLightsFrameObserver
{
    ComObjectWeakPtr<WindowImpl> _parent;
    NSArray<NSView*>* _views;
}

-(AvnTrafficLightsFrameObserver*) initWithParent: (const ComPtr<WindowImpl>&) parent
{
    self = [super init];
    _parent = parent;
    return self;
}

-(void) observeViews: (NSArray<NSView*>*) views
{
    // AppKit recreates the standard buttons when the style mask changes.
    if ([views isEqualToArray:_views]) {
        return;
    }

    [self stopObserving];
    _views = views;
    auto center = [NSNotificationCenter defaultCenter];

    for (NSView* view in views) {
        [center addObserver:self selector:@selector(viewFrameDidChange:) name:NSViewFrameDidChangeNotification object:view];
    }
}

-(void) stopObserving
{
    if (_views == nil) {
        return;
    }

    [[NSNotificationCenter defaultCenter] removeObserver:self name:NSViewFrameDidChangeNotification object:nil];
    _views = nil;
}

-(void) viewFrameDidChange: (NSNotification*) notification
{
    auto parent = _parent.tryGet();
    if (parent) {
        parent->InvalidateTrafficLightsLayout();
    }
}
@end

WindowImpl::WindowImpl(const ComPtr<IAvnWindowEvents>& events) : TopLevelImpl(events), WindowBaseImpl(events, false) {
    _isEnabled = true;
    _isClientAreaExtended = false;
    _fullScreenActive = false;
    _canResize = true;
    _canMinimize = true;
    _canMaximize = true;
    _decorations = SystemDecorationsFull;
    _transitioningWindowState = false;
    _inSetWindowState = false;
    _lastWindowState = Normal;
    _actualWindowState = Normal;
    _lastTitle = @"";
    _trafficLightsState = TrafficLightsState::System;
    _isUpdatingTrafficLightsLayout = false;
    _trafficLightsPosition = { 0, 0 };
    _trafficLightsSize = { 0, 0 };
    _trafficLightsGroup = {};
    _trafficLightsFrameObserver = nil;
    Parent = nullptr;
    WindowEvents = events;

    [Window setHasShadow:true];
    
    OnInitialiseNSWindow();
}

WindowImpl::~WindowImpl() {
    [_trafficLightsFrameObserver stopObserving];
}

void WindowImpl::OnInitialiseNSWindow(){
    [GetWindowProtocol() setCanBecomeKeyWindow:true];
    
    [Window disableCursorRects];
    [Window setTabbingMode:NSWindowTabbingModeDisallowed];
    UpdateFullScreenCollectionBehavior();

    [Window setTitle:_lastTitle];
    
    if(_isClientAreaExtended)
    {
        [GetWindowProtocol() setIsExtended:true];
        SetExtendClientArea(true);
    }
}

HRESULT WindowImpl::Show(bool activate, bool isDialog) {
    @autoreleasepool {
        _isModal = isDialog;

        WindowBaseImpl::Show(activate, isDialog);
        GetWindowState(&_actualWindowState);

        if(IsZoomed()) {
            _lastWindowState = _actualWindowState;
        }

        return SetWindowState(_lastWindowState);
    }
}

HRESULT WindowImpl::SetEnabled(bool enable) {
    @autoreleasepool {
        _isEnabled = enable;
        [GetWindowProtocol() setEnabled:enable];
        UpdateAppearance();
        return S_OK;
    }
}

void WindowImpl::BringToFront()
{
    if(Window != nullptr)
    {
        if ([Window isVisible] && ![Window isMiniaturized])
        {
            if(IsModal())
            {
                Activate();
            }
            else
            {
                [Window orderFront:nullptr];
            }
        }
        
        [Window invalidateShadow];
        ZOrderChildWindows();
    }
}

void WindowImpl::ZOrderChildWindows()
{
    for(auto iterator = _children.begin(); iterator != _children.end(); iterator++)
    {
        auto child = (*iterator).tryGet();
        if (!child) continue;
        
        auto window = child->Window;
        
        // #9565: Only bring window to front if it's on the currently active space
        if ([window isOnActiveSpace]) {
            child->BringToFront();
        }
    }
}

bool WindowImpl::CanBecomeKeyWindow()
{
    for(auto iterator = _children.begin(); iterator != _children.end(); iterator++)
    {
        auto child = (*iterator).tryGet();
        if(child && child->IsModal())
        {
            return false;
        }
    }
    
    return true;
}

void WindowImpl::StartStateTransition() {
    _transitioningWindowState = true;
    UpdateAppearance();
}

void WindowImpl::EndStateTransition() {
    _transitioningWindowState = false;
    UpdateAppearance();
    UpdateFullScreenCollectionBehavior();

    // Ensure correct order of child windows after fullscreen transition.
    ZOrderChildWindows();
}

SystemDecorations WindowImpl::Decorations() {
    return _decorations;
}

AvnWindowState WindowImpl::WindowState() {
    return _lastWindowState;
}

void WindowImpl::WindowStateChanged() {
    if (_shown && !_inSetWindowState && !_transitioningWindowState) {
        AvnWindowState state;
        GetWindowState(&state);

        if (_lastWindowState != state) {
            if (_isClientAreaExtended) {
                if (_lastWindowState == FullScreen) {
                    // we exited fs.
                    [Window setTitlebarAppearsTransparent:true];

                    [StandardContainer setFrameSize:StandardContainer.frame.size];
                } else if (state == FullScreen) {
                    // we entered fs.
                    [Window setTitlebarAppearsTransparent:false];

                    [StandardContainer setFrameSize:StandardContainer.frame.size];
                }
            }

            _lastWindowState = state;
            _actualWindowState = state;
            WindowEvents->WindowStateChanged(state);
        }
    }
}

bool WindowImpl::UndecoratedIsMaximized() {
    auto windowSize = [Window frame];
    auto available = [Window screen].visibleFrame;
    return CGRectEqualToRect(windowSize, available);
}

bool WindowImpl::IsZoomed() {
    return _decorations == SystemDecorationsFull ? [Window isZoomed] : UndecoratedIsMaximized();
}

void WindowImpl::DoZoom() {
    if (_decorations == SystemDecorationsNone ||
        _decorations == SystemDecorationsBorderOnly ||
        _canResize == false ||
        _canMaximize == false) {
        [Window setFrame:[Window screen].visibleFrame display:true];
    } else {
        [Window performZoom:Window];
    }
}

HRESULT WindowImpl::SetCanResize(bool value) {
    @autoreleasepool {
        _canResize = value;
        UpdateAppearance();
        return S_OK;
    }
}

HRESULT WindowImpl::SetCanMinimize(bool value) {
    _canMinimize = value;
    UpdateAppearance();
    return S_OK;
}

HRESULT WindowImpl::SetCanMaximize(bool value) {
    _canMaximize = value;
    UpdateAppearance();
    UpdateFullScreenCollectionBehavior();
    return S_OK;
}

void WindowImpl::UpdateFullScreenCollectionBehavior() {
    if (Window == nullptr) {
        return;
    }

    // While the window is in (or moving into or out of) full screen, keep the current behavior so that AppKit can
    // still take it out of full screen. EndStateTransition calls this again once the exit transition is done.
    if (_transitioningWindowState ||
        ([Window styleMask] & NSWindowStyleMaskFullScreen) == NSWindowStyleMaskFullScreen) {
        return;
    }

    auto behavior = [Window collectionBehavior];

    // Child windows join their owner's full screen space instead of getting their own.
    if (behavior & NSWindowCollectionBehaviorFullScreenAuxiliary) {
        return;
    }

    // The green button, Fn+F, Window > Enter Full Screen and full screen tiling all check this flag, so a window that
    // can't be maximized (including any window with CanResize=false) must opt out here, not only in the style mask.
    // FullScreenNone is set explicitly, rather than only clearing Primary, so AppKit has no default to fall back on.
    behavior &= ~(NSWindowCollectionBehaviorFullScreenPrimary | NSWindowCollectionBehaviorFullScreenNone);
    behavior |= _canMaximize ? NSWindowCollectionBehaviorFullScreenPrimary : NSWindowCollectionBehaviorFullScreenNone;

    [Window setCollectionBehavior:behavior];
}

HRESULT WindowImpl::SetDecorations(SystemDecorations value) {
    @autoreleasepool {
        auto currentWindowState = _lastWindowState;
        _decorations = value;

        if (_fullScreenActive) {
            return S_OK;
        }

        UpdateAppearance();

        if (_isClientAreaExtended) {
            [StandardContainer ShowTitleBar:_decorations == SystemDecorationsFull];
        }

        switch (_decorations) {
            case SystemDecorationsNone:
                [Window setHasShadow:NO];
                [Window setTitleVisibility:NSWindowTitleHidden];
                [Window setTitlebarAppearsTransparent:YES];

                if (currentWindowState == Maximized) {
                    if (!UndecoratedIsMaximized()) {
                        DoZoom();
                    }
                }
                break;

            case SystemDecorationsBorderOnly:
                [Window setHasShadow:YES];
                [Window setTitleVisibility:NSWindowTitleHidden];
                [Window setTitlebarAppearsTransparent:YES];

                if (currentWindowState == Maximized) {
                    if (!UndecoratedIsMaximized()) {
                        DoZoom();
                    }
                }
                break;

            case SystemDecorationsFull:
                [Window setHasShadow:YES];
                [Window setTitle:_lastTitle];

                if (!_isClientAreaExtended) {
                    [Window setTitleVisibility:NSWindowTitleVisible];
                    [Window setTitlebarAppearsTransparent:NO];
                }

                if (currentWindowState == Maximized) {
                    auto newFrame = [Window contentRectForFrameRect:[Window frame]].size;

                    [View setFrameSize:newFrame];
                }
                break;
        }

        return S_OK;
    }
}

HRESULT WindowImpl::SetTitle(char *utf8title) {
    @autoreleasepool {
        _lastTitle = [NSString stringWithUTF8String:(const char *) utf8title];
        [Window setTitle:_lastTitle];

        return S_OK;
    }
}

HRESULT WindowImpl::SetTitleBarColor(AvnColor color) {
    @autoreleasepool {
        float a = (float) color.Alpha / 255.0f;
        float r = (float) color.Red / 255.0f;
        float g = (float) color.Green / 255.0f;
        float b = (float) color.Blue / 255.0f;

        auto nscolor = [NSColor colorWithSRGBRed:r green:g blue:b alpha:a];

        // Based on the titlebar color we have to choose either light or dark
        // OSX doesnt let you set a foreground color for titlebar.
        if ((r * 0.299 + g * 0.587 + b * 0.114) > 186.0f / 255.0f) {
            [Window setAppearance:[NSAppearance appearanceNamed:NSAppearanceNameVibrantLight]];
        } else {
            [Window setAppearance:[NSAppearance appearanceNamed:NSAppearanceNameVibrantDark]];
        }

        [Window setTitlebarAppearsTransparent:true];
        [Window setBackgroundColor:nscolor];
    }

    return S_OK;
}

HRESULT WindowImpl::GetWindowState(AvnWindowState *ret) {
    @autoreleasepool {
        if (ret == nullptr) {
            return E_POINTER;
        }

        if (([Window styleMask] & NSWindowStyleMaskFullScreen) == NSWindowStyleMaskFullScreen) {
            *ret = FullScreen;
            return S_OK;
        }

        if ([Window isMiniaturized]) {
            *ret = Minimized;
            return S_OK;
        }

        if (IsZoomed()) {
            *ret = Maximized;
            return S_OK;
        }

        *ret = Normal;

        return S_OK;
    }
}

HRESULT WindowImpl::GetWindowZOrder(long* zOrder) {
    @autoreleasepool {
        if (zOrder == nullptr) {
            return E_POINTER;
        }

        // negate the value to match expected z-order in Avalonia
        // (top-most window should have the highest z-order value)
        *zOrder = -[Window orderedIndex];
        return S_OK;
    }
}

HRESULT WindowImpl::TakeFocusFromChildren() {
    @autoreleasepool {
        if (Window == nil)
            return S_OK;
        if ([Window isKeyWindow])
            [Window makeFirstResponder:View];

        return S_OK;
    }
}

HRESULT WindowImpl::SetExtendClientArea(bool enable) {
    @autoreleasepool {
        _isClientAreaExtended = enable;

        if(Window != nullptr) {
            if (enable) {
                Window.titleVisibility = NSWindowTitleHidden;

                [Window setTitlebarAppearsTransparent:true];

                [StandardContainer ShowTitleBar:_decorations == SystemDecorationsFull];

                Window.toolbar = nullptr;
            } else {
                Window.titleVisibility = NSWindowTitleVisible;
                Window.toolbar = nullptr;
                [Window setTitlebarAppearsTransparent:false];
                View.layer.zPosition = 0;
            }

            [GetWindowProtocol() setIsExtended:enable];
            UpdateAppearance();
        }

        return S_OK;
    }
}

HRESULT WindowImpl::GetExtendTitleBarHeight(double *ret) {
    @autoreleasepool {
        if (ret == nullptr) {
            return E_POINTER;
        }

        *ret = [GetWindowProtocol() getExtendedTitleBarHeight];

        return S_OK;
    }
}

HRESULT WindowImpl::SetExtendTitleBarHeight(double value) {
    @autoreleasepool {
        [StandardContainer SetTitleBarHeightHint:value];
        return S_OK;
    }
}

HRESULT WindowImpl::SetTrafficLightsPosition(AvnPoint position, bool useCustomLayout) {
    @autoreleasepool {
        _trafficLightsPosition = position;
        TransitionTrafficLightsState(useCustomLayout ? ResolveRequestedTrafficLightsState() : TrafficLightsState::System);
        return S_OK;
    }
}

HRESULT WindowImpl::SetTrafficLightsEventsEnabled(bool enable) {
    @autoreleasepool {
        _trafficLightsEventsEnabled = enable;
        if (enable) {
            _trafficLightsSize = CalculateTrafficLightsSize();
        }
        return S_OK;
    }
}

HRESULT WindowImpl::GetTrafficLightsSize(AvnSize* ret) {
    @autoreleasepool {
        if (ret == nullptr) {
            return E_POINTER;
        }

        *ret = CalculateTrafficLightsSize();
        return S_OK;
    }
}

AvnFlowDirection WindowImpl::GetTitlebarFlowDirection() {
    return Window.windowTitlebarLayoutDirection == NSUserInterfaceLayoutDirectionRightToLeft
        ? AvnFlowDirectionRightToLeft
        : AvnFlowDirectionLeftToRight;
}

void WindowImpl::EnterFullScreenMode() {
    _fullScreenActive = true;

    // CanMaximize only restricts what the user can do; WindowState = FullScreen set from code must still work. AppKit
    // ignores toggleFullScreen: on a FullScreenNone window, so allow full screen until the window has left it again.
    auto behavior = [Window collectionBehavior];
    if (behavior & NSWindowCollectionBehaviorFullScreenNone) {
        [Window setCollectionBehavior:(behavior & ~NSWindowCollectionBehaviorFullScreenNone) | NSWindowCollectionBehaviorFullScreenPrimary];
    }

    [Window setTitle:_lastTitle];
    [Window toggleFullScreen:nullptr];
}

void WindowImpl::ExitFullScreenMode() {
    [Window toggleFullScreen:nullptr];

    _fullScreenActive = false;

    SetDecorations(_decorations);
}

HRESULT WindowImpl::SetWindowState(AvnWindowState state) {
    return SetWindowState(state, true);
}

HRESULT WindowImpl::SetWindowState(AvnWindowState state, bool shouldResize) {
    @autoreleasepool {
        auto currentState = _actualWindowState;
        _lastWindowState = state;

        if (Window == nullptr) {
            return S_OK;
        }

        if (_actualWindowState == state) {
            return S_OK;
        }

        _inSetWindowState = true;

        if (currentState == Normal) {
            _preZoomSize = [Window frame];
        }

        if (_shown) {
            _actualWindowState = _lastWindowState;

            if (shouldResize) {
                switch (state) {
                    case Maximized:
                        if (currentState == FullScreen) {
                            ExitFullScreenMode();
                        }

                        lastPositionSet.X = 0;
                        lastPositionSet.Y = 0;

                        if ([Window isMiniaturized]) {
                            [Window deminiaturize:Window];
                        }

                        if (!IsZoomed()) {
                            DoZoom();
                        }
                        break;

                    case Minimized:
                        if (currentState == FullScreen) {
                            ExitFullScreenMode();
                        } else {
                            [Window miniaturize:Window];
                        }
                        break;

                    case FullScreen:
                        if ([Window isMiniaturized]) {
                            [Window deminiaturize:Window];
                        }

                        EnterFullScreenMode();
                        break;

                    case Normal:
                        if ([Window isMiniaturized]) {
                            [Window deminiaturize:Window];
                        }

                        if (currentState == FullScreen) {
                            ExitFullScreenMode();
                        }

                        if (IsZoomed()) {
                            if (_decorations == SystemDecorationsFull) {
                                DoZoom();
                            } else {
                                [Window setFrame:_preZoomSize display:true];
                                auto newFrame = [Window contentRectForFrameRect:[Window frame]].size;

                                [View setFrameSize:newFrame];
                            }

                        }
                        break;
                }
            }

            WindowEvents->WindowStateChanged(_actualWindowState);
        }


        _inSetWindowState = false;

        return S_OK;
    }
}

bool WindowImpl::IsModal() {
    return _isModal;
}

bool WindowImpl::IsOwned() {
    return Parent.tryGet() != nullptr;
}

NSWindowStyleMask WindowImpl::CalculateStyleMask() {
    // Use the current style mask and only clear the flags we're going to be modifying.
    unsigned long s = [Window styleMask] &
        ~(NSWindowStyleMaskFullSizeContentView |
          NSWindowStyleMaskTitled |
          NSWindowStyleMaskClosable |
          NSWindowStyleMaskResizable |
          NSWindowStyleMaskMiniaturizable |
          NSWindowStyleMaskTexturedBackground);
    
    switch (_decorations) {
        case SystemDecorationsNone:
            s = s | NSWindowStyleMaskFullSizeContentView;
            break;

        case SystemDecorationsBorderOnly:
            s = s | NSWindowStyleMaskTitled | NSWindowStyleMaskFullSizeContentView;
            
            if (_canResize && _isEnabled) {
                s = s | NSWindowStyleMaskResizable;
            }
            break;

        case SystemDecorationsFull:
            s = s | NSWindowStyleMaskTitled | NSWindowStyleMaskClosable;

            if ((_canResize && _isEnabled) || _transitioningWindowState) {
                s = s | NSWindowStyleMaskResizable;
            }
            break;
    }

    if (_canMinimize && !IsOwned()) {
        s |= NSWindowStyleMaskMiniaturizable;
    }

    if (_isClientAreaExtended) {
        s |= NSWindowStyleMaskFullSizeContentView | NSWindowStyleMaskTexturedBackground;
    }
    return s;
}

void WindowImpl::UpdateAppearance() {
    WindowBaseImpl::UpdateAppearance();
    
    if (Window == nil) {
        return;
    }

    bool hasTrafficLights = (_decorations == SystemDecorationsFull);
    
    NSButton* closeButton = [Window standardWindowButton:NSWindowCloseButton];
    NSButton* miniaturizeButton = [Window standardWindowButton:NSWindowMiniaturizeButton];
    NSButton* zoomButton = [Window standardWindowButton:NSWindowZoomButton];

    [closeButton setHidden:!hasTrafficLights];
    [closeButton setEnabled:_isEnabled];
    [miniaturizeButton setHidden:!hasTrafficLights];
    [miniaturizeButton setEnabled:_isEnabled && _canMinimize];
    [zoomButton setHidden:!hasTrafficLights];
    [zoomButton setEnabled:CanZoom() || (([Window styleMask] & NSWindowStyleMaskFullScreen) != 0 && _isEnabled)];

    // Style and button visibility changes can make AppKit lay out the titlebar again.
    if (_trafficLightsState != TrafficLightsState::System) {
        UpdateTrafficLightsLayout();
    } else if (_trafficLightsEventsEnabled) {
        NotifyTrafficLightsSizeIfChanged();
    }
}

void WindowImpl::InvalidateTrafficLightsLayout() {
    // Only moved buttons need to be put back, and our own frame changes also post notifications.
    if (_trafficLightsState != TrafficLightsState::Custom || _isUpdatingTrafficLightsLayout) {
        return;
    }

    // AppKit ignores frame changes made while a view posts its own frame notification, so the layout is
    // reapplied in the next layout pass. The content view is laid out after the titlebar and before display.
    [View setNeedsLayout:YES];
}

void WindowImpl::UpdateTrafficLightsLayout() {
    if (_trafficLightsState == TrafficLightsState::System) {
        return;
    }

    // Window state changes and AppKit retiles keep the requested position.
    TransitionTrafficLightsState(ResolveRequestedTrafficLightsState());
}

void WindowImpl::TransitionTrafficLightsState(TrafficLightsState state) {
    if (Window == nil) {
        return;
    }

    _isUpdatingTrafficLightsLayout = true;

    TrafficLightsViews views;
    if (state == TrafficLightsState::Custom && !TryGetTrafficLightsViews(&views)) {
        // The position stays requested until AppKit creates the buttons.
        state = TrafficLightsState::Suspended;
    }

    if (state == TrafficLightsState::Custom) {
        // AppKit retiles one button at a time, so the group is only measured while AppKit owns the buttons.
        if (_trafficLightsState != TrafficLightsState::Custom) {
            _trafficLightsGroup = MeasureTrafficLightsGroup(views);
            _trafficLightsFrameObserver = [[AvnTrafficLightsFrameObserver alloc] initWithParent:comself(this)];
        }
        [_trafficLightsFrameObserver observeViews:@[views.Container, views.Close, views.Miniaturize, views.Zoom]];
        ApplyCustomTrafficLightsLayout(views);
    } else if (_trafficLightsState == TrafficLightsState::Custom) {
        [_trafficLightsFrameObserver stopObserving];
        _trafficLightsFrameObserver = nil;
        RestoreSystemTrafficLightsLayout();
    }

    _trafficLightsState = state;
    _isUpdatingTrafficLightsLayout = false;

    // Notify after the update, so a handler can set a new position.
    NotifyTrafficLightsSizeIfChanged();
}

void WindowImpl::NotifyTrafficLightsSizeIfChanged() {
    if (!_trafficLightsEventsEnabled) {
        return;
    }

    AvnSize size = CalculateTrafficLightsSize();
    if (size.Width != _trafficLightsSize.Width || size.Height != _trafficLightsSize.Height) {
        _trafficLightsSize = size;
        WindowEvents->TrafficLightsSizeChanged(size);
    }
}

WindowImpl::TrafficLightsState WindowImpl::ResolveRequestedTrafficLightsState() {
    return CanCustomizeTrafficLightsLayout() ? TrafficLightsState::Custom : TrafficLightsState::Suspended;
}

bool WindowImpl::CanCustomizeTrafficLightsLayout() {
    // The buttons can only be placed inside the client area of an extended, fully decorated window.
    // AppKit owns them in every other state, including native fullscreen.
    return _isClientAreaExtended &&
        _decorations == SystemDecorationsFull &&
        ([Window styleMask] & NSWindowStyleMaskFullScreen) == 0;
}

WindowImpl::TrafficLightsGroup WindowImpl::MeasureTrafficLightsGroup(const TrafficLightsViews& views) {
    // Measure the native group instead of assuming fixed button sizes or spacing.
    NSRect groupFrame = NSUnionRect(views.Close.frame,
        NSUnionRect(views.Miniaturize.frame, views.Zoom.frame));
    auto originInGroup = [&](NSButton* button) {
        return NSMakePoint(NSMinX(button.frame) - NSMinX(groupFrame), NSMinY(button.frame) - NSMinY(groupFrame));
    };

    return {
        groupFrame.size,
        std::max(0.0, (double)NSMinY(groupFrame)),
        originInGroup(views.Close),
        originInGroup(views.Miniaturize),
        originInGroup(views.Zoom)
    };
}

AvnSize WindowImpl::CalculateTrafficLightsSize() {
    if (!CanCustomizeTrafficLightsLayout()) {
        return {};
    }

    // While in the custom state, the views were already validated and AppKit may be midway through
    // retiling one button at a time, so return the cached group size without querying the buttons again.
    if (_trafficLightsState == TrafficLightsState::Custom) {
        return { _trafficLightsGroup.Size.width, _trafficLightsGroup.Size.height };
    }

    TrafficLightsViews views;
    if (!TryGetTrafficLightsViews(&views)) {
        return {};
    }

    auto group = MeasureTrafficLightsGroup(views);
    return { group.Size.width, group.Size.height };
}

void WindowImpl::ApplyCustomTrafficLightsLayout(const TrafficLightsViews& views) {
    // AppKit clips button hit-testing and hover tracking to NSTitlebarContainerView.
    // Grow the container when the buttons move below the system title bar, while keeping it within
    // [systemHeight, windowHeight] so negative Y offsets never shrink it or produce a negative height.
    double windowHeight = std::max(0.0, (double)NSHeight(Window.frame));
    double systemHeight = [GetWindowProtocol() getExtendedTitleBarHeight];
    double targetHeight = std::max(
        systemHeight,
        _trafficLightsPosition.Y + _trafficLightsGroup.Size.height + _trafficLightsGroup.BottomPadding);

    NSRect containerFrame = views.Container.frame;
    containerFrame.size.height = std::min(windowHeight, targetHeight);
    containerFrame.origin.y = NSHeight(Window.frame) - NSHeight(containerFrame);
    [views.Container setFrame:containerFrame];

    // Write absolute origins from the measured group shape. AppKit may be midway through retiling,
    // so the current frames can't be used as a reference.
    NSRect titlebarBounds = views.Titlebar.bounds;
    bool isRightToLeft = GetTitlebarFlowDirection() == AvnFlowDirectionRightToLeft;
    NSPoint groupOrigin = NSMakePoint(
        isRightToLeft
            ? NSWidth(titlebarBounds) - _trafficLightsPosition.X - _trafficLightsGroup.Size.width
            : _trafficLightsPosition.X,
        NSHeight(titlebarBounds) - _trafficLightsPosition.Y - _trafficLightsGroup.Size.height);
    auto moveButton = [&](NSButton* button, NSPoint originInGroup) {
        [button setFrameOrigin:NSMakePoint(groupOrigin.x + originInGroup.x, groupOrigin.y + originInGroup.y)];
    };

    moveButton(views.Close, _trafficLightsGroup.CloseOrigin);
    moveButton(views.Miniaturize, _trafficLightsGroup.MiniaturizeOrigin);
    moveButton(views.Zoom, _trafficLightsGroup.ZoomOrigin);

    UpdateTrafficLightsTrackingAreas(views);
}

void WindowImpl::RestoreSystemTrafficLightsLayout() {
    // Changing the title visibility makes AppKit retile the titlebar for the current window size.
    // Cached frames would be stale after a resize.
    NSWindowTitleVisibility visibility = Window.titleVisibility;
    Window.titleVisibility = visibility == NSWindowTitleVisible ? NSWindowTitleHidden : NSWindowTitleVisible;
    Window.titleVisibility = visibility;

    TrafficLightsViews views;
    if (TryGetTrafficLightsViews(&views)) {
        UpdateTrafficLightsTrackingAreas(views);
    }
}

bool WindowImpl::TryGetTrafficLightsViews(TrafficLightsViews* views) {
    if (Window == nil || views == nullptr) {
        return false;
    }

    // Standard buttons can be removed and recreated, so always fetch the live views.
    NSButton* closeButton = [Window standardWindowButton:NSWindowCloseButton];
    NSButton* miniaturizeButton = [Window standardWindowButton:NSWindowMiniaturizeButton];
    NSButton* zoomButton = [Window standardWindowButton:NSWindowZoomButton];
    NSView* titlebar = closeButton.superview;

    if (closeButton == nil ||
        miniaturizeButton == nil ||
        zoomButton == nil ||
        titlebar == nil ||
        miniaturizeButton.superview != titlebar ||
        zoomButton.superview != titlebar ||
        titlebar.superview == nil) {
        return false;
    }

    views->Container = titlebar.superview;
    views->Titlebar = titlebar;
    views->Close = closeButton;
    views->Miniaturize = miniaturizeButton;
    views->Zoom = zoomButton;
    return true;
}

void WindowImpl::UpdateTrafficLightsTrackingAreas(const TrafficLightsViews& views) {
    // Moving frames alone can leave AppKit's hover and hit-test geometry stale.
    [views.Container updateTrackingAreas];
    [views.Titlebar updateTrackingAreas];
    [views.Close updateTrackingAreas];
    [views.Miniaturize updateTrackingAreas];
    [views.Zoom updateTrackingAreas];
}

extern ComPtr<IAvnWindow> CreateAvnWindow(const ComPtr<IAvnWindowEvents>& events)
{
    return comnew<WindowImpl>(events);
}
