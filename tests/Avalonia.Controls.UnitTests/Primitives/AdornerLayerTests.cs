using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Diagnostics;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering.Composition.Server;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.Primitives
{
    public class AdornerLayerTests : ScopedTestBase
    {
        [Fact]
        public void Reattaching_Adorned_Visual_Does_Not_Leak_Ancestor_PropertyChanged_Subscriptions()
        {
            var adorned = new Border();
            AdornerLayer.SetAdorner(adorned, new Border());
            var host = new Decorator();
            var root = new TestRoot { Child = new VisualLayerManager { Child = host } };

            host.Child = adorned;
            var expected = GetPropertyChangedSubscriberCount(root);

            for (var i = 0; i < 3; ++i)
            {
                host.Child = null;
                host.Child = adorned;
            }

            Assert.Equal(expected, GetPropertyChangedSubscriberCount(root));
        }

        private static int GetPropertyChangedSubscriberCount(AvaloniaObject o)
        {
            return ((IAvaloniaObjectDebug)o).GetPropertyChangedSubscribers()?.Length ?? 0;
        }

        [Fact]
        public void Layer_Tracks_Adorned_Element_While_Adorner_Is_Present()
        {
            var (root, layer, adorned) = CreateRoot();
            var adorner = new Border();

            AdornerLayer.SetAdornedElement(adorner, adorned);
            layer.Children.Add(adorner);
            root.LayoutManager.ExecuteInitialLayoutPass();
            Assert.True(layer.IsMeasureValid);

            adorned.RenderTransform = new TranslateTransform(1, 0);

            Assert.False(layer.IsMeasureValid);
        }

        [Fact]
        public void Removed_Adorner_Stops_Tracking_Adorned_Element()
        {
            var (root, layer, adorned) = CreateRoot();
            var adorner = new Border();

            AdornerLayer.SetAdornedElement(adorner, adorned);
            layer.Children.Add(adorner);
            root.LayoutManager.ExecuteInitialLayoutPass();

            layer.Children.Remove(adorner);
            root.LayoutManager.ExecuteLayoutPass();
            Assert.True(layer.IsMeasureValid);

            // A removed adorner must not leave a handler on the adorned element or its ancestors.
            adorned.RenderTransform = new TranslateTransform(1, 0);
            Assert.True(layer.IsMeasureValid);

            root.RenderTransform = new TranslateTransform(1, 0);
            Assert.True(layer.IsMeasureValid);
        }

        [Fact]
        public void Replaced_Adorner_Stops_Tracking_Adorned_Element()
        {
            var (root, layer, adorned) = CreateRoot();
            var adorner = new Border();

            AdornerLayer.SetAdornedElement(adorner, adorned);
            layer.Children.Add(adorner);
            root.LayoutManager.ExecuteInitialLayoutPass();

            layer.Children[0] = new Border();
            root.LayoutManager.ExecuteLayoutPass();
            Assert.True(layer.IsMeasureValid);

            adorned.RenderTransform = new TranslateTransform(1, 0);
            Assert.True(layer.IsMeasureValid);
        }

        [Fact]
        public void Adorner_Put_In_Place_By_Replace_Tracks_Adorned_Element()
        {
            var (root, layer, adorned) = CreateRoot();
            var adorner = new Border();

            layer.Children.Add(new Border());
            AdornerLayer.SetAdornedElement(adorner, adorned);
            layer.Children[0] = adorner;
            root.LayoutManager.ExecuteInitialLayoutPass();
            Assert.True(layer.IsMeasureValid);

            adorned.RenderTransform = new TranslateTransform(1, 0);
            Assert.False(layer.IsMeasureValid);
        }

        [Fact]
        public void Cleared_Adorners_Stop_Tracking_Adorned_Element()
        {
            var (root, layer, adorned) = CreateRoot();
            var adorner = new Border();

            AdornerLayer.SetAdornedElement(adorner, adorned);
            layer.Children.Add(adorner);
            root.LayoutManager.ExecuteInitialLayoutPass();

            layer.Children.Clear();
            root.LayoutManager.ExecuteLayoutPass();
            Assert.True(layer.IsMeasureValid);

            adorned.RenderTransform = new TranslateTransform(1, 0);
            Assert.True(layer.IsMeasureValid);
        }

        [Fact]
        public void Adorner_Added_Again_Tracks_Adorned_Element_Again()
        {
            var (root, layer, adorned) = CreateRoot();
            var adorner = new Border();

            AdornerLayer.SetAdornedElement(adorner, adorned);
            layer.Children.Add(adorner);
            root.LayoutManager.ExecuteInitialLayoutPass();

            layer.Children.Remove(adorner);
            layer.Children.Add(adorner);
            root.LayoutManager.ExecuteLayoutPass();
            Assert.True(layer.IsMeasureValid);

            adorned.RenderTransform = new TranslateTransform(1, 0);
            Assert.False(layer.IsMeasureValid);
        }

        [Fact]
        public void AdornedElement_Can_Be_Changed_After_Adorner_Was_Removed_And_Added_Again()
        {
            var (root, layer, adorned) = CreateRoot();
            var adorner = new Border();

            AdornerLayer.SetAdornedElement(adorner, adorned);
            layer.Children.Add(adorner);
            layer.Children.Remove(adorner);
            AdornerLayer.SetAdornedElement(adorner, null);
            layer.Children.Add(adorner);
            AdornerLayer.SetAdornedElement(adorner, adorned);
            root.LayoutManager.ExecuteInitialLayoutPass();
            Assert.True(layer.IsMeasureValid);

            adorned.RenderTransform = new TranslateTransform(1, 0);
            Assert.False(layer.IsMeasureValid);
        }

        [Fact]
        public void Adorner_Removed_By_Attached_Property_Stops_Tracking_Adorned_Element()
        {
            var (root, layer, adorned) = CreateRoot();
            var adorner = new Border();

            AdornerLayer.SetAdorner(adorned, adorner);
            root.LayoutManager.ExecuteInitialLayoutPass();
            Assert.Same(adorner, Assert.Single(layer.Children));

            AdornerLayer.SetAdorner(adorned, null);
            root.LayoutManager.ExecuteLayoutPass();
            Assert.Empty(layer.Children);
            Assert.True(layer.IsMeasureValid);

            adorned.RenderTransform = new TranslateTransform(1, 0);
            Assert.True(layer.IsMeasureValid);
        }

        [Fact]
        public void Focus_Adorner_Stops_Tracking_Control_When_Focus_Is_Lost()
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);

            var first = new Button();
            var second = new Button();
            var vlm = new VisualLayerManager
            {
                Child = new StackPanel { Children = { first, second } }
            };
            var root = new TestRoot { Child = vlm };
            var layer = AdornerLayer.GetAdornerLayer(first)!;

            layer.DefaultFocusAdorner = new FuncTemplate<Control>(() => new Border());
            root.LayoutManager.ExecuteInitialLayoutPass();

            Assert.True(first.Focus(NavigationMethod.Tab));
            Assert.Same(first, AdornerLayer.GetAdornedElement(Assert.Single(layer.Children)));

            Assert.True(second.Focus(NavigationMethod.Pointer));
            Assert.Empty(layer.Children);

            root.LayoutManager.ExecuteLayoutPass();
            Assert.True(layer.IsMeasureValid);

            first.RenderTransform = new TranslateTransform(1, 0);
            Assert.True(layer.IsMeasureValid);
        }

        [Fact]
        public void Removed_Adorner_Releases_Adorned_Composition_Visual()
        {
            using var services = new CompositorTestServices();

            var adorned = new Border { Width = 10, Height = 10 };
            var vlm = new VisualLayerManager { Child = adorned };
            services.TopLevel.Content = vlm;
            services.RunJobs();

            var layer = AdornerLayer.GetAdornerLayer(adorned)!;
            var adorner = new Border();

            AdornerLayer.SetAdornedElement(adorner, adorned);
            layer.Children.Add(adorner);
            services.RunJobs();

            var server = (ServerCompositionVisual)adorner.CompositionVisual!.Server!;
            Assert.NotNull(server.AdornedVisual);

            layer.Children.Remove(adorner);
            services.RunJobs();

            // The adorned element's server visual holds a transform subscription for each adorner that points
            // at it, so a removed adorner has to let go of it.
            Assert.Null(server.AdornedVisual);
        }

        private static (TestRoot root, AdornerLayer layer, Border adorned) CreateRoot()
        {
            var adorned = new Border();
            var vlm = new VisualLayerManager { Child = adorned };
            var root = new TestRoot { Child = vlm };
            var layer = AdornerLayer.GetAdornerLayer(adorned)!;

            return (root, layer, adorned);
        }
    }
}
