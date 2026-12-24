//
// Created by Dan Walmsley on 04/05/2022.
// Copyright (c) 2022 Avalonia. All rights reserved.
//

#ifndef AVALONIA_NATIVE_OSX_WINDOWIMPL_H
#define AVALONIA_NATIVE_OSX_WINDOWIMPL_H

#import "WindowBaseImpl.h"
#include "IWindowStateChanged.h"

@class AvnTrafficLightsFrameObserver;

class WindowImpl : public virtual WindowBaseImpl, public virtual MicroComImpl<IAvnWindow>, public IWindowStateChanged
{
public:
    FORWARD_IUNKNOWN()
BEGIN_INTERFACE_MAP()
        INHERIT_INTERFACE_MAP(WindowBaseImpl)
        INTERFACE_MAP_ENTRY(IAvnWindow, IID_IAvnWindow)
    END_INTERFACE_MAP()
    virtual ~WindowImpl();

    ComPtr<IAvnWindowEvents> WindowEvents;

    WindowImpl(const ComPtr<IAvnWindowEvents>& events);

    virtual HRESULT Show (bool activate, bool isDialog) override;

    virtual HRESULT SetEnabled (bool enable) override;

    void StartStateTransition () override ;

    void EndStateTransition () override ;

    SystemDecorations Decorations () override ;

    AvnWindowState WindowState () override ;

    void WindowStateChanged () override ;

    bool UndecoratedIsMaximized ();

    bool IsZoomed ();

    void DoZoom();

    virtual HRESULT SetCanResize(bool value) override;

    virtual HRESULT SetCanMinimize(bool value) override;

    virtual HRESULT SetCanMaximize(bool value) override;

    virtual HRESULT SetDecorations(SystemDecorations value) override;

    virtual HRESULT SetTitle (char* utf8title) override;

    virtual HRESULT SetTitleBarColor(AvnColor color) override;

    virtual HRESULT GetWindowState (AvnWindowState*ret) override;

    virtual HRESULT TakeFocusFromChildren () override;

    virtual HRESULT SetExtendClientArea (bool enable) override;

    virtual HRESULT GetExtendTitleBarHeight (double*ret) override;

    virtual HRESULT SetExtendTitleBarHeight (double value) override;

    virtual HRESULT GetWindowZOrder (long* zOrder) override;

    virtual HRESULT SetTrafficLightsPosition (AvnPoint position, bool useCustomLayout) override;

    virtual HRESULT GetTrafficLightsSize (AvnSize* ret) override;

    virtual HRESULT SetTrafficLightsEventsEnabled (bool enable) override;

    virtual AvnFlowDirection GetTitlebarFlowDirection () override;

    void EnterFullScreenMode ();

    void ExitFullScreenMode ();

    virtual HRESULT SetWindowState (AvnWindowState state) override;

    virtual HRESULT SetWindowState (AvnWindowState state, bool shouldResize);

    virtual bool IsModal() override;

    bool IsOwned();

    virtual void BringToFront () override;

    bool CanBecomeKeyWindow ();

    bool CanZoom() override { return _isEnabled && _canMaximize; }

    bool IsTransitioningWindowState() { return _transitioningWindowState; }

    void UpdateTrafficLightsLayout();

    void InvalidateTrafficLightsLayout();

protected:
    virtual NSWindowStyleMask CalculateStyleMask() override;
    virtual void UpdateAppearance() override;

private:
    enum class TrafficLightsState
    {
        // No custom position is requested. AppKit owns the buttons.
        System,
        // A custom position is requested, but AppKit owns the buttons in the current window state.
        Suspended,
        // The buttons are at the custom position.
        Custom
    };

    struct TrafficLightsViews
    {
        NSView* Container;
        NSView* Titlebar;
        NSButton* Close;
        NSButton* Miniaturize;
        NSButton* Zoom;
    };

    // Button origins are relative to the group's bottom-left corner in titlebar coordinates.
    struct TrafficLightsGroup
    {
        NSSize Size;
        double BottomPadding;
        NSPoint CloseOrigin;
        NSPoint MiniaturizeOrigin;
        NSPoint ZoomOrigin;
    };

    void TransitionTrafficLightsState(TrafficLightsState state);
    void NotifyTrafficLightsSizeIfChanged();
    TrafficLightsState ResolveRequestedTrafficLightsState();
    bool CanCustomizeTrafficLightsLayout();
    TrafficLightsGroup MeasureTrafficLightsGroup(const TrafficLightsViews& views);
    AvnSize CalculateTrafficLightsSize();
    void ApplyCustomTrafficLightsLayout(const TrafficLightsViews& views);
    void RestoreSystemTrafficLightsLayout();
    bool TryGetTrafficLightsViews(TrafficLightsViews* views);
    void UpdateTrafficLightsTrackingAreas(const TrafficLightsViews& views);

    void ZOrderChildWindows();
    void OnInitialiseNSWindow();
    void UpdateFullScreenCollectionBehavior();
    NSString *_lastTitle;
    bool _isEnabled;
    bool _canResize;
    bool _canMinimize;
    bool _canMaximize;
    bool _fullScreenActive;
    SystemDecorations _decorations;
    AvnWindowState _lastWindowState;
    AvnWindowState _actualWindowState;
    bool _inSetWindowState;
    NSRect _preZoomSize;
    bool _transitioningWindowState;
    bool _isClientAreaExtended;
    bool _isModal;
    TrafficLightsState _trafficLightsState;
    bool _isUpdatingTrafficLightsLayout;
    bool _trafficLightsEventsEnabled = false;
    // Only meaningful while the state isn't System.
    AvnPoint _trafficLightsPosition;
    AvnSize _trafficLightsSize;
    TrafficLightsGroup _trafficLightsGroup;
    AvnTrafficLightsFrameObserver* _trafficLightsFrameObserver;
};

#endif //AVALONIA_NATIVE_OSX_WINDOWIMPL_H
