using System;
using Avalonia.Platform;
using Avalonia.Reactive;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia;

internal class PictureRenderTarget : IDisposable
{
    private readonly ISkiaGpu? _gpu;
    private readonly GrDirectContext? _grContext;
    private readonly Vector _dpi;
    private SkPicture? _picture;

    public PictureRenderTarget(ISkiaGpu? gpu, GrDirectContext? grContext, Vector dpi)
    {
        _gpu = gpu;
        _grContext = grContext;
        _dpi = dpi;
    }

    public SkPicture GetPicture()
    {
        var rv = _picture ?? throw new InvalidOperationException();
        _picture = null;
        return rv;
    }
    
    public IDrawingContextImpl CreateDrawingContext(Size size, bool scaleToDpi = true)
    {
        if (scaleToDpi)
            size *= (_dpi / 96);
        var recorder = new SkPictureRecorder();
        var canvas = recorder.BeginRecording(SkRect.MakeWH((float)size.Width,
            (float)size.Height))!;
        
        canvas.RestoreToCount(-1);
        canvas.ResetMatrix();
            
        var createInfo = new DrawingContextImpl.CreateInfo
        {
            Canvas = canvas,
            ScaleDrawingToDpi = scaleToDpi,
            Dpi = _dpi,
            DisableSubpixelTextRendering = true,
            GrContext = _grContext,
            Gpu = _gpu,
        };
        return new DrawingContextImpl(createInfo, Disposable.Create(() =>
        {
            _picture = recorder.FinishRecordingAsPicture();
            recorder.Dispose();
        }));
    }

    public void Dispose() => _picture?.Dispose();
}
