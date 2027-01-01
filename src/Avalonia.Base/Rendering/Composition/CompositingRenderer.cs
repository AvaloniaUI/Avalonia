using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Diagnostics;
using Avalonia.Media;
using Avalonia.Platform.Surfaces;
using Avalonia.Rendering.Composition.Drawing;
using Avalonia.Rendering.Composition.HitTesting;
using Avalonia.Threading;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition;

/// <summary>
/// A renderer that utilizes <see cref="Avalonia.Rendering.Composition.Compositor"/> to render the visual tree 
/// </summary>
internal class CompositingRenderer : IRendererWithCompositor, IHitTester
{
    private readonly IPresentationSource _root;
    private readonly Compositor _compositor;
    private readonly RenderDataDrawingContext _recorder;
    // Each visual in the set has its dirty parts in Visual.CompositionDirtyFlags, and only visuals in the set have
    // dirty parts.
    private readonly HashSet<Visual> _dirty = new();
    private readonly Action _update;

    private bool _queuedUpdate;
    private bool _queuedSceneInvalidation;
    private bool _updating;
    private bool _isDisposed;

    internal CompositionTarget CompositionTarget { get; }
    
    /// <inheritdoc/>
    public RendererDiagnostics Diagnostics { get; }

    /// <inheritdoc />
    public Compositor Compositor => _compositor;

    /// <summary>
    /// Initializes a new instance of <see cref="CompositingRenderer"/>
    /// </summary>
    /// <param name="root">The render root using this renderer.</param>
    /// <param name="compositor">The associated compositors.</param>
    /// <param name="surfaces">
    /// A function returning the list of native platform's surfaces that can be consumed by rendering subsystems.
    /// </param>
    public CompositingRenderer(IPresentationSource root, Compositor compositor, Func<IEnumerable<IPlatformRenderSurface>> surfaces)
    {
        _root = root;
        _compositor = compositor;
        _recorder = new(compositor);
        CompositionTarget = compositor.CreateCompositionTarget(surfaces);
        _update = Update;
        Diagnostics = new RendererDiagnostics();
        Diagnostics.PropertyChanged += OnDiagnosticsPropertyChanged;
    }

    private void OnDiagnosticsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(RendererDiagnostics.DebugOverlays):
                CompositionTarget.DebugOverlays = Diagnostics.DebugOverlays;
                break;
            case nameof(RendererDiagnostics.LastLayoutPassTiming):
                CompositionTarget.LastLayoutPassTiming = Diagnostics.LastLayoutPassTiming;
                break;
        }
    }

    /// <inheritdoc/>
    public event EventHandler<SceneInvalidatedEventArgs>? SceneInvalidated;

    private void QueueUpdate()
    {
        if(_queuedUpdate)
            return;
        _queuedUpdate = true;
        _compositor.RequestCompositionUpdate(_update);
    }
    
    /// <inheritdoc/>
    public void AddDirty(Visual visual, VisualDirtyFlags flags)
    {
        if (_isDisposed)
            return;
        if (_updating)
            throw new InvalidOperationException("Visual was invalidated during the render pass");

        if (visual.CompositionVisual is null)
        {
            // Queuing a detached visual would keep it alive for as long as rendering is stopped.
            if (visual.CompositionDirtyFlags != VisualDirtyFlags.None)
            {
                _dirty.Remove(visual);
                visual.CompositionDirtyFlags = VisualDirtyFlags.None;
            }
        }
        else
        {
            if (visual.CompositionDirtyFlags == VisualDirtyFlags.None)
                _dirty.Add(visual);
            visual.CompositionDirtyFlags |= flags;
        }

        QueueUpdate();
    }

    /// <inheritdoc/>
    public IEnumerable<Visual> HitTest(Point p, Visual? root, Func<Visual, bool>? filter)
        => HitTest<PointCompositionHitTester, Point, Visual>(p, root, filter, (visual, _) => visual);

    public IEnumerable<GeometryHitTestResult> HitTest(Geometry geometry, Visual? root, Func<Visual, bool>? filter)
        => HitTest<GeometryCompositionHitTester, Geometry, GeometryHitTestResult>(geometry, root, filter, (visual, intersection) => new GeometryHitTestResult(visual, intersection));

    private IEnumerable<TResult> HitTest<THitTester, T, TResult>(T input, Visual? root, Func<Visual, bool>? filter, Func<Visual, IntersectionResult, TResult> resultSelector)
        where THitTester : struct, ICompositionHitTester<T>
        where TResult : class
    {
        using var _ = Diagnostic.PerformingHitTest();

        CompositionVisual? rootVisual = null;
        if (root != null)
        {
            if (root.CompositionVisual == null)
                yield break;
            rootVisual = root.CompositionVisual;
        }

        Func<CompositionVisual, bool>? f = null;
        if (filter != null)
            f = v =>
            {
                if (v is CompositionDrawListVisual dlv)
                    return filter(dlv.Visual);
                return true;
            };

        using var res = CompositionTarget.TryHitTest<THitTester, T>(input, rootVisual, f);
        if (res == null)
            yield break;

        foreach (var v in res)
        {
            if (v.Item2 is CompositionDrawListVisual dv)
            {
                if (filter == null || filter(dv.Visual))
                    yield return resultSelector(dv.Visual, v.Item1);
            }
        }
    }

    /// <inheritdoc/>
    public Visual? HitTestFirst(Point p, Visual root, Func<Visual, bool>? filter)
        => HitTestFirst<PointCompositionHitTester, Point>(p, root, filter, out _);

    /// <summary>
    /// Whether a frame is committed or about to be committed, but not rendered yet. Only then
    /// <see cref="HitTestNextFrame"/> can find another visual than the regular hit test.
    /// </summary>
    internal bool HasPendingFrame => CompositionTarget.HasPendingHitTestChanges;

    /// <summary>
    /// The same as <see cref="HitTestFirst(Point, Visual, Func{Visual, bool}?)"/>, but for the frame that is rendered
    /// next instead of the last rendered one. Pointer-over is displayed by that frame.
    /// </summary>
    internal Visual? HitTestNextFrame(Point p, Visual root, Func<Visual, bool> filter)
    {
        using var _ = Diagnostic.PerformingHitTest();

        if (root.CompositionVisual == null)
            return null;

        return CompositionTarget.HitTestNextFrame(p, root.CompositionVisual,
            v => v is not CompositionDrawListVisual dlv || filter(dlv.Visual)) is CompositionDrawListVisual dv
            ? dv.Visual
            : null;
    }

    /// <summary>
    /// Whether the next frame has changes while an element is pointed over. Like after a rendered frame, every
    /// change counts: a hit test also depends on properties that aren't tracked, like the hit test visibility.
    /// </summary>
    internal bool NeedsPointerOverUpdate => _dirty.Count > 0 && !_updating && !_isDisposed
        && CompositionTarget.IsEnabled && _root.InputRoot.PointerOverElement is not null;

    /// <summary>
    /// Synchronizes the dirty visuals ahead of the commit, so <see cref="HitTestNextFrame"/> finds the element that
    /// is under the pointer in the next frame.
    /// </summary>
    internal void SynchronizeForPointerOverUpdate()
    {
        _updating = true;
        try
        {
            // The same as during a commit, Visual.Render must not pump messages
            using (NonPumpingLockHelper.Use())
            using (Diagnostic.BeginLayoutRenderPass())
                SynchronizeDirtyVisuals();
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>
    /// Updates the pointer-over element, which raises its events.
    /// </summary>
    internal void UpdatePointerOver() => _root.InputRoot.PointerOverInvalidated();

    /// <inheritdoc/>
    public GeometryHitTestResult? HitTestFirst(Geometry geometry, Visual root, Func<Visual, bool>? filter)
    {
        var visual = HitTestFirst<GeometryCompositionHitTester, Geometry>(geometry, root, filter, out var intersectionResult);

        return visual != null ? new GeometryHitTestResult(visual, intersectionResult) : null;
    }

    private Visual? HitTestFirst<THitTester, T>(T input, Visual root, Func<Visual, bool>? filter, out IntersectionResult intersectionResult)
        where THitTester : struct, ICompositionHitTester<T>
    {
        intersectionResult = IntersectionResult.NotCalculated;

        using var _ = Diagnostic.PerformingHitTest();

        if (root.CompositionVisual == null)
            return null;

        Func<CompositionVisual, bool>? f = filter is null
            ? null :
            v => v is not CompositionDrawListVisual dlv || filter(dlv.Visual);

        return CompositionTarget.TryHitTestFirst<THitTester, T>(input, root.CompositionVisual, f, static v => v is CompositionDrawListVisual, out intersectionResult)
            is CompositionDrawListVisual dv ? dv.Visual : null;
    }

    /// <inheritdoc/>
    public void RecalculateChildren(Visual visual) => AddDirty(visual, VisualDirtyFlags.Children);

    private void SynchronizeDirtyVisuals()
    {
        foreach (var visual in _dirty)
        {
            var flags = visual.CompositionDirtyFlags;
            var comp = visual.CompositionVisual;
            if(comp == null)
            {
                visual.CompositionDirtyFlags = VisualDirtyFlags.None;
                continue;
            }

            if ((flags & VisualDirtyFlags.CompositionProperties) != 0)
                visual.SynchronizeCompositionProperties();

            if ((flags & VisualDirtyFlags.Content) != 0)
            {
                try
                {
                    visual.Render(_recorder);
                    comp.DrawList = _recorder.GetRenderResults();
                }
                finally
                {
                    _recorder.Reset();
                }
            }

            if ((flags & VisualDirtyFlags.Children) != 0)
                visual.SynchronizeCompositionChildVisuals();

            if ((flags & VisualDirtyFlags.HitTest) != 0)
                CompositionTarget.InvalidateHitTest(comp);

            visual.CompositionDirtyFlags = VisualDirtyFlags.None;
        }
        _dirty.Clear();
    }

    private void UpdateCore()
    {
        SynchronizeDirtyVisuals();

        CompositionTarget.Size = _root.ClientSize;
        CompositionTarget.Scaling = _root.RenderScaling;
        
        var commit = _compositor.RequestCompositionBatchCommitAsync();
        var hitTestVersion = CompositionTarget.CommitHitTestChanges();
        var queueSceneInvalidation = !_queuedSceneInvalidation;
        _queuedSceneInvalidation = true;
        // Updated hit-test information is available after full render
        commit.Rendered.ContinueWith(_ =>
        {
            CompositionTarget.NotifyHitTestChangesRendered(hitTestVersion);
            if (queueSceneInvalidation)
                Dispatcher.UIThread.Post(() =>
                {
                    _queuedSceneInvalidation = false;
                    SceneInvalidated?.Invoke(this, new SceneInvalidatedEventArgs(new Rect(_root.ClientSize)));
                }, DispatcherPriority.Input);
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    public void TriggerSceneInvalidatedForUnitTests(Rect rect) =>
        SceneInvalidated?.Invoke(this, new SceneInvalidatedEventArgs(rect));

    internal bool HasPendingUpdateForUnitTests(Visual visual) =>
        _dirty.Contains(visual);
    
    private void Update()
    {
        _queuedUpdate = false;
        if (!CompositionTarget.IsEnabled)
            return;

        // Visual.Render has caused this commit. The update runs before the next one instead.
        if (_updating)
        {
            QueueUpdate();
            return;
        }

        _updating = true;
        try
        {
            using (Diagnostic.BeginLayoutRenderPass())
                UpdateCore();
        }
        finally
        {
            _updating = false;
        }
    }

    /// <inheritdoc />
    public void Resized(Size size)
    {
    }

    /// <inheritdoc />
    public void Paint(Rect rect) => Paint(rect, true);
    public void Paint(Rect rect, bool catchExceptions) => Paint(catchExceptions, false);

    /// <summary>
    /// Synchronously renders the target.
    /// </summary>
    /// <param name="catchExceptions">Catch exceptions thrown by the compositor during the render.</param>
    /// <param name="flushRenderPass">Run a render pass (animations and layout) before the render.</param>
    internal void Paint(bool catchExceptions, bool flushRenderPass)
    {
        if (_isDisposed)
            return;

        QueueUpdate();
        CompositionTarget.RequestRedraw();
        MediaContext.Instance.ImmediateRenderRequested(CompositionTarget, catchExceptions, flushRenderPass);
    }

    /// <inheritdoc />
    public void Start()
    {
        if (_isDisposed)
            return;

        CompositionTarget.IsEnabled = true;

        if (_dirty.Count > 0)
            QueueUpdate();
    }

    /// <inheritdoc />
    public void Stop()
        => CompositionTarget.IsEnabled = false;

    /// <inheritdoc />
    public ValueTask<object?> TryGetRenderInterfaceFeature(Type featureType)
        => Compositor.TryGetRenderInterfaceFeature(featureType);

    public bool IsDisposed => _isDisposed;
    
    /// <inheritdoc />
    public void Dispose()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;
        foreach (var visual in _dirty)
            visual.CompositionDirtyFlags = VisualDirtyFlags.None;
        _dirty.Clear();
        SceneInvalidated = null;

        Stop();

        MediaContext.Instance.SyncDisposeCompositionTarget(CompositionTarget);
    }
}
