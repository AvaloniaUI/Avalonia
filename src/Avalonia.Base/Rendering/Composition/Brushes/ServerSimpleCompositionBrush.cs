using System;
using System.Collections.Generic;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Rendering.Composition.Drawing;
using Avalonia.Rendering.Composition.Transport;

// ReSharper disable CheckNamespace

namespace Avalonia.Rendering.Composition.Server
{
    internal partial class ServerCompositionSimpleBrush : IBrush
    {
        ITransform? IBrush.Transform => Transform;
        ITransform? IBrush.RelativeTransform => RelativeTransform;

        public override void Dispose()
        {
            // Shared transforms outlive the brush, don't stay in their observer list.
            RemoveObserversFromProperty(ref _transform);
            _transform = null;
            RemoveObserversFromProperty(ref _relativeTransform);
            _relativeTransform = null;
            base.Dispose();
        }
    }

    internal class ServerCompositionSimpleGradientBrush : ServerCompositionSimpleBrush, IGradientBrush
    {
        
        internal ServerCompositionSimpleGradientBrush(ServerCompositor compositor) : base(compositor)
        {
            
        }

        private readonly List<IGradientStop> _gradientStops = new();
        public IReadOnlyList<IGradientStop> GradientStops => _gradientStops;
        public GradientSpreadMethod SpreadMethod { get; private set; }

        protected override void DeserializeChangesCore(BatchStreamReader reader, TimeSpan committedAt)
        {
            base.DeserializeChangesCore(reader, committedAt);
            SpreadMethod = reader.Read<GradientSpreadMethod>();
            _gradientStops.Clear();
            var count = reader.Read<int>();
            for (var c = 0; c < count; c++)
                _gradientStops.Add(reader.ReadObject<ImmutableGradientStop>());
        }
    }

    partial class ServerCompositionSimpleConicGradientBrush : IConicGradientBrush
    {
        
    }
    
    partial class ServerCompositionSimpleLinearGradientBrush : ILinearGradientBrush
    {
        
    }
    
    partial class ServerCompositionSimpleRadialGradientBrush : IRadialGradientBrush
    {

    }
    
    partial class ServerCompositionSimpleSolidColorBrush : ISolidColorBrush
    {
        
    }
    
    
}
