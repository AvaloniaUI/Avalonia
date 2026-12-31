//
// Created by Dan Walmsley on 06/05/2022.
// Copyright (c) 2022 Avalonia. All rights reserved.
//


#import <AppKit/AppKit.h>
#import "WindowProtocol.h"
#import "WindowBaseImpl.h"

#ifdef IS_NSPANEL
#define BASE_CLASS NSPanel
#define CLASS_NAME AvnPanel
#else
#define BASE_CLASS NSWindow
#define CLASS_NAME AvnWindow
#endif

#import <AppKit/AppKit.h>
#include <algorithm>
#include "common.h"
#include "menu.h"
#include "automation.h"
#include "WindowBaseImpl.h"
#include "WindowImpl.h"
#include "AvnView.h"
#include "WindowInterfaces.h"
#include "AvnAutomationNode.h"
#include "AvnString.h"

@implementation CLASS_NAME
{
    ComObjectWeakPtr<WindowBaseImpl> _parent;
    bool _closed;
    bool _isEnabled;
    bool _canBecomeKeyWindow;
    bool _isExtended;
    bool _isTransitioningToFullScreen;
    bool _isTitlebarSession;
    AvnMenu* _menu;
    ComPtr<IAvnAutomationPeer> _automationPeer;
}

-(AvnView* _Nullable) view
{
    auto parent = _parent.tryGet();
    return parent ? parent->View : nullptr;
}

-(void) setIsExtended:(bool)value;
{
    _isExtended = value;
}

-(bool) isDialog
{
    auto parent = _parent.tryGet();
    return parent ? parent->IsModal() : false;
}

-(double) getExtendedTitleBarHeight
{
    if (!_isExtended)
        return 0;

    // Derive the system title bar height from contentLayoutRect rather than NSTitlebarView's live frame,
    // which grows when NSTitlebarContainerView is resized to host custom traffic lights.
    return std::max(0.0, (double)(NSHeight(self.frame) - NSMaxY(self.contentLayoutRect)));
}

- (void)performClose:(id _Nullable )sender
{
    if([[self delegate] respondsToSelector:@selector(windowShouldClose:)])
    {
        if(![[self delegate] windowShouldClose:self]) return;
    }
    else if([self respondsToSelector:@selector(windowShouldClose:)])
    {
        if(![self windowShouldClose:self]) return;
    }

    [self close];
}

- (void)pollModalSession:(nonnull NSModalSession)session
{
    auto response = [NSApp runModalSession:session];

    if(response == NSModalResponseContinue)
    {
        dispatch_async(dispatch_get_main_queue(), ^{
            [self pollModalSession:session];
        });
    }
    else if (!_closed)
    {
        [self orderOut:self];
        [NSApp endModalSession:session];
    }
}

-(void) showWindowMenuWithAppMenu
{
    if(_menu != nullptr)
    {
        auto appMenuItem = ::GetAppMenuItem();

        if(appMenuItem != nullptr)
        {
            auto appMenu = [appMenuItem menu];

            [appMenu removeItem:appMenuItem];

            [_menu insertItem:appMenuItem atIndex:0];

            [_menu setHasGlobalMenuItem:true];
        }

        [NSApp setMenu:_menu];
    }
    else
    {
        [self showAppMenuOnly];
    }
}

-(void) showAppMenuOnly
{
    auto appMenuItem = ::GetAppMenuItem();

    if(appMenuItem != nullptr)
    {
        auto appMenu = ::GetAppMenu();

        [[appMenuItem menu] removeItem:appMenuItem];

        if(_menu != nullptr)
        {
            [_menu setHasGlobalMenuItem:false];
        }

        [appMenu->GetNative() addItem:appMenuItem];

        [NSApp setMenu:appMenu->GetNative()];
    }
}

-(void) applyMenu:(AvnMenu *_Nullable)menu
{
    if(menu == nullptr)
    {
        menu = [AvnMenu new];
    }

    _menu = menu;
}

-(CLASS_NAME*_Nonnull)  initWithParent: (const ComPtr<WindowBaseImpl>&) parent contentRect: (NSRect)contentRect styleMask: (NSWindowStyleMask)styleMask;
{
    // https://jameshfisher.com/2020/07/10/why-is-the-contentrect-of-my-nswindow-ignored/
    // create nswindow with specific contentRect, otherwise we wont be able to resize the window
    // until several ms after the window is physically on the screen.
    self = [super initWithContentRect:contentRect styleMask: styleMask backing:NSBackingStoreBuffered defer:false];

    [self setReleasedWhenClosed:false];
    _parent = parent;
    [self setDelegate:self];
    _closed = false;
    _isEnabled = true;

    [self setOpaque:NO];

    _isExtended = false;
    _isTransitioningToFullScreen = false;

    if(self.isDialog)
    {
        [self setCollectionBehavior:NSWindowCollectionBehaviorCanJoinAllSpaces|NSWindowCollectionBehaviorFullScreenAuxiliary];
    }

    return self;
}

- (BOOL)windowShouldClose:(NSWindow *_Nonnull)sender
{
    auto window = _parent.tryGet().dynamicCast<WindowImpl>();

    if(window != nullptr)
    {
        return !window->WindowEvents->Closing();
    }

    return true;
}

- (void)windowDidChangeBackingProperties:(NSNotification *_Nonnull)notification
{
    [self backingScaleFactor];
}

- (void)windowWillClose:(NSNotification *_Nonnull)notification
{
    _closed = true;
    auto parent = _parent.tryGetWithCast<WindowBaseImpl>();
    if (parent)
    {
        auto window = parent.dynamicCast<WindowImpl>();
        if (window)
        {
            window->SetParent(nullptr);
        }
        
        parent->BaseEvents->Closed();
        [parent->View onClosed];
    }
}

// From chromium:
//
// > The delegate or the window class should implement this method so that
// > -[NSWindow isZoomed] can be then determined by whether or not the current
// > window frame is equal to the zoomed frame.
//
// If we don't implement this, then isZoomed always returns true for a non-
// resizable window ¯\_(ツ)_/¯
- (NSRect)windowWillUseStandardFrame:(NSWindow* _Nonnull)window
                        defaultFrame:(NSRect)newFrame {
  return newFrame;
}

-(BOOL)canBecomeKeyWindow
{
    if(_canBecomeKeyWindow && !_closed)
    {
        // If the window has a child window being shown as a dialog then don't allow it to become the key window.
        auto parent = _parent.tryGet().dynamicCast<WindowImpl>();
        
        if(parent != nullptr)
        {
            return parent->CanBecomeKeyWindow();
        }

        return true;
    }
    
    return false;
}

#ifndef IS_NSPANEL
-(BOOL)canBecomeMainWindow
{
    return true;
}
#endif

-(void)setCanBecomeKeyWindow:(bool)value
{
    _canBecomeKeyWindow = value;
}

-(bool)shouldTryToHandleEvents
{
    return _isEnabled;
}

-(void) setEnabled:(bool)enable
{
    _isEnabled = enable;
}

-(void)becomeKeyWindow
{
    [self showWindowMenuWithAppMenu];

    auto parent = _parent.tryGet();
    if(parent != nullptr)
    {
        parent->BaseEvents->Activated();
    }

    [super becomeKeyWindow];
}

- (void)windowDidBecomeKey:(NSNotification *_Nonnull)notification
{
    auto parent = _parent.tryGet();
    if (parent == nullptr)
        return;

    if (parent->View != nullptr)
        [parent->View setModifiers:NSEvent.modifierFlags];

    parent->BringToFront();
    
    dispatch_async(dispatch_get_main_queue(), ^{
        @try {
            [self invalidateShadow];
            auto parent = self->_parent.tryGet();
            if (parent != nullptr)
                parent->BringToFront();
        }
        @finally{
        }
    });
}

- (void)windowDidMiniaturize:(NSNotification *_Nonnull)notification
{
    auto parent = _parent.tryGetWithCast<IWindowStateChanged>();

    if(parent != nullptr)
    {
        parent->WindowStateChanged();
    }
}

- (void)windowDidDeminiaturize:(NSNotification *_Nonnull)notification
{
    auto parent = _parent.tryGetWithCast<IWindowStateChanged>();

    if(parent != nullptr)
    {
        parent->WindowStateChanged();
    }
}

- (void)windowDidResize:(NSNotification *_Nonnull)notification
{
    auto parent = _parent.tryGetWithCast<IWindowStateChanged>();

    if(parent != nullptr)
    {
        parent->WindowStateChanged();
    }
}

- (void)windowWillExitFullScreen:(NSNotification *_Nonnull)notification
{
    // Prepare the destination appearance before AppKit starts the exit animation.
    if (_isExtended)
        [self setTitlebarAppearsTransparent:true];

    auto parent = _parent.tryGetWithCast<IWindowStateChanged>();

    if(parent != nullptr)
    {
        parent->StartStateTransition();
    }
}

- (void)windowDidExitFullScreen:(NSNotification *_Nonnull)notification
{
    auto parent = _parent.tryGetWithCast<IWindowStateChanged>();

    if(parent != nullptr)
    {
        parent->EndStateTransition();

        if(parent->Decorations() != SystemDecorationsFull && parent->WindowState() == Maximized)
        {
            NSRect screenRect = [[self screen] visibleFrame];
            [self setFrame:screenRect display:YES];
        }

        if(parent->WindowState() == Minimized)
        {
            [self miniaturize:nullptr];
        }

        parent->WindowStateChanged();
    }
}

- (void)windowWillEnterFullScreen:(NSNotification *_Nonnull)notification
{
    _isTransitioningToFullScreen = true;
    auto parent = _parent.tryGetWithCast<IWindowStateChanged>();

    if(parent != nullptr)
    {
        parent->StartStateTransition();
    }
}

- (void)windowDidEnterFullScreen:(NSNotification *_Nonnull)notification
{
    _isTransitioningToFullScreen = false;
    auto parent = _parent.tryGetWithCast<IWindowStateChanged>();

    if(parent != nullptr)
    {
        parent->EndStateTransition();
        parent->WindowStateChanged();
    }
}

- (BOOL)windowShouldZoom:(NSWindow *_Nonnull)window toFrame:(NSRect)newFrame
{
    auto parent = _parent.tryGet();
    return parent ? parent->CanZoom() : false;
}

-(void)windowDidResignKey:(NSNotification* _Nonnull)notification
{
    auto parent = _parent.tryGet();
    if(parent)
        parent->BaseEvents->Deactivated();

    [self showAppMenuOnly];
    
    [self invalidateShadow];
}

- (void)windowDidMove:(NSNotification *_Nonnull)notification
{
    AvnPoint position;

    auto parent = _parent.tryGet();
    if(parent != nullptr)
    {
        auto window = parent.dynamicCast<WindowImpl>();
        if(window != nullptr)
        {
            if(!window->IsShown())
            {
                return;
            }

            // Don't adjust window state during fullscreen transitions
            // as this can interfere with proper decoration restoration
            if(!window->IsTransitioningWindowState())
            {
                // If the window has been moved into a position where it's "zoomed"
                // Then it should be set as Maximized.
                if (window->WindowState() != Maximized && window->IsZoomed())
                {
                    window->SetWindowState(Maximized, false);
                }
                // We should only return the window state to normal if
                // the internal window state is maximized, and macOS says
                // the window is no longer zoomed (I.E, the user has moved it)
                // Stage Manager will "move" the window when repositioning it
                // So if the window was "maximized" before, it should stay maximized
                else if(window->WindowState() == Maximized && !window->IsZoomed())
                {
                    // If we're moving the window while maximized,
                    // we need to let macOS handle if it should be resized
                    // And not handle it ourselves.
                    window->SetWindowState(Normal, false);
                }
            }
        }

        parent->GetPosition(&position);
        parent->BaseEvents->PositionChanged(position);
    }
}

- (AvnPoint) translateLocalPoint:(AvnPoint)pt
{
    pt.Y = [self frame].size.height - pt.Y;
    return pt;
}

- (NSView*) findRootView:(NSView*)view
{
    while (true) {
        auto parent = [view superview];
        if(parent == nil)
            return view;
        view = parent;
    }
}

- (BOOL)isPointInTitlebar:(NSPoint)windowPoint
{
    auto parent = _parent.tryGetWithCast<WindowImpl>();
    if (!parent || !_isExtended) {
        return NO;
    }
    
    AvnView* view = parent->View;
    NSPoint viewPoint = [view convertPoint:windowPoint fromView:nil];
    double titlebarHeight = [self getExtendedTitleBarHeight];
    
    // Check if click is in titlebar area (top portion of view)
    if (viewPoint.y <= titlebarHeight) {
        // Verify we're actually in a toolbar-related area
        NSView* hitView = [[self findRootView:view] hitTest:windowPoint];
        if (hitView) {
            NSString* hitViewClass = [hitView className];
            if ([hitViewClass containsString:@"Toolbar"] || [hitViewClass containsString:@"Titlebar"]) {
                return YES;
            }
        }
    }
    return NO;
}

// In a Cocoa app Cmd+C, Cmd+V etc. reach a text view through the Edit menu, whose items send
// copy:, paste:... to the first responder. Avalonia has no such menu, so a native control hosted
// in a NativeControlHost never gets them. Do what that menu would do. AppKit only gets here
// once the window's views and the main menu have passed on the key, so app menu items still win.
- (BOOL)performStandardEditCommand:(NSEvent *)event
{
    auto responder = [self firstResponder];
    if (![responder isKindOfClass:[NSView class]] || [responder isKindOfClass:[AvnView class]]
        || ![(NSView*)responder isDescendantOf:[self contentView]])
        return NO;

    auto flags = [event modifierFlags] & NSEventModifierFlagDeviceIndependentFlagsMask & ~NSEventModifierFlagCapsLock;
    // characters, not charactersIgnoringModifiers: with Cmd held, non-Latin layouts give the
    // Latin letter here, which is what menu key equivalents match against too
    auto key = [[event characters] lowercaseString];
    SEL action = nil;
    if (flags == NSEventModifierFlagCommand)
    {
        if ([key isEqualToString:@"x"]) action = @selector(cut:);
        else if ([key isEqualToString:@"c"]) action = @selector(copy:);
        else if ([key isEqualToString:@"v"]) action = @selector(paste:);
        else if ([key isEqualToString:@"a"]) action = @selector(selectAll:);
        else if ([key isEqualToString:@"z"]) action = @selector(undo:);
    }
    else if (flags == (NSEventModifierFlagCommand | NSEventModifierFlagShift) && [key isEqualToString:@"z"])
        action = @selector(redo:);

    if (action == nil)
        return NO;

    // The first responder that implements it, as the Edit menu would find it. Walked from this
    // window rather than through NSApp, which goes by the key window.
    NSResponder* target = responder;
    while (target != nil && ![target respondsToSelector:action])
        target = [target nextResponder];
    if (target == nil)
        return NO;

    // Same check a menu item makes before it enables itself, e.g. no Copy without a selection
    auto item = [[NSMenuItem alloc] initWithTitle:@"" action:action keyEquivalent:@""];
    if ([target respondsToSelector:@selector(validateMenuItem:)] && ![(id)target validateMenuItem:item])
        return NO;
    if (![target respondsToSelector:@selector(validateMenuItem:)]
        && [target respondsToSelector:@selector(validateUserInterfaceItem:)] && ![(id)target validateUserInterfaceItem:item])
        return NO;

    return [NSApp sendAction:action to:target from:self];
}

- (void)sendEvent:(NSEvent *_Nonnull)event
{
    if (event.type == NSEventTypeKeyDown && [self performStandardEditCommand:event])
        return;

    if (event.type == NSEventTypeLeftMouseDown) {
        _isTitlebarSession = [self isPointInTitlebar:event.locationInWindow];
    }
    
    [super sendEvent:event];

    auto parent = _parent.tryGetWithCast<WindowImpl>();
    /// This is to detect non-client clicks. This can only be done on Windows... not popups, hence the dynamic_cast.
    if(parent)
    {
        switch(event.type)
        {
            case NSEventTypeLeftMouseDown:
            {
                AvnView* view = parent->View;
                NSPoint windowPoint = [event locationInWindow];
                NSPoint viewPoint = [view convertPoint:windowPoint fromView:nil];
                
                auto targetView = [[self findRootView:view] hitTest: windowPoint];
                if(targetView)
                {
                    auto targetViewClass = [targetView className];
                    if([targetViewClass containsString: @"_NSThemeWidget"])
                        return;
                }
                
                if (!NSPointInRect(viewPoint, view.bounds))
                {
                    auto avnPoint = ToAvnPoint(windowPoint);
                    auto point = [self translateLocalPoint:avnPoint];
                    AvnVector delta = { 0, 0 };

                    parent->BaseEvents->RawMouseEvent(
                        NonClientLeftButtonDown,
                        AvnPointerDeviceType::Mouse,
                        static_cast<uint64>([event timestamp] * 1000),
                        AvnInputModifiersNone,
                        point, delta,
                        [event pressure],
                        0,
                        .0f,
                        .0f,
                        AvnGesturePhaseNone,
                        AvnGesturePhaseNone,
                        delta,
                        false);
                }
                
                if(!_isTransitioningToFullScreen)
                {
                    parent->BringToFront();
                }
            }
            break;

            case NSEventTypeLeftMouseDragged:
            case NSEventTypeMouseMoved:
            case NSEventTypeLeftMouseUp:
            {
                // Usually NSToolbar events are passed natively to AvnView when the mouse is inside the control.
                // When a drag operation started in NSToolbar leaves the control region, the view does not get any 
                // events. We will detect this scenario and pass events ourselves. 
                
                if(!_isTitlebarSession || [self isPointInTitlebar:event.locationInWindow]) 
                    break;

                AvnView* view = parent->View;
                
                if(!view) 
                    break;
                
                if(event.type == NSEventTypeLeftMouseDragged)
                {
                    [view mouseDragged:event];
                }
                else if(event.type == NSEventTypeMouseMoved)
                {
                    [view mouseMoved:event];
                }
                else if(event.type == NSEventTypeLeftMouseUp)
                {
                    [view mouseUp:event];
                }
            }
            break;

            case NSEventTypeMouseEntered:
            case NSEventTypeMouseExited:
            {
                // Only react to our own view's tracking area. Other views in the window (NSThemeFrame,
                // the titlebar, native control hosts) have tracking areas of their own, and macOS 26
                // leaks a stale NSThemeFrame edge area on every resize, so reacting to those would
                // reset the cursor to the arrow in the middle of the content.
                NSTrackingArea* area = event.trackingArea;
                if (area != nil && area.owner != parent->View)
                    break;

                if (event.type == NSEventTypeMouseEntered)
                    parent->UpdateCursor();
                else
                    [[NSCursor arrowCursor] set];
            }
                break;

            default:
                break;
        }
        
        if(event.type == NSEventTypeLeftMouseUp) {
            _isTitlebarSession = NO;
        }
    }
}

- (void)disconnectParent {
    _parent = nullptr;
}

- (id _Nullable) accessibilityFocusedUIElement
{
    auto automationPeer = [self automationPeer];
    if (automationPeer == nullptr || !automationPeer->IsRootProvider())
        return nil;

    auto focusedPeer = automationPeer->RootProvider_GetFocus();
    if (focusedPeer == nullptr)
        return nil;

    return [AvnAccessibilityElement acquire:focusedPeer];
}

- (NSString * _Nullable) accessibilityIdentifier
{
    auto automationPeer = [self automationPeer];
    if (automationPeer == nullptr)
        return nil;

    return GetNSString(automationPeer->GetAutomationId());
}

- (ComPtr<IAvnAutomationPeer>) automationPeer
{
    auto parent = _parent.tryGet();
    if (parent && _automationPeer == nullptr)
    {
        auto peer = parent->BaseEvents->GetAutomationPeer();
        if (peer != nullptr)
        {
            _automationPeer = peer;
            AvnAutomationNode::Bind(_automationPeer, self);
        }
    }

    return _automationPeer;
}

- (void)raiseChildrenChanged
{
    auto parent = _parent.tryGet();
    if(parent)
        [parent->View raiseAccessibilityChildrenChanged];
}

- (void)raiseFocusChanged
{
    id focused = [self accessibilityFocusedUIElement];
    NSAccessibilityPostNotification(focused, NSAccessibilityFocusedUIElementChangedNotification);
}

- (void)raisePropertyChanged:(AvnAutomationProperty)property
{
    switch (property)
    {
        case AutomationPeer_Name:
            NSAccessibilityPostNotification(self, NSAccessibilityTitleChangedNotification);
            break;
        case AutomationPeer_BoundingRectangle:
            NSAccessibilityPostNotification(self, NSAccessibilityMovedNotification);
            NSAccessibilityPostNotification(self, NSAccessibilityResizedNotification);
            break;
        default:
            break;
    }
}

@end

