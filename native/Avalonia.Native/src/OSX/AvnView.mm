//
// Created by Dan Walmsley on 05/05/2022.
// Copyright (c) 2022 Avalonia. All rights reserved.
//

#import <AppKit/AppKit.h>
#import <Carbon/Carbon.h> /* For the TIS functions used to classify the keyboard input source. */
#include "AvnView.h"
#include "automation.h"
#include "AvnString.h"
#import "WindowInterfaces.h"
#import "WindowImpl.h"

@implementation AvnView
{
    ComObjectWeakPtr<TopLevelImpl> _parent;
    NSTrackingArea* _area;
    AvnInputModifiers _modifierState;
    NSEvent* _lastMouseDownEvent;
    AvnPixelSize _lastPixelSize;
    NSObject<IRenderTarget>* _currentRenderTarget;
    AvnPlatformResizeReason _resizeReason;
    NSRect _cursorRect;
    NSMutableAttributedString* _text;
    NSRange _selectedRange;
    NSRange _markedRange;
    NSMutableArray* _accessibilityChildren;
    NSString* _keyboardInputSourceId;
    bool _keyboardInputSourceComposes;
    float _pressure;
    int _pressureStage;
    bool _isPainting;
}

- (void)onClosed
{
    @synchronized (self)
    {
        _parent = nullptr;
    }
}

- (NSEvent*) lastMouseDownEvent
{
    return _lastMouseDownEvent;
}

- (void) updateRenderTarget
{
    if(_currentRenderTarget) {
        AvnPixelSize size { MAX(_lastPixelSize.Width, 1), MAX(_lastPixelSize.Height, 1) };
        [_currentRenderTarget resize:size withScale:static_cast<float>([[self window] backingScaleFactor])];
        [self setNeedsDisplayInRect:[self frame]];
    }
}


-(void) setRenderTarget:(NSObject<IRenderTarget>*)target
{
    if([self layer])
    {
        [self layer].delegate = nil;
    }
    _currentRenderTarget = target;
    auto layer = [target layer];
    [self setLayer: layer];
    [layer setDelegate: self];
    layer.needsDisplayOnBoundsChange = YES;
    [self updateRenderTarget];
}

-(void)displayLayer: (CALayer*)layer
{
    [self updateLayer];
}

-(AvnView*)  initWithParent: (const ComPtr<TopLevelImpl>&) parent
{
    self = [super init];
    [self setWantsLayer:YES];
    [self setLayerContentsPlacement: NSViewLayerContentsPlacementTopLeft];

    [self setCanDrawSubviewsIntoLayer: NO];
    [self setLayerContentsRedrawPolicy: NSViewLayerContentsRedrawDuringViewResize];

    _parent = parent;

    // NSTrackingInVisibleRect makes AppKit follow the visible bounds of the view.
    // Because of this, the tracking area does not need to change on resize.
    // Do not remove and add the area again on each live-resize tick.
    // If you do, AppKit queues synthetic enter and exit events with stale locations.
    // These events corrupt the pointer position after a resize and force it to the top left.
    NSTrackingAreaOptions options = NSTrackingActiveAlways | NSTrackingMouseMoved |
        NSTrackingMouseEnteredAndExited | NSTrackingEnabledDuringMouseDrag | NSTrackingInVisibleRect;
    _area = [[NSTrackingArea alloc] initWithRect:NSZeroRect options:options owner:self userInfo:nullptr];
    [self addTrackingArea:_area];

    _lastPixelSize.Height = 100;
    _lastPixelSize.Width = 100;
    [self registerForDraggedTypes: @[@"public.data", GetAvnCustomDataType()]];

    _modifierState = AvnInputModifiersNone;
    
    _text = [[NSMutableAttributedString alloc] initWithString:@""];
    _markedRange = NSMakeRange(0, 0);
    _selectedRange = NSMakeRange(0, 0);
    
    return self;
}

- (BOOL)isFlipped
{
    return YES;
}

- (BOOL)wantsUpdateLayer
{
    return YES;
}

- (BOOL)isOpaque
{
    return YES;
}

- (BOOL)acceptsFirstResponder
{
    return true;
}

- (BOOL)acceptsFirstMouse:(NSEvent *)event
{
    return true;
}

- (BOOL)canBecomeKeyView
{
    return true;
}

- (void)layout
{
    [super layout];

    // Runs after AppKit has laid out the titlebar and before the window is displayed.
    auto window = _parent.tryGetWithCast<WindowImpl>();
    if (window != nullptr)
    {
        window->UpdateTrafficLightsLayout();
    }
}

-(void)setFrameSize:(NSSize)newSize
{
    [super setFrameSize:newSize];

    auto parent = _parent.tryGet();
    if (parent == nullptr)
    {
        return;
    }

    parent->UpdateCursor();

    auto fsize = [self convertSizeToBacking: [self frame].size];

    if(_lastPixelSize.Width != (int)fsize.width || _lastPixelSize.Height != (int)fsize.height)
    {
        _lastPixelSize.Width = (int)fsize.width;
        _lastPixelSize.Height = (int)fsize.height;
        [self updateRenderTarget];

        auto reason = [self inLiveResize] ? ResizeUser : _resizeReason;

        parent->TopLevelEvents->Resized(FromNSSize(newSize), reason);
    }
}

- (void)updateLayer
{
    AvnInsidePotentialDeadlock deadlock;
    auto parent = _parent.tryGet();
    if (parent == nullptr)
    {
        return;
    }

    auto wasPainting = _isPainting;
    _isPainting = true;
    parent->TopLevelEvents->Paint();
    _isPainting = wasPainting;
}

- (bool)isPainting
{
    return _isPainting;
}

- (void)drawRect:(NSRect)dirtyRect
{
    return;
}

- (AvnPoint) translateLocalPoint:(AvnPoint)pt
{
    pt.Y = [self bounds].size.height - pt.Y;
    return pt;
}

- (void) viewDidChangeBackingProperties
{
    auto fsize = [self convertSizeToBacking: [self frame].size];
    _lastPixelSize.Width = (int)fsize.width;
    _lastPixelSize.Height = (int)fsize.height;
    [self updateRenderTarget];

    auto parent = _parent.tryGet();
    if(parent != nullptr)
    {
        parent->TopLevelEvents->ScalingChanged([[self window] backingScaleFactor]);
    }

    [super viewDidChangeBackingProperties];
}

- (bool) ignoreUserInput:(bool)trigerInputWhenDisabled
{
    auto parent = _parent.tryGet();
    if(parent == nullptr)
    {
        return TRUE;
    }
    
    id<AvnWindowProtocol> parentWindow = nullptr;

    if([[self window] conformsToProtocol:@protocol(AvnWindowProtocol)]){
        parentWindow = (id<AvnWindowProtocol>)[self window];
    }

    if(parentWindow != nullptr && ![parentWindow shouldTryToHandleEvents])
    {
        if(trigerInputWhenDisabled)
        {
            auto windowImpl = _parent.tryGetWithCast<WindowImpl>();
            
            if(windowImpl == nullptr){
                return FALSE;
            }
            
            windowImpl->WindowEvents->GotInputWhenDisabled();
        }

        return TRUE;
    }

    return FALSE;
}

static void ConvertTilt(NSPoint tilt, float* xTilt, float* yTilt)
{
    *xTilt =  tilt.x * 90;
    *yTilt = -tilt.y * 90;
}

static AvnGesturePhase ToAvnGesturePhase(NSEventPhase phase)
{
    if (phase & NSEventPhaseBegan)
        return AvnGesturePhaseBegan;
    if (phase & NSEventPhaseChanged)
        return AvnGesturePhaseChanged;
    if (phase & NSEventPhaseEnded)
        return AvnGesturePhaseEnded;
    if (phase & NSEventPhaseCancelled)
        return AvnGesturePhaseCancelled;
    return AvnGesturePhaseNone;
}

- (void)mouseEvent:(NSEvent *)event withType:(AvnRawMouseEventType) type
{
    bool triggerInputWhenDisabled = type != Move && type != LeaveWindow;

    if([self ignoreUserInput: triggerInputWhenDisabled])
    {
        return;
    }

    // AppKit synthesizes enter and exit events for the tracked geometry.
    // They can have stale locations. Use the current pointer location instead.
    NSPoint eventLocation = event.type == NSEventTypeMouseEntered || event.type == NSEventTypeMouseExited
        ? [[self window] mouseLocationOutsideOfEventStream]
        : [event locationInWindow];

    auto viewLocation = [self convertPoint:NSMakePoint(0, 0) toView:nil];
    
    auto localPoint = NSMakePoint(eventLocation.x - viewLocation.x, viewLocation.y - eventLocation.y);
    
    auto point = ToAvnPoint(localPoint);
    AvnVector delta = { 0, 0};
    AvnGesturePhase phase = AvnGesturePhaseNone;
    AvnGesturePhase momentumPhase = AvnGesturePhaseNone;
    AvnVector rawDelta = { 0, 0};
    bool hasPreciseScrollingDeltas = false;

    if(type == Wheel)
    {
        auto speed = 5;

        if([event hasPreciseScrollingDeltas])
        {
            speed = 50;
            hasPreciseScrollingDeltas = true;
        }

        rawDelta.X = [event scrollingDeltaX];
        rawDelta.Y = [event scrollingDeltaY];
        delta.X = rawDelta.X / speed;
        delta.Y = rawDelta.Y / speed;
        phase = ToAvnGesturePhase([event phase]);
        momentumPhase = ToAvnGesturePhase([event momentumPhase]);
    }
    else if (type == Magnify)
    {
        delta.X = delta.Y = [event magnification];
        phase = ToAvnGesturePhase([event phase]);
    }
    else if (type == Rotate)
    {
        delta.X = delta.Y = [event rotation];
        phase = ToAvnGesturePhase([event phase]);
    }
    else if (type == Swipe)
    {
        delta.X = [event deltaX];
        delta.Y = [event deltaY];
        phase = ToAvnGesturePhase([event phase]);
    }

    float pressure = 0.0f;
    int pressureStage = 0;
    float xTilt = 0.0f;
    float yTilt = 0.0f;
    AvnPointerDeviceType pointerType = AvnPointerDeviceType::Mouse;

    switch (event.type)
    {
        case NSEventTypeLeftMouseDown:
        case NSEventTypeLeftMouseDragged:
        case NSEventTypeRightMouseDown:
        case NSEventTypeRightMouseDragged:
        case NSEventTypeOtherMouseDown:
        case NSEventTypeOtherMouseDragged:
            switch (event.subtype)
            {
                case NSEventSubtypeTabletPoint:
                    pointerType = AvnPointerDeviceType::Pen;
                    pressure = event.pressure;
                    ConvertTilt(event.tilt, &xTilt, &yTilt);
                    break;
                case NSEventSubtypeTabletProximity:
                    pointerType = AvnPointerDeviceType::Pen;
                    pressure = 0.0f;
                    break;
                default:
                    pressure = event.pressure;
                    break;
            }
            break;
        case NSEventTypeLeftMouseUp:
        case NSEventTypeRightMouseUp:
        case NSEventTypeOtherMouseUp:
        case NSEventTypeMouseMoved:
            switch (event.subtype)
            {
                case NSEventSubtypeTabletPoint:
                    pointerType = AvnPointerDeviceType::Pen;
                    pressure = 0.0f;
                    ConvertTilt(event.tilt, &xTilt, &yTilt);
                    break;
                case NSEventSubtypeTabletProximity:
                    pointerType = AvnPointerDeviceType::Pen;
                    pressure = 0.0f;
                    break;
                default:
                    pressure = event.pressure;
                    break;
            }
            break;
        default:
            break;
    }

    // Only the pressure events have a stage and an accurate pressure.
    // During a pressure gesture, the other events report the last known values.
    // Otherwise, the mouse events report their own pressure, and the events without any pressure report 0.
    if (pointerType == AvnPointerDeviceType::Mouse && (event.type == NSEventTypePressure || _pressureStage > 0))
    {
        pressure = _pressure;
        pressureStage = _pressureStage;
    }

    uint64_t timestamp = static_cast<uint64_t>([event timestamp] * 1000);
    auto modifiers = [self getModifiers:[event modifierFlags]];

    if(type != Move ||
            (
                    [self window] != nil &&
                            (
                                    [[self window] firstResponder] == nil
                                            || ![[[self window] firstResponder] isKindOfClass: [NSView class]]
                            )
            )
            )
    {
        auto windowBase = _parent.tryGetWithCast<WindowBaseImpl>();
        
        if(windowBase != nullptr){
            auto parent = windowBase->Parent.tryGet();
            
            if(parent != nullptr){
                auto parentWindow = parent->Window;
                
                if(parentWindow != nullptr)
                    [parentWindow makeFirstResponder:parent->View];
            }
        } else{
            [self becomeFirstResponder];
        }
    }

    if([self hasMarkedText] &&
       (type == LeftButtonDown || type == RightButtonDown || type == MiddleButtonDown ||
        type == XButton1Down || type == XButton2Down) &&
       [self inputContext] != nil)
    {
        [[self inputContext] handleEvent:event];
    }

    auto parent = _parent.tryGet();
    if(parent != nullptr)
    {
        parent->TopLevelEvents->RawMouseEvent(type, pointerType, timestamp, modifiers, point, delta, pressure, pressureStage, xTilt, yTilt, phase, momentumPhase, rawDelta, hasPreciseScrollingDeltas);
    }

    // This handler is shared by all mouse event types. Only real mouse-moved
    // events must continue up the responder chain as mouseMoved:
    if (event.type == NSEventTypeMouseMoved)
        [super mouseMoved:event];
}

- (BOOL) resignFirstResponder
{
    auto window = [self window];
    if (window != nullptr && window.keyWindow)
    {
        [self onLostFocus];
    }
    
    return YES;
}

- (void)viewWillMoveToWindow:(NSWindow *)newWindow
{
    auto oldWindow = [self window];
    if (oldWindow == newWindow)
    {
        // viewWillMoveToWindow can be called with the same window when the view hierarchy changes
        return;
    }

    if (oldWindow != nullptr)
    {
        [[NSNotificationCenter defaultCenter]
            removeObserver:self
            name:@"NSWindowDidResignKeyNotification"
            object: oldWindow];
    }

    if (newWindow != nullptr)
    {
        [[NSNotificationCenter defaultCenter]
            addObserver:self
            selector:@selector(windowDidResignKey:)
            name:@"NSWindowDidResignKeyNotification"
            object: newWindow];
    }
}

- (void)windowDidResignKey:(NSNotification*)notification
{
    auto window = [self window];
    if (window != nullptr && notification.object == window && [window firstResponder] == self)
    {
        [self onLostFocus];
    }
}

- (void)onLostFocus
{
    auto parent = _parent.tryGet();
    if (parent)
        parent->TopLevelEvents->LostFocus();
}

- (void)mouseMoved:(NSEvent *)event
{
    [self mouseEvent:event withType:Move];
}

- (void)mouseDown:(NSEvent *)event
{
    _lastMouseDownEvent = event;
    [self mouseEvent:event withType:LeftButtonDown];
}

- (void)otherMouseDown:(NSEvent *)event
{
    _lastMouseDownEvent = event;

    switch(event.buttonNumber)
    {
        case 2:
            [self mouseEvent:event withType:MiddleButtonDown];
            break;
        case 3:
            [self mouseEvent:event withType:XButton1Down];
            break;
        case 4:
            [self mouseEvent:event withType:XButton2Down];
            break;

        default:
            break;
    }
}

- (void)rightMouseDown:(NSEvent *)event
{
    _lastMouseDownEvent = event;
    [self mouseEvent:event withType:RightButtonDown];
}

- (void)mouseUp:(NSEvent *)event
{
    [self mouseEvent:event withType:LeftButtonUp];
}

- (void)otherMouseUp:(NSEvent *)event
{
    switch(event.buttonNumber)
    {
        case 2:
            [self mouseEvent:event withType:MiddleButtonUp];
            break;
        case 3:
            [self mouseEvent:event withType:XButton1Up];
            break;
        case 4:
            [self mouseEvent:event withType:XButton2Up];
            break;

        default:
            break;
    }
}

- (void)rightMouseUp:(NSEvent *)event
{
    [self mouseEvent:event withType:RightButtonUp];
}

- (void)mouseDragged:(NSEvent *)event
{
    [self mouseEvent:event withType:Move];
    [super mouseDragged:event];
}

- (void)otherMouseDragged:(NSEvent *)event
{
    [self mouseEvent:event withType:Move];
    [super otherMouseDragged:event];
}

- (void)rightMouseDragged:(NSEvent *)event
{
    [self mouseEvent:event withType:Move];
    [super rightMouseDragged:event];
}

- (void)scrollWheel:(NSEvent *)event
{
    [self mouseEvent:event withType:Wheel];
    [super scrollWheel:event];
}

- (void)magnifyWithEvent:(NSEvent *)event
{
    [self mouseEvent:event withType:Magnify];
    [super magnifyWithEvent:event];
}

- (void)rotateWithEvent:(NSEvent *)event
{
    [self mouseEvent:event withType:Rotate];
    [super rotateWithEvent:event];
}

- (void)swipeWithEvent:(NSEvent *)event
{
    [self mouseEvent:event withType:Swipe];
    [super swipeWithEvent:event];
}

- (void)smartMagnifyWithEvent:(NSEvent *)event
{
    [self mouseEvent:event withType:SmartMagnify];
    [super smartMagnifyWithEvent:event];
}

- (void)quickLookWithEvent:(NSEvent *)event
{
    [self mouseEvent:event withType:QuickLook];
    [super quickLookWithEvent:event];
}

- (void)pressureChangeWithEvent:(NSEvent *)event
{
    _pressure = event.pressure;
    _pressureStage = (int)event.stage;

    // A change of pressure is reported as a move (this is also how the pressure of a pen is reported)
    [self mouseEvent:event withType:Move];
    [super pressureChangeWithEvent:event];
}

- (void)mouseEntered:(NSEvent *)event
{
    // If the pointer is not inside the view, the enter event is false. Ignore it.
    NSPoint location = [self convertPoint:[[self window] mouseLocationOutsideOfEventStream] fromView:nil];
    if (NSPointInRect(location, self.bounds))
        [self mouseEvent:event withType:Move];
    [super mouseEntered:event];
}

- (void)mouseExited:(NSEvent *)event
{
    [self mouseEvent:event withType:LeaveWindow];
    [super mouseExited:event];
}

- (void) keyboardEvent: (NSEvent *) event withType: (AvnRawKeyEventType)type
{
    auto parent = _parent.tryGet();
    if([self ignoreUserInput: false] || parent == nullptr)
    {
        return;
    }

    auto scanCode = [event keyCode];
    auto key = VirtualKeyFromScanCode(scanCode, [event modifierFlags]);
    auto physicalKey = PhysicalKeyFromScanCode(scanCode);
    auto keySymbol = KeySymbolFromScanCode(scanCode, [event modifierFlags]);
    auto keySymbolUtf8 = keySymbol == nullptr ? nullptr : [keySymbol UTF8String];
    
    auto timestamp = static_cast<uint64_t>([event timestamp] * 1000);
    auto modifiers = [self getModifiers:[event modifierFlags]];

    AvnKeyEventInfo info = {};
    info.HasNativeKeyCode = true;
    info.NativeKeyCode = [event keyCode];
    info.NativeModifiers = [event modifierFlags];

    // Also called from flagsChanged:, where reading the event's characters throws
    parent->TopLevelEvents->RawKeyEvent(type, timestamp, modifiers, key, physicalKey, keySymbolUtf8,
                                        nullptr, nullptr, info);
}

- (void)setModifiers:(NSEventModifierFlags)modifierFlags
{
    _modifierState = [self getModifiers:modifierFlags];
}

- (void)flagsChanged:(NSEvent *)event
{
    auto newModifierState = [self getModifiers:[event modifierFlags]];

    bool isAltCurrentlyPressed = (_modifierState & Alt) == Alt;
    bool isControlCurrentlyPressed = (_modifierState & Control) == Control;
    bool isShiftCurrentlyPressed = (_modifierState & Shift) == Shift;
    bool isCommandCurrentlyPressed = (_modifierState & Windows) == Windows;

    bool isAltPressed = (newModifierState & Alt) == Alt;
    bool isControlPressed = (newModifierState & Control) == Control;
    bool isShiftPressed = (newModifierState & Shift) == Shift;
    bool isCommandPressed = (newModifierState & Windows) == Windows;

    if (isAltPressed && !isAltCurrentlyPressed)
    {
        [self keyboardEvent:event withType:KeyDown];
    }
    else if (isAltCurrentlyPressed && !isAltPressed)
    {
        [self keyboardEvent:event withType:KeyUp];
    }

    if (isControlPressed && !isControlCurrentlyPressed)
    {
        [self keyboardEvent:event withType:KeyDown];
    }
    else if (isControlCurrentlyPressed && !isControlPressed)
    {
        [self keyboardEvent:event withType:KeyUp];
    }

    if (isShiftPressed && !isShiftCurrentlyPressed)
    {
        [self keyboardEvent:event withType:KeyDown];
    }
    else if(isShiftCurrentlyPressed && !isShiftPressed)
    {
        [self keyboardEvent:event withType:KeyUp];
    }

    if(isCommandPressed && !isCommandCurrentlyPressed)
    {
        [self keyboardEvent:event withType:KeyDown];
    }
    else if(isCommandCurrentlyPressed && ! isCommandPressed)
    {
        [self keyboardEvent:event withType:KeyUp];
    }

    _modifierState = newModifierState;

    [[self inputContext] handleEvent:event];
    [super flagsChanged:event];
}

// The input mode an input method uses for direct alphanumeric typing. In this mode the input
// method passes keys straight through instead of composing, so keys must not be masked.
static CFStringRef const AlphanumericInputModeId = CFSTR("com.apple.inputmethod.Roman");

static bool InputSourceComposes(TISInputSourceRef source)
{
    // A plain keyboard layout never composes. Dead keys are not driven by the input source, they
    // show up as a composition in progress and are covered by hasMarkedText.
    auto type = static_cast<CFStringRef>(TISGetInputSourceProperty(source, kTISPropertyInputSourceType));

    if(type == nullptr || CFEqual(type, kTISTypeKeyboardLayout))
    {
        return false;
    }

    auto mode = static_cast<CFStringRef>(TISGetInputSourceProperty(source, kTISPropertyInputModeID));

    return mode == nullptr || !CFEqual(mode, AlphanumericInputModeId);
}

// Whether this keystroke could be the one that starts a composition. Only a key that produces a
// printable character can, and masking any of the others would stop controls like TextBox from
// reacting to them at all.
static bool CanStartComposition(NSString* keySymbol, NSEventModifierFlags modifierFlags)
{
    // No symbol at all: the arrows, the function keys, Home, End and friends.
    if(keySymbol == nullptr || [keySymbol length] == 0)
    {
        return false;
    }

    // KeySymbolFromScanCode deliberately reports the control character for Backspace, Enter, Tab
    // and Escape, and Forward Delete reports DEL (0x7F), so a symbol alone does not mean the key
    // produces text. Those keys edit or cancel, they never start a composition.
    auto firstChar = [keySymbol characterAtIndex:0];

    if(firstChar < 0x20 || firstChar == 0x7F)
    {
        return false;
    }

    // Command and Control combinations are shortcuts, which an input method does not consume.
    return (modifierFlags & (NSEventModifierFlagCommand | NSEventModifierFlagControl)) == 0;
}

// Returns true when the input source with the given id is an input method that can start a
// composition, as opposed to a plain keyboard layout or an input method in alphanumeric mode.
static bool KeyboardInputSourceComposes(NSString* sourceId)
{
    NSDictionary* filter = @{ (__bridge NSString*)kTISPropertyInputSourceID: sourceId };

    // Include every installed source, not just the enabled ones: an input method mode can be
    // selected without being listed as enabled, and failing to find it would classify a
    // composing input method as a plain layout.
    auto sources = TISCreateInputSourceList((__bridge CFDictionaryRef)filter, true);

    if(sources == nullptr)
    {
        return false;
    }

    auto composes = CFArrayGetCount(sources) > 0 &&
        InputSourceComposes((TISInputSourceRef)CFArrayGetValueAtIndex(sources, 0));

    CFRelease(sources);

    return composes;
}

// Whether the currently selected keyboard input source is a composing input method. The result
// is cached per input source id, since this is queried for every key down.
- (bool)isComposingInputSourceSelected
{
    auto inputContext = [self inputContext];

    if(inputContext == nullptr)
    {
        return false;
    }

    NSString* sourceId = [inputContext selectedKeyboardInputSource];

    if(sourceId == nullptr)
    {
        return false;
    }

    if(![sourceId isEqualToString:_keyboardInputSourceId])
    {
        _keyboardInputSourceId = sourceId;
        _keyboardInputSourceComposes = KeyboardInputSourceComposes(sourceId);
    }

    return _keyboardInputSourceComposes;
}

- (void)keyDown:(NSEvent *)event
{
    auto parent = _parent.tryGet();
    if([self ignoreUserInput: false] || parent == nullptr)
    {
        return;
    }

    auto timestamp = static_cast<uint64_t>([event timestamp] * 1000);

    auto scanCode = [event keyCode];
    auto physicalKey = PhysicalKeyFromScanCode(scanCode);
    auto keySymbol = KeySymbolFromScanCode(scanCode, [event modifierFlags]);
    auto keySymbolUtf8 = keySymbol == nullptr ? nullptr : [keySymbol UTF8String];

    auto modifiers = [self getModifiers:[event modifierFlags]];

    // The keystroke belongs to the input method when a composition is already in progress, since
    // it then selects a candidate, commits or cancels it. It also belongs to the input method
    // when a character key is typed into a text input client while a composing input method is
    // selected, because that keystroke may be the one that starts the composition and we cannot
    // know that before the input context has seen it.
    //
    // In both cases mask the key the way Win32 reports VK_PROCESSKEY, so that user code still
    // observes a KeyDown but no KeyGesture can match it. The physical key and the key symbol
    // keep their real values, so the underlying key remains recoverable.
    //
    // Both cases require an active client: without one the input context is never consulted, so
    // marked text left over from a composition that lost its client mid-way must not mask keys.
    auto imeProcessed = parent->InputMethod->IsActive() &&
        ([self hasMarkedText] ||
         (CanStartComposition(keySymbol, [event modifierFlags]) &&
          [self isComposingInputSourceSelected]));

    auto key = imeProcessed
        ? AvnKeyImeProcessed
        : VirtualKeyFromScanCode(scanCode, [event modifierFlags]);

    // A KeyDown is always raised before the input context sees the event, otherwise the
    // input context silently consumes printable keys (space, letters, digits) and user code
    // never gets a chance to react to them.
    auto characters = [event characters];
    ComPtr<IAvnString> keyText;
    if ([characters length] != 0)
        keyText = CreateAvnString(characters);
    // Option counts as Alt here, so a terminal can use it as a Meta key
    auto alternateSymbol = KeySymbolFromScanCode(scanCode, [event modifierFlags] & ~NSEventModifierFlagOption, true);
    ComPtr<IAvnString> alternateKeyText;
    if (alternateSymbol != nullptr)
        alternateKeyText = CreateAvnString(alternateSymbol);

    AvnKeyEventInfo info = {};
    info.HasConsumedModifiers = ConsumedModifiersFromScanCode(scanCode, [event modifierFlags], &info.ConsumedModifiers);
    info.HasNativeKeyCode = true;
    info.NativeKeyCode = scanCode;
    info.NativeModifiers = [event modifierFlags];

    auto handled = parent->TopLevelEvents->RawKeyEvent(KeyDown, timestamp, modifiers, key, physicalKey, keySymbolUtf8,
                                                       keyText, alternateKeyText, info);

    if(handled)
    {
        // User code has handled the event, so no text may be produced from it.
        return;
    }

    if(parent->InputMethod->IsActive())
    {
        // Let the input context produce the text or drive the composition.
        [[self inputContext] handleEvent:event];
    }
    else if(keySymbol != nullptr && key != AvnKeyEnter)
    {
        parent->TopLevelEvents->RawTextInputEvent(timestamp, keySymbolUtf8);
    }
}

- (void)keyUp:(NSEvent *)event
{
    [self keyboardEvent:event withType:KeyUp];
    [super keyUp:event];
}

- (void) doCommandBySelector:(SEL)selector{
    // -keyDown: already raised a KeyDown for this event before handing it to the input
    // context, so nothing is left to do here. The method still has to be implemented:
    // falling back to NSResponder would perform the default action and emit a system beep.
}

- (AvnInputModifiers)getModifiers:(NSEventModifierFlags)mod
{
    unsigned int rv = 0;

    if (mod & NSEventModifierFlagControl)
        rv |= Control;
    if (mod & NSEventModifierFlagShift)
        rv |= Shift;
    if (mod & NSEventModifierFlagOption)
        rv |= Alt;
    if (mod & NSEventModifierFlagCommand)
        rv |= Windows;

    NSUInteger pressedButtons = [NSEvent pressedMouseButtons];
        
    if (pressedButtons & (1 << 0))  // Left mouse button
        rv |= LeftMouseButton;
    if (pressedButtons & (1 << 1))  // Right mouse button
        rv |= RightMouseButton;
    if (pressedButtons & (1 << 2))  // Middle mouse button
        rv |= MiddleMouseButton;
    if (pressedButtons & (1 << 3))  // X1 button
        rv |= XButton1MouseButton;
    if (pressedButtons & (1 << 4))  // X2 button
        rv |= XButton2MouseButton;

    return (AvnInputModifiers)rv;
}

// A structured client owns the document AppKit edits: text, selection, marked range and geometry are
// read from it on demand, in one index space. A legacy client is answered from the mirrored _text.
- (IAvnTextInputMethodClient*) structuredClient
{
    auto parent = _parent.tryGet();

    if(parent == nullptr || !parent->InputMethod->IsActive())
    {
        return nullptr;
    }

    auto& client = parent->InputMethod->Client;

    return client->IsStructured() ? client._microcom_get() : nullptr;
}

- (NSUInteger)documentLength
{
    if(auto client = [self structuredClient])
    {
        return (NSUInteger)MAX(0, client->GetDocumentLength());
    }

    return _text.length;
}

static int ToReplacementStart(NSRange range)
{
    return range.location == NSNotFound ? -1 : (int)range.location;
}

// Clamps a range so that it can never be used to index outside of the document.
// Ranges reaching us from AppKit or from the managed side are not guaranteed to be valid.
- (NSRange)clampRangeToText:(NSRange)range
{
    if (range.location == NSNotFound)
        return NSMakeRange(NSNotFound, 0);

    NSUInteger length = [self documentLength];

    if (range.location > length)
        return NSMakeRange(length, 0);

    // Avoids the overflow of location + length that a plain bounds check would have.
    return NSMakeRange(range.location, MIN(range.length, length - range.location));
}

- (BOOL)hasMarkedText
{
    NSRange marked = [self markedRange];

    return marked.location != NSNotFound && marked.length > 0;
}

- (NSRange)markedRange
{
    if(auto client = [self structuredClient])
    {
        int start = -1, length = 0;
        client->GetMarkedRange(&start, &length);

        return start < 0 || length <= 0 ? NSMakeRange(NSNotFound, 0) : NSMakeRange((NSUInteger)start, (NSUInteger)length);
    }

    // From the docs: returns {NSNotFound, 0} if there is no marked range.
    if (_markedRange.location == NSNotFound || _markedRange.length == 0)
        return NSMakeRange(NSNotFound, 0);

    // The preedit isn't necessarily part of the surrounding text we got from the managed side,
    // so only the location is clamped here. An overlong length is handled by
    // attributedSubstringForProposedRange:actualRange:, as the docs require.
    return NSMakeRange(MIN(_markedRange.location, _text.length), _markedRange.length);
}

- (NSRange)selectedRange
{
    if(auto client = [self structuredClient])
    {
        int start = 0, length = 0;
        client->GetSelectedRange(&start, &length);

        return NSMakeRange((NSUInteger)MAX(0, start), (NSUInteger)MAX(0, length));
    }

    return [self clampRangeToText:_selectedRange];
}

- (void)setMarkedText:(id)string selectedRange:(NSRange)selectedRange replacementRange:(NSRange)replacementRange
{
    NSString* markedText;

    if([string isKindOfClass:[NSAttributedString class]])
    {
        markedText = [string string];
    }
    else
    {
        markedText = (NSString*) string;
    }

    if (markedText == nil)
    {
        markedText = @"";
    }

    // The client applies the replacement range itself, so an empty replacement inserts at its location
    // rather than deleting a character, and the selection inside the marked text keeps its length.
    if(auto client = [self structuredClient])
    {
        const char* utf8MarkedText = [markedText UTF8String];
        client->SetMarkedText((char*)(utf8MarkedText != nullptr ? utf8MarkedText : ""),
                              selectedRange.location == NSNotFound ? (int)[markedText length] : (int)selectedRange.location,
                              selectedRange.location == NSNotFound ? 0 : (int)selectedRange.length,
                              ToReplacementStart(replacementRange), (int)replacementRange.length);
        return;
    }

    auto parent = _parent.tryGet();

    // Delete any replaced range
    auto finalReplacementRange = [self clampRangeToText:replacementRange];

    if (finalReplacementRange.location != NSNotFound && parent != nullptr && parent->InputMethod->IsActive())
    {
        parent->InputMethod->Client->SelectInSurroundingText((int)finalReplacementRange.location, (int)(finalReplacementRange.location + finalReplacementRange.length));
        uint64_t timestamp = static_cast<uint64_t>([NSDate timeIntervalSinceReferenceDate] * 1000);
        // Synthesized events: no native data
        AvnKeyEventInfo info = {};
        parent->TopLevelEvents->RawKeyEvent(KeyDown, timestamp, AvnInputModifiersNone, AvnKeyBack, AvnPhysicalKeyNone, "\b",
                                            nullptr, nullptr, info);
        parent->TopLevelEvents->RawKeyEvent(KeyUp, timestamp, AvnInputModifiersNone, AvnKeyBack, AvnPhysicalKeyNone, "\b",
                                            nullptr, nullptr, info);
    }

    auto markedLocation = [self selectedRange].location;

    _markedRange = NSMakeRange(markedLocation == NSNotFound ? 0 : markedLocation, [markedText length]);

    if (parent != nullptr && parent->InputMethod->IsActive())
    {
        const char* utf8MarkedText = [markedText UTF8String];
        parent->InputMethod->Client->SetPreeditText((char*)(utf8MarkedText != nullptr ? utf8MarkedText : ""));
    }
}

- (void)unmarkText
{
    // Ends the composition and keeps its text, which is all unmarkText asks for.
    if(auto client = [self structuredClient])
    {
        client->UnmarkText();
        return;
    }

    auto parent = _parent.tryGet();
    if(parent != nullptr && parent->InputMethod->IsActive()){
        parent->InputMethod->Client->SetPreeditText(nullptr);
    }

    auto selectionLocation = [self selectedRange].location;

    _markedRange = NSMakeRange(selectionLocation == NSNotFound ? 0 : selectionLocation, 0);

    if([self inputContext]) {
        [[self inputContext] discardMarkedText];
    }
}

- (NSArray<NSString *> *)validAttributesForMarkedText
{
    return [NSArray new];
}

- (NSAttributedString *)attributedSubstringForProposedRange:(NSRange)range actualRange:(NSRangePointer)actualRange
{
    // From the docs: an implementation of this method should be prepared for aRange to be out of bounds.
    // In this case, you should return the intersection of the document's range and aRange.
    // If the location of aRange is completely outside of the document's range, return nil.
    // actualRange is an out parameter: it is uninitialized on entry and must only be written to.
    NSRange docRange = NSMakeRange(0, [self documentLength]);
    NSRange finalRange = NSIntersectionRange(range, docRange);

    if (finalRange.length == 0)
    {
        if (actualRange) {
            *actualRange = NSMakeRange(NSNotFound, 0);
        }

        return nil;
    }

    if (actualRange) {
        *actualRange = finalRange;
    }

    if(auto client = [self structuredClient])
    {
        NSString* text = GetNSString(client->GetText((int)finalRange.location, (int)finalRange.length));

        return [[NSAttributedString alloc] initWithString:text != nil ? text : @""];
    }

    return [_text attributedSubstringFromRange:finalRange];
}

- (void)insertText:(id)string replacementRange:(NSRange)replacementRange
{
    auto parent = _parent.tryGet();
    if(parent == nullptr){
        return;
    }

    NSString* text;

    if([string isKindOfClass:[NSAttributedString class]])
    {
        text = [string string];
    }
    else
    {
        text = (NSString*) string;
    }

    if (text == nil)
    {
        text = @"";
    }

    // A composition commit or a replacement is applied in place; anything else is typed text.
    if(auto client = [self structuredClient])
    {
        const char* utf8Text = [text UTF8String];

        if(client->InsertText((char*)(utf8Text != nullptr ? utf8Text : ""),
                              ToReplacementStart(replacementRange), (int)replacementRange.length) != 0)
        {
            return;
        }

        uint64_t timestamp = static_cast<uint64_t>([NSDate timeIntervalSinceReferenceDate] * 1000);
        parent->TopLevelEvents->RawTextInputEvent(timestamp, utf8Text != nullptr ? utf8Text : "");
        return;
    }

    auto finalReplacementRange = [self clampRangeToText:replacementRange];

    if (finalReplacementRange.location != NSNotFound &&
        ![self hasMarkedText] &&
        parent->InputMethod->IsActive())
    {
        parent->InputMethod->Client->SelectInSurroundingText((int)finalReplacementRange.location, (int)(finalReplacementRange.location + finalReplacementRange.length));
    }

    [self unmarkText];

    uint64_t timestamp = static_cast<uint64_t>([NSDate timeIntervalSinceReferenceDate] * 1000);

    const char* utf8Text = [text UTF8String];

    parent->TopLevelEvents->RawTextInputEvent(timestamp, utf8Text != nullptr ? utf8Text : "");
}

- (NSUInteger)characterIndexForPoint:(NSPoint)point
{
    auto client = [self structuredClient];

    if(client == nullptr || [self window] == nil){
        return NSNotFound;
    }

    // point is in screen coordinates; the client works in top level coordinates, which are this
    // flipped view's own coordinates.
    NSPoint windowPoint = [[self window] convertPointFromScreen:point];
    NSPoint viewPoint = [self convertPoint:windowPoint fromView:nil];
    AvnPoint topLevelPoint = { viewPoint.x, viewPoint.y };

    int index = client->GetCharacterIndexFromPoint(topLevelPoint);

    return index < 0 ? NSNotFound : (NSUInteger)index;
}

- (NSRect)firstRectForCharacterRange:(NSRange)range actualRange:(NSRangePointer)actualRange
{
    // actualRange is an out parameter: it is uninitialized on entry and must only be written to.
    // We only ever report a single rect, so the requested range is echoed back clamped to the document.
    if (actualRange) {
        *actualRange = [self clampRangeToText:range];
    }

    auto parent = _parent.tryGet();
    if(parent == nullptr || !parent->InputMethod->IsActive()){
        return NSZeroRect;
    }

    auto client = [self structuredClient];
    NSRange clamped = [self clampRangeToText:range];

    if(client == nullptr || clamped.location == NSNotFound || [self window] == nil){
        return _cursorRect;
    }

    AvnRect avnRect = {};
    int actualStart = (int)clamped.location, actualLength = 0;
    client->GetFirstRectForRange((int)clamped.location, (int)clamped.length, &avnRect, &actualStart, &actualLength);

    if (actualRange) {
        *actualRange = NSMakeRange((NSUInteger)MAX(0, actualStart), (NSUInteger)MAX(0, actualLength));
    }

    if(avnRect.Height <= 0){
        // No geometry for that range: the caret rect keeps the candidate window near the text instead
        // of parking it at the origin.
        return _cursorRect;
    }

    // avnRect is in top level coordinates, Y down; the screen is Y up.
    NSRect rect = ToNSRect(avnRect);
    NSRect viewRectOnScreen = [[self window] convertRectToScreen:[self convertRect:self.bounds toView:nil]];

    return NSMakeRect(viewRectOnScreen.origin.x + rect.origin.x,
                      viewRectOnScreen.origin.y + self.frame.size.height - rect.origin.y - rect.size.height,
                      rect.size.width, rect.size.height);
}

- (NSDragOperation)triggerAvnDragEvent: (AvnDragEventType) type info: (id <NSDraggingInfo>)info
{
    NSPoint eventLocation = [info draggingLocation];
    auto viewLocation = [self convertPoint:NSMakePoint(0, 0) toView:nil];
    auto localPoint = NSMakePoint(eventLocation.x - viewLocation.x, viewLocation.y - eventLocation.y);
    auto point = ToAvnPoint(localPoint);
    auto modifiers = [self getModifiers:[[NSApp currentEvent] modifierFlags]];
    NSDragOperation nsop = [info draggingSourceOperationMask];

    auto effects = ConvertDragDropEffects(nsop);
    auto parent = _parent.tryGet();
    if (!parent)
      return NSDragOperationNone;
    int reffects = (int)parent->TopLevelEvents
            ->DragEvent(type, point, modifiers, effects,
                    CreateClipboard([info draggingPasteboard]),
                    GetAvnDataObjectHandleFromDraggingInfo(info));

    NSDragOperation ret = static_cast<NSDragOperation>(0);

    // Ensure that the managed part didn't add any new effects
    reffects = (int)effects & reffects;

    // OSX requires exactly one operation
    if((reffects & (int)AvnDragDropEffects::Copy) != 0)
        ret = NSDragOperationCopy;
    else if((reffects & (int)AvnDragDropEffects::Move) != 0)
        ret = NSDragOperationMove;
    else if((reffects & (int)AvnDragDropEffects::Link) != 0)
        ret = NSDragOperationLink;
    if(ret == 0)
        ret = NSDragOperationNone;
    return ret;
}

- (NSDragOperation)draggingEntered:(id <NSDraggingInfo>)sender
{
    return [self triggerAvnDragEvent: AvnDragEventType::Enter info:sender];
}

- (NSDragOperation)draggingUpdated:(id <NSDraggingInfo>)sender
{
    return [self triggerAvnDragEvent: AvnDragEventType::Over info:sender];
}

- (void)draggingExited:(id <NSDraggingInfo>)sender
{
    [self triggerAvnDragEvent: AvnDragEventType::Leave info:sender];
}

- (BOOL)prepareForDragOperation:(id <NSDraggingInfo>)sender
{
    return [self triggerAvnDragEvent: AvnDragEventType::Over info:sender] != NSDragOperationNone;
}

- (BOOL)performDragOperation:(id <NSDraggingInfo>)sender
{
    return [self triggerAvnDragEvent: AvnDragEventType::Drop info:sender] != NSDragOperationNone;
}

- (void)concludeDragOperation:(nullable id <NSDraggingInfo>)sender
{

}

- (AvnPlatformResizeReason)getResizeReason
{
    return _resizeReason;
}

- (void)setResizeReason:(AvnPlatformResizeReason)reason
{
    _resizeReason = reason;
}

- (NSArray *)accessibilityChildren
{
    if (_accessibilityChildren == nil)
        [self recalculateAccessibiltyChildren];
    return _accessibilityChildren;
}

- (id _Nullable) accessibilityHitTest:(NSPoint)point
{
    if (![[self window] isKindOfClass:[AvnWindow class]])
        return self;

    auto window = (AvnWindow*)[self window];
    auto peer = [window automationPeer];

    if (peer == nullptr || !peer->IsRootProvider())
        return nil;

    auto clientPoint = [window convertPointFromScreen:point];
    auto localPoint = [self translateLocalPoint:ToAvnPoint(clientPoint)];
    auto hit = peer->RootProvider_GetPeerFromPoint(localPoint);
    return [AvnAccessibilityElement acquire:hit];
}

- (void)raiseAccessibilityChildrenChanged
{
    auto changed = _accessibilityChildren ? [NSMutableSet setWithArray:_accessibilityChildren] : [NSMutableSet set];

    [self recalculateAccessibiltyChildren];

    if (_accessibilityChildren)
        [changed addObjectsFromArray:_accessibilityChildren];

    NSAccessibilityPostNotificationWithUserInfo(
        self,
        NSAccessibilityLayoutChangedNotification,
        @{ NSAccessibilityUIElementsKey: [changed allObjects]});
}

- (void)recalculateAccessibiltyChildren
{
    _accessibilityChildren = [[NSMutableArray alloc] init];

    if (![[self window] isKindOfClass:[AvnWindow class]])
    {
        return;
    }

    // The accessibility children of the Window are exposed as children
    // of the AvnView.
    auto window = (AvnWindow*)[self window];
    auto peer = [window automationPeer];
    if (peer == nullptr)
    {
        return;
    }
    auto childPeers = peer->GetChildren();
    auto childCount = childPeers != nullptr ? childPeers->GetCount() : 0;

    if (childCount > 0)
    {
        for (int i = 0; i < childCount; ++i)
        {
            ComPtr<IAvnAutomationPeer> child;

            if (childPeers->Get(i, child) == S_OK)
            {
                id element = [AvnAccessibilityElement acquireChild:child];
                [_accessibilityChildren addObject:element];
            }
        }
    }
}

- (void) setText:(NSString *)text{
    [[_text mutableString] setString:text != nil ? text : @""];

    // The document changed, so the stored ranges can now point outside of it.
    _selectedRange = [self clampRangeToText:_selectedRange];

    if (_markedRange.location != NSNotFound)
    {
        _markedRange = NSMakeRange(MIN(_markedRange.location, _text.length), _markedRange.length);
    }
}

- (void) setSelection:(int)start :(int)end{
    if (end < start)
    {
        auto temp = start;
        start = end;
        end = temp;
    }

    auto length = (int)_text.length;

    start = MAX(0, MIN(start, length));
    end = MAX(start, MIN(end, length));

    _selectedRange = NSMakeRange((NSUInteger)start, (NSUInteger)(end - start));
}

- (void) resetInputMethod{
    auto parent = _parent.tryGet();

    // The composition text stays in the document; only the marking is dropped.
    if(auto client = [self structuredClient]){
        client->UnmarkText();
    } else if(parent != nullptr && parent->InputMethod->IsActive()){
        parent->InputMethod->Client->SetPreeditText(nullptr);
    }

    _markedRange = NSMakeRange(_selectedRange.location, 0);

    if([self inputContext]) {
        [[self inputContext] discardMarkedText];
    }
}

- (void) setCursorRect:(AvnRect)rect{
    NSRect cursorRect = ToNSRect(rect);
    NSRect windowRectOnScreen = [[self window] convertRectToScreen:self.frame];
    
    windowRectOnScreen.size = cursorRect.size;
    windowRectOnScreen.origin = NSMakePoint(windowRectOnScreen.origin.x + cursorRect.origin.x, windowRectOnScreen.origin.y + self.frame.size.height - cursorRect.origin.y - cursorRect.size.height);
    
    _cursorRect = windowRectOnScreen;
    
    if([self inputContext]) {
        [[self inputContext] invalidateCharacterCoordinates];
    }
}

@end
