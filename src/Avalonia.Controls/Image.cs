using System;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Automation.Peers;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Metadata;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Server;
using Avalonia.Rendering.Composition.Transport;

namespace Avalonia.Controls
{
    /// <summary>
    /// Displays a <see cref="Bitmap"/> image.
    /// </summary>
    public class Image : Control
    {
        /// <summary>
        /// Defines the <see cref="Source"/> property.
        /// </summary>
        public static readonly StyledProperty<IImage?> SourceProperty =
            AvaloniaProperty.Register<Image, IImage?>(nameof(Source));

        /// <summary>
        /// Defines the <see cref="BlendMode"/> property.
        /// </summary>
        public static readonly StyledProperty<BitmapBlendingMode> BlendModeProperty =
            AvaloniaProperty.Register<Image, BitmapBlendingMode>(nameof(BlendMode));

        /// <summary>
        /// Defines the <see cref="Stretch"/> property.
        /// </summary>
        public static readonly StyledProperty<Stretch> StretchProperty =
            AvaloniaProperty.Register<Image, Stretch>(nameof(Stretch), Stretch.Uniform);

        /// <summary>
        /// Defines the <see cref="StretchDirection"/> property.
        /// </summary>
        public static readonly StyledProperty<StretchDirection> StretchDirectionProperty =
            AvaloniaProperty.Register<Image, StretchDirection>(
                nameof(StretchDirection),
                StretchDirection.Both);

        private Rect _currentDrawingBounds;
        private bool _subscribedToDrawingImageSource;

        static Image()
        {
            AffectsRender<Image>(SourceProperty, StretchProperty, StretchDirectionProperty, BlendModeProperty);
            AffectsMeasure<Image>(SourceProperty, StretchProperty, StretchDirectionProperty);
            AutomationProperties.ControlTypeOverrideProperty.OverrideDefaultValue<Image>(AutomationControlType.Image);
        }

        /// <summary>
        /// Gets or sets the image that will be displayed.
        /// </summary>
        [Content]
        public IImage? Source
        {
            get => GetValue(SourceProperty);
            set => SetValue(SourceProperty, value);
        }

        /// <summary>
        /// Gets or sets the blend mode for the image.
        /// </summary>
        public BitmapBlendingMode BlendMode
        {
            get => GetValue(BlendModeProperty);
            set => SetValue(BlendModeProperty, value);
        }

        /// <summary>
        /// Gets or sets a value controlling how the image will be stretched.
        /// </summary>
        public Stretch Stretch
        {
            get => GetValue(StretchProperty);
            set => SetValue(StretchProperty, value);
        }

        /// <summary>
        /// Gets or sets a value controlling in what direction the image will be stretched.
        /// </summary>
        public StretchDirection StretchDirection
        {
            get => GetValue(StretchDirectionProperty);
            set => SetValue(StretchDirectionProperty, value);
        }

        /// <inheritdoc />
        protected override bool BypassFlowDirectionPolicies => true;

        /// <summary>
        /// Requests a repaint after modifying a rectangle of a <see cref="WriteableBitmap"/> source.
        /// </summary>
        /// <param name="sourceRect">The changed area in source pixels, before stretching or clipping.</param>
        /// <remarks>
        /// Call on the UI thread after releasing the bitmap lock, for each image displaying the bitmap.
        /// Report all changed pixels or use <see cref="Visual.InvalidateVisual"/> for a full repaint.
        /// The renderer may repaint a larger area.
        /// </remarks>
        public void InvalidateSourceRect(PixelRect sourceRect)
        {
            VerifyAccess();
            if (sourceRect.Width <= 0 || sourceRect.Height <= 0)
                return;

            if (Source is not WriteableBitmap bitmap || bitmap.Dpi != new Vector(96, 96) ||
                CompositionVisual is not ImageVisual visual || PresentationSource is not { } source ||
                Bounds.Width <= 0 || Bounds.Height <= 0 || Effect != null)
            {
                InvalidateVisual();
                return;
            }

            // Tiled and full draws can sample differently under transforms. Only forward
            // damage for a pixel-aligned 1:1 mapping with a known filter footprint.
            var origin = new Point();
            for (Visual? node = this; node != null; node = node.VisualParent)
            {
                origin += node.Bounds.Position;
                if (node.RenderTransform != null || node.HasMirrorTransform ||
                    node.RenderOptions.BitmapInterpolationMode is BitmapInterpolationMode.MediumQuality
                    or BitmapInterpolationMode.HighQuality)
                {
                    InvalidateVisual();
                    return;
                }
            }

            var destination = GetDestination(bitmap.Size, out var scale);
            var scaling = source.RenderScaling;
            var offset = (origin + destination.Position) * scaling;
            if (scale.X * scaling != 1 || scale.Y * scaling != 1 ||
                offset.X != Math.Round(offset.X) || offset.Y != Math.Round(offset.Y))
            {
                InvalidateVisual();
                return;
            }

            var dirty = sourceRect.ToRect(1).Inflate(1);
            dirty = new Rect(destination.X + dirty.X * scale.X, destination.Y + dirty.Y * scale.Y,
                dirty.Width * scale.X, dirty.Height * scale.Y).Intersect(new Rect(Bounds.Size));
            if (dirty.Width > 0 && dirty.Height > 0)
                visual.Invalidate(dirty);
        }

        private Rect GetDestination(Size sourceSize, out Vector scale)
        {
            scale = Stretch.CalculateScaling(Bounds.Size, sourceSize, StretchDirection);
            return new Rect(Bounds.Size).CenterRect(new Rect(sourceSize * scale));
        }

        /// <summary>
        /// Renders the control.
        /// </summary>
        /// <param name="context">The drawing context.</param>
        public sealed override void Render(DrawingContext context)
        {
            var source = Source;

            if (source != null && Bounds.Width > 0 && Bounds.Height > 0)
            {
                Size sourceSize = source.Size;
                Rect destRect = GetDestination(sourceSize, out var scale).Intersect(new Rect(Bounds.Size));
                Rect sourceRect = new Rect(sourceSize)
                    .CenterRect(new Rect(destRect.Size / scale));

                using (context.PushRenderOptions(RenderOptions with { BitmapBlendingMode = BlendMode }))
                {
                    context.DrawImage(source, sourceRect, destRect);
                }
            }
        }

        /// <summary>
        /// Measures the control.
        /// </summary>
        /// <param name="availableSize">The available size.</param>
        /// <returns>The desired size of the control.</returns>
        protected override Size MeasureOverride(Size availableSize)
        {
            var source = Source;
            var result = new Size();

            if (source != null)
            {
                result = Stretch.CalculateSize(availableSize, source.Size, StretchDirection);
            }

            return result;
        }

        /// <inheritdoc/>
        protected override Size ArrangeOverride(Size finalSize)
        {
            var source = Source;

            if (source != null)
            {
                var sourceSize = source.Size;
                var result = Stretch.CalculateSize(finalSize, sourceSize);
                return result;
            }
            else
            {
                return new Size();
            }
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == SourceProperty)
            {
                _currentDrawingBounds = default;
                if (change.OldValue is DrawingImage oldDrawingImage && _subscribedToDrawingImageSource)
                {
                    _subscribedToDrawingImageSource = false;
                    oldDrawingImage.Invalidated -= OnSourceInvalidated;
                }

                if (change.NewValue is DrawingImage newDrawingImage && IsAttachedToVisualTree)
                {
                    _subscribedToDrawingImageSource = true;
                    newDrawingImage.Invalidated += OnSourceInvalidated;
                }
            }
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);

            if (!_subscribedToDrawingImageSource && Source is DrawingImage drawingImage)
            {
                _subscribedToDrawingImageSource = true;
                drawingImage.Invalidated += OnSourceInvalidated;
            }
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);

            if (_subscribedToDrawingImageSource && Source is DrawingImage drawingImage)
            {
                _subscribedToDrawingImageSource = false;
                drawingImage.Invalidated -= OnSourceInvalidated;
            }
        }

        private void OnSourceInvalidated(object? sender, EventArgs e)
        {
            if (IsAttachedToVisualTree && Source is DrawingImage drawingImage && drawingImage.Drawing is { } drawing)
            {
                var bounds = drawing.GetBounds();
                if (bounds != _currentDrawingBounds)
                {
                    InvalidateMeasure();
                }
                _currentDrawingBounds = bounds;
            }
        }

        private protected override CompositionDrawListVisual CreateCompositionVisual(Compositor compositor) =>
            new ImageVisual(compositor, this);

        // The retained draw list already references the mutable bitmap. Send just its damage
        // in the same batch as any layout or source changes, before the compositor update pass.
        private sealed class ImageVisual(Compositor compositor, Image image)
            : CompositionDrawListVisual(compositor, new ServerImageVisual(compositor.Server, image), image)
        {
            private Rect _dirty;

            public void Invalidate(Rect rect)
            {
                _dirty = _dirty.Union(rect);
                RegisterForSerialization();
            }

            private protected override void SerializeChangesCore(BatchStreamWriter writer)
            {
                base.SerializeChangesCore(writer);
                writer.Write(_dirty != default);
                if (_dirty != default)
                {
                    writer.Write(_dirty);
                    _dirty = default;
                }
            }
        }

        private sealed class ServerImageVisual(ServerCompositor compositor, Image image)
            : ServerCompositionDrawListVisual(compositor, image)
        {
            protected override void DeserializeChangesCore(BatchStreamReader reader, TimeSpan committedAt)
            {
                base.DeserializeChangesCore(reader, committedAt);
                if (reader.Read<bool>())
                    AddExtraDirtyRect(new LtrbRect(reader.Read<Rect>()));
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new ImageAutomationPeer(this);
        }
    }
}
