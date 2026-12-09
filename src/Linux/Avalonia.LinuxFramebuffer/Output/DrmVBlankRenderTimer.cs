using System;
using System.Threading;
using Avalonia.Reactive;
using Avalonia.Rendering;
using static Avalonia.LinuxFramebuffer.Output.LibDrm;

namespace Avalonia.LinuxFramebuffer.Output;

/// <summary>
/// A render timer that ticks once per vertical blank of a CRTC. Where vblank waits don't work it ticks like
/// <see cref="DefaultRenderTimer"/>.
/// </summary>
internal sealed unsafe class DrmVBlankRenderTimer : DefaultRenderTimer
{
    private readonly int _fd;
    private readonly DrmVBlankSeqType _pipeFlags;

    public DrmVBlankRenderTimer(int fd, int pipe, int framesPerSecond) : base(framesPerSecond)
    {
        _fd = fd;
        _pipeFlags = (DrmVBlankSeqType)((uint)pipe << DrmVBlankHighCrtcShift) & DrmVBlankSeqType.HighCrtcMask;
    }

    protected override IDisposable StartCore(Action<TimeSpan> tick)
    {
        // A relative wait for 0 vblanks returns right away, so it only checks that vblank waits work
        var probe = new drmVBlank { type = DrmVBlankSeqType.Relative | _pipeFlags };
        if (drmWaitVBlank(_fd, &probe) != 0)
            return base.StartCore(tick);

        var running = true;
        var fallbackInterval = TimeSpan.FromSeconds(1.0 / FramesPerSecond);
        new Thread(() =>
        {
            uint? lastSequence = null;
            while (Volatile.Read(ref running))
            {
                // Wait for the vblank after the last tick rather than the next one,
                // so a tick that ran late is followed right away instead of skipping a frame
                var vbl = lastSequence is { } last
                    ? new drmVBlank { type = DrmVBlankSeqType.Absolute | _pipeFlags, sequence = last + 1 }
                    : new drmVBlank { type = DrmVBlankSeqType.Relative | _pipeFlags, sequence = 1 };
                if (drmWaitVBlank(_fd, &vbl) == 0)
                {
                    lastSequence = vbl.sequence;
                }
                else
                {
                    // E.g. the CRTC was turned off
                    lastSequence = null;
                    Thread.Sleep(fallbackInterval);
                }

                if (Volatile.Read(ref running))
                    tick(TimeSpan.FromMilliseconds(Environment.TickCount64));
            }
        }) { IsBackground = true, Name = "DRM VBlank" }.Start();

        return Disposable.Create(() => Volatile.Write(ref running, false));
    }
}
