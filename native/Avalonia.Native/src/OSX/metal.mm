#import <AppKit/AppKit.h>
#import <Metal/Metal.h>
#import <QuartzCore/QuartzCore.h>
#include "common.h"
#include "rendertarget.h"
#include "AvnView.h"
#import "crapium.h"


class API_AVAILABLE(macos(12.0)) AvnMTLSharedEvent : public ComSingleObject<IAvnMTLSharedEvent, &IID_IAvnMTLSharedEvent>
{
    id<MTLSharedEvent> _event;
public:
    
    AvnMTLSharedEvent(id<MTLSharedEvent> ev) : _event(ev)
    {
        
    }
    
    FORWARD_IUNKNOWN()
    
    id<MTLSharedEvent> GetEvent()
    {
        return _event;
    }
    
    void *GetNativeHandle() override {
        return (__bridge void*)_event;
    }
    
    bool Wait(uint64_t value, uint64_t timeoutMS) override {
        return MtlSharedEventWaitUntilSignaledValueHack(_event, value, timeoutMS);
    }
    
    void SetSignaledValue(uint64_t value) override {
        _event.signaledValue = value;
    }
    
    uint64_t GetSignaledValue() override {
        return _event.signaledValue;
    }
};


class AvnMetalTexture : public ComSingleObject<IAvnMetalTexture, &IID_IAvnMetalTexture>
{
    id<MTLTexture> _texture;
public:
    FORWARD_IUNKNOWN()
    AvnMetalTexture(id<MTLTexture> texture) : _texture(texture)
    {
        
    }
    void *GetNativeHandle() override
    {
        return (__bridge void*)_texture;
    }
    
    int GetWidth() override
    {
        return (int)_texture.width;
    }
    
    int GetHeight() override
    {
        return (int)_texture.height;
    }
    
    int GetSampleCount() override
    {
        return (int)_texture.sampleCount;
    }
    
};

class AvnMetalDevice : public ComSingleObject<IAvnMetalDevice, &IID_IAvnMetalDevice>
{
public:
    id<MTLDevice> device;
    id<MTLCommandQueue> queue;
    FORWARD_IUNKNOWN()

    void *GetDevice() override {
        return (__bridge void*) device;
    }

    void *GetQueue() override {
        return (__bridge void*) queue;
    }
    
    HRESULT ImportIOSurface(void *handle, AvnPixelFormat pixelFormat, ComPtr<IAvnMetalTexture>& ppv) override {
        auto surf = (IOSurfaceRef)handle;
        auto width = IOSurfaceGetWidth(surf);
        auto height = IOSurfaceGetHeight(surf);

        auto desc = [MTLTextureDescriptor new];
        if(pixelFormat == kAvnRgba8888)
            desc.pixelFormat = MTLPixelFormatRGBA8Unorm;
        else if(pixelFormat == kAvnBgra8888)
            desc.pixelFormat = MTLPixelFormatBGRA8Unorm;
        else
            return E_INVALIDARG;
        desc.textureType = MTLTextureType2D;
        desc.width = width;
        desc.height = height;
        desc.depth = 1;
        desc.mipmapLevelCount = 1;
        desc.sampleCount = 1;
        desc.usage = MTLTextureUsageShaderRead | MTLTextureUsageRenderTarget;

        auto texture = [device newTextureWithDescriptor:desc iosurface:surf plane:0];
        if(texture == nullptr)
            return E_FAIL;
        ppv = comnew<AvnMetalTexture>(texture);
        return S_OK;
    }
    
    HRESULT ImportSharedEvent(void *mtlSharedEventInstance, ComPtr<IAvnMTLSharedEvent>& ppv) override {
        if (@available(macOS 12.0, *)) {
            auto external = (__bridge id<MTLSharedEvent>)mtlSharedEventInstance;
            auto handle = external.newSharedEventHandle;
            auto imported = [device newSharedEventWithHandle: handle];
            ppv = comnew<AvnMTLSharedEvent>(imported);
            return S_OK;
        } 
        else
        {
            return E_NOTIMPL;
        }
    }
    
    
    HRESULT SignalOrWait(const ComPtr<IAvnMTLSharedEvent>& ev, uint64_t value, bool wait)
    {
        if (@available(macOS 12.0, *))
        {
            auto e = ev.dynamicCast<AvnMTLSharedEvent>();
            if(e == nullptr)
                return E_FAIL;
            auto buf = [queue commandBuffer];
            if(wait)
                [buf encodeWaitForEvent:e->GetEvent() value:value];
            else
                [buf encodeSignalEvent:e->GetEvent() value:value];
            [buf commit];
            return S_OK;
        }
        else
            return E_FAIL;
    }
    
    HRESULT SubmitWait(const ComPtr<IAvnMTLSharedEvent>& ev, uint64_t value) override {
        return SignalOrWait(ev, value, true);
    }
    
    HRESULT SubmitSignal(const ComPtr<IAvnMTLSharedEvent>& ev, uint64_t value) override {
        return SignalOrWait(ev, value, false);
    }
    
    bool GetIOKitRegistryId(uint64_t *value) override { 
        if (@available(macOS 10.13, *)) {
            *value = [device registryID];
            return true;
        } else {
            return false;
        }
    }
    
    AvnMetalDevice(id <MTLDevice> device, id <MTLCommandQueue> queue) : device(device), queue(queue) {
    }

};


@interface CAMetalLayer (AvnPrivate)
// Private, but there since macOS 10.12 at least
- (BOOL)isDrawableAvailable;
@end

class AvnMetalRenderSession : public ComSingleObject<IAvnMetalRenderingSession, &IID_IAvnMetalRenderingSession>
{
    id<CAMetalDrawable> _drawable;
    id<MTLCommandQueue> _queue;
    id<MTLTexture> _texture;
    CAMetalLayer* _layer;
    AvnPixelSize _size;
    double _scaling;
    bool _presentWithTransaction;
public:
    FORWARD_IUNKNOWN()

    AvnMetalRenderSession(const ComPtr<AvnMetalDevice>& device, CAMetalLayer* layer, id <CAMetalDrawable> drawable, const AvnPixelSize &size, double scaling, bool presentWithTransaction)
            : _drawable(drawable), _size(size), _scaling(scaling), _queue(device->queue),
            _texture([drawable texture]), _presentWithTransaction(presentWithTransaction) {
        _layer = layer;
    }

    HRESULT GetPixelSize(AvnPixelSize *ret) override {
        *ret = _size;
        return 0;
    }

    double GetScaling() override {
        return _scaling;
    }

    void *GetTexture() override {
        return (__bridge void*) _texture;
    }

    ~AvnMetalRenderSession()
    {
        START_ARP_CALL;
        auto buffer = [_queue commandBuffer];
        if(_presentWithTransaction)
        {
            [buffer commit];
            [buffer waitUntilScheduled];
            [_drawable present];
            // Restore the default asynchronous presentation for the other frames.
            _layer.presentsWithTransaction = NO;
        }
        else
        {
            [buffer presentDrawable: _drawable];
            [buffer commit];
        }
    }
};

class AvnMetalRenderTarget : public ComSingleObject<IAvnMetalRenderTarget, &IID_IAvnMetalRenderTarget>
{
    CAMetalLayer* _layer;
    ComPtr<AvnMetalDevice> _device;
public:
    FORWARD_IUNKNOWN()
    AvnMetalRenderTarget(CAMetalLayer* layer, const ComPtr<AvnMetalDevice>& device)
    {
        _layer = layer;
        _device = device;
    }

    bool NeedsSynchronousPainting() {
        if (![NSThread isMainThread])
            return false;

        id delegate = _layer.delegate;
        return [delegate isKindOfClass:[AvnView class]] && [(AvnView*)delegate isPainting];
    }

    bool IsReady() override {
        // The layer has to be drawn now
        if (NeedsSynchronousPainting())
            return true;

        // When isDrawableAvailable == false, CAMetalLayer.nextDrawable blocks for up to 1s until giving up.
        // Whoever calls it holds the compositor lock that the main thread needs.
        // Skip the frame instead for now, the render loop will draw it once a drawable is available.
        static const bool canCheck = [CAMetalLayer instancesRespondToSelector:@selector(isDrawableAvailable)];
        return !canCheck || [_layer isDrawableAvailable];
    }

    HRESULT BeginDrawing(AvnPixelSize size, double scaling, ComPtr<IAvnMetalRenderingSession>& ret) override {
        bool presentWithTransaction = NeedsSynchronousPainting();
        if (presentWithTransaction)
        {
            // Flush all existing rendering
            auto buffer = [_device->queue commandBuffer];
            [buffer commit];
            [buffer waitUntilCompleted];
        }

        CGSize drawableSize = {(CGFloat)size.Width, (CGFloat)size.Height};
        if (!CGSizeEqualToSize(_layer.drawableSize, drawableSize))
        {
            // Explicit transaction: we might be on the render thread, which has no run loop
            [CATransaction begin];
            [CATransaction setDisableActions:YES];
            _layer.drawableSize = drawableSize;
            [CATransaction commit];
        }

        if (presentWithTransaction)
            _layer.presentsWithTransaction = YES;

        auto drawable = [_layer nextDrawable];
        if (drawable == nil)
        {
            if (presentWithTransaction)
                _layer.presentsWithTransaction = NO;
            ret = nullptr;
            return E_FAIL;
        }

        ret = comnew<AvnMetalRenderSession>(_device, _layer, drawable, size, scaling, presentWithTransaction);
        return 0;
    }
};

@implementation MetalRenderTarget
{
    ComPtr<AvnMetalDevice> _device;
    CAMetalLayer* _layer;
    ComPtr<AvnMetalRenderTarget> _target;
}
- (MetalRenderTarget *)initWithDevice:(const ComPtr<IAvnMetalDevice>&)device {
    _device = device.dynamicCast<AvnMetalDevice>();
    if(!_device)
        return nil;
    _layer = [CAMetalLayer new];
    _layer.opaque = false;
    _layer.device = _device->device;
    _target = comnew<AvnMetalRenderTarget>(_layer, _device);
    return self;
}


-(ComPtr<IAvnMetalRenderTarget>) createRenderTarget
{
    return _target;
}

- (void)resize:(AvnPixelSize)size withScale:(float)scale {
    // The drawable size is driven by the compositor, see AvnMetalRenderTarget::BeginDrawing
    [_layer setNeedsDisplay];
}

- (CALayer *)layer {
    return _layer;
}
@end


// The system default device is the discrete GPU on Macs that have one, and using it keeps that GPU
// powered on. The integrated GPU is the built-in low power one.
static id<MTLDevice> CreateIntegratedDevice()
{
    for (id<MTLDevice> device in MTLCopyAllDevices())
    {
        if (device.isLowPower && !device.isRemovable)
            return device;
    }

    return MTLCreateSystemDefaultDevice();
}

class AvnMetalDisplay : public ComSingleObject<IAvnMetalDisplay, &IID_IAvnMetalDisplay>
{
public:
    FORWARD_IUNKNOWN()
    HRESULT CreateDevice(bool preferDiscreteGpu, ComPtr<IAvnMetalDevice>& ret) override {
        auto device = preferDiscreteGpu ? MTLCreateSystemDefaultDevice() : CreateIntegratedDevice();
        if(device == nil) {
            ret = nullptr;
            return E_FAIL;
        }
        auto queue = [device newCommandQueue];
        ret = comnew<AvnMetalDevice>(device, queue);
        return S_OK;
    }
};

static ComStaticPtr<AvnMetalDisplay> _display(comnew<AvnMetalDisplay>());

extern ComPtr<IAvnMetalDisplay> GetMetalDisplay()
{
    return _display.get();
}


extern ComPtr<IAvnMTLSharedEvent> ImportMTLSharedEvent(void* object)
{
    if (@available(macOS 12.0, *)) {
    if(object == nullptr)
        return nullptr;
    auto evId = (__bridge id<MTLSharedEvent>)object;
    
    if(evId == nil)
        return nullptr;
    
    
    return comnew<AvnMTLSharedEvent>(evId);
    } 
    else
    {
        return nullptr;
    }
}
