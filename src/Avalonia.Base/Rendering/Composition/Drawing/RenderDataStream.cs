using System;
using System.Collections.Generic;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Rendering.Composition.Transport;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

internal partial class RenderDataStream : IDisposable
{
    private RenderDataWriter _writer;
    private RenderDataResources _resources;
    private List<IDisposable>? _owned;
    private int _depth;
    private int _maxDepth;

    public ReadOnlySpan<byte> Opcodes => _writer.Written;

    public int OpcodeLength => _writer.Length;

    public int Depth => _depth;

    public int ResourceCount => _resources.Count;

    public object? GetResource(int handle) => _resources[handle];

    public void Rewind(int length, int depth)
    {
        _writer.Rewind(length);
        _depth = depth;
    }

    private void EnterScope()
    {
        _depth++;
        if (_depth > _maxDepth)
            _maxDepth = _depth;
    }

    // Takes ownership of an object made for this stream alone, such as a scene-brush snapshot
    // taken while recording, so it is released together with the stream's other resources.
    public void AddOwned(IDisposable owned) => (_owned ??= new List<IDisposable>()).Add(owned);

    /// <summary>
    /// How many levels of recordings are nested in this stream.
    /// </summary>
    public int NestingDepth { get; private set; }

    public void DisposeResources()
    {
        for (var i = 0; i < _resources.Count; i++)
        {
            switch (_resources[i])
            {
                case IRef<IBitmapImpl> bitmap:
                    bitmap.Dispose();
                    break;
                case IRef<IGlyphRunImpl> glyphRun:
                    glyphRun.Dispose();
                    break;
                case ICustomDrawOperation operation:
                    operation.Dispose();
                    break;
                case IRef<RecordedStream> recorded:
                    recorded.Dispose();
                    break;
                // Made for this stream alone. Released from the table, because that is
                // the part of the stream the server receives.
                case RetainedImageBrush brush:
                    brush.Dispose();
                    break;
                case ImmutablePen { Brush: RetainedImageBrush penBrush }:
                    penBrush.Dispose();
                    break;
            }
        }

        if (_owned != null)
        {
            foreach (var owned in _owned)
                owned.Dispose();
            _owned = null;
        }
    }

    public void DrawLine(IPen? serverPen, IPen? clientPen, Point p1, Point p2)
    {
        _writer.WritePayload(new DrawLinePayload
        {
            ServerPen = _resources.Intern(serverPen),
            ClientPen = _resources.Intern(clientPen),
            P1 = p1,
            P2 = p2
        });
    }

    public void DrawRectangle(IBrush? serverBrush, IPen? serverPen, IPen? clientPen, RoundedRect rect,
        BoxShadows boxShadows, IBrush? clientBrush = null)
    {
        _writer.WritePayload(new DrawRectanglePayload
        {
            ServerBrush = _resources.Intern(serverBrush, clientBrush),
            ServerPen = _resources.Intern(serverPen),
            ClientPen = _resources.Intern(clientPen),
            Rect = rect,
            BoxShadowCount = boxShadows.Count
        });
        for (var i = 0; i < boxShadows.Count; i++)
            _writer.Write(boxShadows[i]);
    }

    public void DrawEllipse(IBrush? serverBrush, IPen? serverPen, IPen? clientPen, Rect rect,
        IBrush? clientBrush = null)
    {
        _writer.WritePayload(new DrawEllipsePayload
        {
            ServerBrush = _resources.Intern(serverBrush, clientBrush),
            ServerPen = _resources.Intern(serverPen),
            ClientPen = _resources.Intern(clientPen),
            Rect = rect
        });
    }

    public void DrawGeometry(IBrush? serverBrush, IPen? serverPen, IPen? clientPen, IRenderDataGeometry? geometry,
        Geometry? clientGeometry = null, IBrush? clientBrush = null)
    {
        _writer.WritePayload(new DrawGeometryPayload
        {
            ServerBrush = _resources.Intern(serverBrush, clientBrush),
            ServerPen = _resources.Intern(serverPen),
            ClientPen = _resources.Intern(clientPen),
            Geometry = _resources.Intern(geometry, clientGeometry)
        });
    }

    public void DrawGlyphRun(IBrush? serverBrush, IRef<IGlyphRunImpl>? glyphRun, IBrush? clientBrush = null)
    {
        _writer.WritePayload(new DrawGlyphRunPayload
        {
            ServerBrush = _resources.Intern(serverBrush, clientBrush),
            GlyphRun = _resources.Intern(glyphRun)
        });
    }

    public void DrawBitmap(IRef<IBitmapImpl>? bitmap, double opacity, Rect sourceRect, Rect destRect)
    {
        _writer.WritePayload(new DrawBitmapPayload
        {
            Bitmap = _resources.Intern(bitmap),
            Opacity = opacity,
            SourceRect = sourceRect,
            DestRect = destRect
        });
    }

    // Takes ownership of the operation. Sharing lets another stream take a reference to it later.
    public void DrawCustom(ICustomDrawOperation? operation, bool shared = false)
        => WriteDrawCustom(shared && operation != null
            ? _resources.InternAs(operation, operation, static o => new SharedDrawOperation(o))
            : _resources.Intern(operation));

    // Takes a reference to an operation that another stream already holds.
    public void DrawCustom(SharedDrawOperation operation)
        => WriteDrawCustom(_resources.InternAs(operation, operation, static o => o.AddRef()));

    private void WriteDrawCustom(int handle) =>
        _writer.WritePayload(new DrawCustomPayload { Operation = handle });

    public void DrawRecording(ServerCompositionRenderData server, CompositionRenderData client, Matrix transform)
    {
        // Both sides go into the table: the server data replays and provides
        // render-thread bounds (and, being a server render resource, gets
        // observed on deserialize so nested changes invalidate the outer
        // stream), while the client data answers synchronous bounds and
        // hit-test queries on the UI thread.
        _writer.WritePayload(new DrawRecordingPayload
        {
            ServerRenderData = _resources.Intern(server),
            ClientRenderData = _resources.Intern(client),
            Stream = RenderDataResources.NullHandle,
            Transform = transform
        });
        NestingDepth = Math.Max(NestingDepth, client.NestingDepth + 1);
    }

    public void DrawRecording(IRef<RecordedStream> recorded, Matrix transform)
    {
        _writer.WritePayload(new DrawRecordingPayload
        {
            ServerRenderData = RenderDataResources.NullHandle,
            ClientRenderData = RenderDataResources.NullHandle,
            Stream = _resources.InternShared(recorded),
            Transform = transform
        });
        NestingDepth = Math.Max(NestingDepth, recorded.Item.Stream.NestingDepth + 1);
    }

    public void PushClip(RoundedRect clip)
    {
        _writer.WritePayload(new PushClipPayload { Clip = clip });
        EnterScope();
    }

    public void PushGeometryClip(IRenderDataGeometry? geometry, Geometry? clientGeometry = null)
    {
        _writer.WritePayload(new PushGeometryClipPayload
        {
            Geometry = _resources.Intern(geometry, clientGeometry)
        });
        EnterScope();
    }

    public void PushOpacity(double opacity)
    {
        _writer.WritePayload(new PushOpacityPayload { Opacity = opacity });
        EnterScope();
    }

    public void PushOpacityMask(IBrush? serverBrush, Rect bounds, IBrush? clientBrush = null)
    {
        _writer.WritePayload(new PushOpacityMaskPayload
        {
            Brush = _resources.Intern(serverBrush, clientBrush),
            Bounds = bounds
        });
        EnterScope();
    }

    public void PushTransform(Matrix matrix)
    {
        _writer.WritePayload(new PushTransformPayload { Matrix = matrix });
        EnterScope();
    }

    public void PushRenderOptions(RenderOptions renderOptions)
    {
        _writer.WritePayload(new PushRenderOptionsPayload { Options = renderOptions });
        EnterScope();
    }

    public void PushTextOptions(TextOptions textOptions)
    {
        _writer.WritePayload(new PushTextOptionsPayload { Options = textOptions });
        EnterScope();
    }

    public void PushEffect(IImmutableEffect? effect, Rect bounds)
    {
        _writer.WritePayload(new PushEffectPayload
        {
            Effect = _resources.Intern(effect),
            Bounds = bounds
        });
        EnterScope();
    }

    public void Pop()
    {
        _writer.WriteOpcode(RenderDataOpcode.Pop);
        _depth--;
    }

    public void SerializeTo(BatchStreamWriter writer)
    {
        var opcodes = _writer.Written;
        writer.Write(_maxDepth);
        writer.Write(_resources.Count);
        for (var i = 0; i < _resources.Count; i++)
            writer.WriteObject(_resources[i]);
        writer.Write(opcodes.Length);
        writer.Write(opcodes);
    }

    public void DeserializeFrom(BatchStreamReader reader)
    {
        _maxDepth = reader.Read<int>();

        var resourceCount = reader.Read<int>();
        for (var i = 0; i < resourceCount; i++)
            _resources.AppendDeserialized(reader.ReadObject());

        var byteCount = reader.Read<int>();
        if (byteCount > 0)
            reader.Read(_writer.Reserve(byteCount));
    }

    public void Dispose()
    {
        _writer.Dispose();
        _resources.Dispose();
    }
}
