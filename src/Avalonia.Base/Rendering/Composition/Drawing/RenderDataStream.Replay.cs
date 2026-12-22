using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

internal partial class RenderDataStream
{
    internal struct ReplayScope
    {
        public RenderDataOpcode Kind;
        public bool Active;
        public Matrix SavedTransform;
    }

    internal struct ReplayVisitor : IRenderDataVisitor<ReplayScope>
    {
        private readonly IDrawingContextImpl _context;
        private readonly bool _useClientResources;
        private readonly bool _catchCustomOperationErrors;

        public ReplayVisitor(IDrawingContextImpl context, bool useClientResources, bool catchCustomOperationErrors)
        {
            _context = context;
            _useClientResources = useClientResources;
            _catchCustomOperationErrors = catchCustomOperationErrors;
        }

        private IPen? EffectivePen(IPen? serverPen, IPen? clientPen)
            => _useClientResources ? clientPen : serverPen;

        public bool StopVisiting => false;

        public void OnDrawLine(IPen? serverPen, IPen? clientPen, Point p1, Point p2)
            => _context.DrawLine(EffectivePen(serverPen, clientPen), p1, p2);

        public void OnDrawRectangle(IBrush? brush, IPen? serverPen, IPen? clientPen, RoundedRect rect,
            BoxShadows boxShadows)
            => _context.DrawRectangle(brush, EffectivePen(serverPen, clientPen), rect, boxShadows);

        public void OnDrawEllipse(IBrush? brush, IPen? serverPen, IPen? clientPen, Rect rect)
            => _context.DrawEllipse(brush, EffectivePen(serverPen, clientPen), rect);

        public void OnDrawGeometry(IBrush? brush, IPen? serverPen, IPen? clientPen, IGeometryImpl? geometry)
        {
            if (geometry != null)
                _context.DrawGeometry(brush, EffectivePen(serverPen, clientPen), geometry);
        }

        public void OnDrawGlyphRun(IBrush? brush, IRef<IGlyphRunImpl>? glyphRun)
        {
            if (glyphRun != null)
                _context.DrawGlyphRun(brush, glyphRun.Item);
        }

        public void OnDrawBitmap(IRef<IBitmapImpl>? bitmap, double opacity, Rect sourceRect, Rect destRect)
        {
            if (bitmap != null)
                _context.DrawBitmap(bitmap.Item, opacity, sourceRect, destRect);
        }

        public void OnDrawCustom(ICustomDrawOperation? operation)
        {
            if (operation == null)
                return;

            if (_catchCustomOperationErrors)
                PlatformDrawingContext.RenderCustom(_context, operation);
            else
                operation.Render(new ImmediateDrawingContext(_context, false));
        }

        public void OnDrawRecording(ServerCompositionRenderData? server, CompositionRenderData? client,
            IRef<RecordedStream>? recorded, Matrix transform)
        {
            if (transform.IsIdentity)
            {
                RenderRecordingContent(server, client, recorded);
                return;
            }

            var saved = _context.Transform;
            _context.Transform = transform * saved;
            RenderRecordingContent(server, client, recorded);
            _context.Transform = saved;
        }

        // A compositor-bound child follows the side this replay reads: the compositor draws its
        // server data, while an immediate replay on the UI thread draws its client data, which is
        // valid without a commit. An immutable child replays its own retained stream.
        private void RenderRecordingContent(ServerCompositionRenderData? server, CompositionRenderData? client,
            IRef<RecordedStream>? recorded)
        {
            if (_useClientResources && client != null)
                client.Render(_context, _catchCustomOperationErrors);
            else if (server != null)
                server.Render(_context);
            else
                recorded?.Item.Stream.Replay(_context, catchCustomOperationErrors: _catchCustomOperationErrors);
        }

        public ReplayScope OnPushClip(RoundedRect clip)
        {
            _context.PushClip(clip);
            return new ReplayScope { Kind = RenderDataOpcode.PushClip, Active = true };
        }

        public ReplayScope OnPushGeometryClip(IGeometryImpl? geometry)
        {
            if (geometry != null)
                _context.PushGeometryClip(geometry);
            return new ReplayScope
                { Kind = RenderDataOpcode.PushGeometryClip, Active = geometry != null };
        }

        public ReplayScope OnPushOpacity(double opacity)
        {
            if (opacity != 1)
                _context.PushOpacity(opacity, null);
            return new ReplayScope { Kind = RenderDataOpcode.PushOpacity, Active = opacity != 1 };
        }

        public ReplayScope OnPushOpacityMask(IBrush? brush, Rect bounds)
        {
            if (brush != null)
                _context.PushOpacityMask(brush, bounds);
            return new ReplayScope { Kind = RenderDataOpcode.PushOpacityMask, Active = brush != null };
        }

        public ReplayScope OnPushTransform(Matrix matrix)
        {
            var saved = _context.Transform;
            _context.Transform = matrix * saved;
            return new ReplayScope
                { Kind = RenderDataOpcode.PushTransform, Active = true, SavedTransform = saved };
        }

        public ReplayScope OnPushRenderOptions(RenderOptions options)
        {
            _context.PushRenderOptions(options);
            return new ReplayScope { Kind = RenderDataOpcode.PushRenderOptions, Active = true };
        }

        public ReplayScope OnPushTextOptions(TextOptions options)
        {
            _context.PushTextOptions(options);
            return new ReplayScope { Kind = RenderDataOpcode.PushTextOptions, Active = true };
        }

        public ReplayScope OnPushEffect(IEffect? effect, Rect bounds)
        {
            var active = false;
            if (effect != null && _context is IDrawingContextImplWithEffects effectImpl)
            {
                effectImpl.PushEffect(bounds, effect);
                active = true;
            }
            return new ReplayScope { Kind = RenderDataOpcode.PushEffect, Active = active };
        }

        public void OnPop(in ReplayScope scope)
        {
            if (!scope.Active)
                return;

            switch (scope.Kind)
            {
                case RenderDataOpcode.PushClip:
                    _context.PopClip();
                    break;
                case RenderDataOpcode.PushGeometryClip:
                    _context.PopGeometryClip();
                    break;
                case RenderDataOpcode.PushOpacity:
                    _context.PopOpacity();
                    break;
                case RenderDataOpcode.PushOpacityMask:
                    _context.PopOpacityMask();
                    break;
                case RenderDataOpcode.PushTransform:
                    _context.Transform = scope.SavedTransform;
                    break;
                case RenderDataOpcode.PushRenderOptions:
                    _context.PopRenderOptions();
                    break;
                case RenderDataOpcode.PushTextOptions:
                    _context.PopTextOptions();
                    break;
                case RenderDataOpcode.PushEffect:
                    ((IDrawingContextImplWithEffects)_context).PopEffect();
                    break;
            }
        }
    }

    /// <param name="context">The context to draw into.</param>
    /// <param name="useClientResources">True for an immediate replay on the UI thread, which draws with
    /// the live client-side resources; false for the compositor's replay on the render thread.</param>
    /// <param name="catchCustomOperationErrors">True to log an exception thrown by a custom draw operation
    /// and carry on with the next one, as drawing the operation directly does. The compositor passes false,
    /// because it handles exceptions itself and has to see the loss of the graphics context.</param>
    public void Replay(IDrawingContextImpl context, bool useClientResources = false,
        bool catchCustomOperationErrors = false)
    {
        var visitor = new ReplayVisitor(context, useClientResources, catchCustomOperationErrors);
        Visit<ReplayVisitor, ReplayScope>(ref visitor, useClientResources);
    }
}
