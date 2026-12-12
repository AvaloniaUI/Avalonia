using System;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Drawing;
using Avalonia.Rendering.Composition.Server;
using Xunit;

namespace Avalonia.Base.UnitTests.Media
{
    public class BrushTests
    {
        [Fact]
        public void Parse_Parses_RGB_Hash_Brush()
        {
            var result = (ISolidColorBrush)Brush.Parse("#ff8844");

            Assert.Equal(0xff, result.Color.R);
            Assert.Equal(0x88, result.Color.G);
            Assert.Equal(0x44, result.Color.B);
            Assert.Equal(0xff, result.Color.A);
        }

        [Fact]
        public void Parse_Parses_ARGB_Hash_Brush()
        {
            var result = (ISolidColorBrush)Brush.Parse("#40ff8844");

            Assert.Equal(0xff, result.Color.R);
            Assert.Equal(0x88, result.Color.G);
            Assert.Equal(0x44, result.Color.B);
            Assert.Equal(0x40, result.Color.A);
        }

        [Fact]
        public void Parse_Parses_Named_Brush_Lowercase()
        {
            var result = (ISolidColorBrush)Brush.Parse("red");

            Assert.Equal(0xff, result.Color.R);
            Assert.Equal(0x00, result.Color.G);
            Assert.Equal(0x00, result.Color.B);
            Assert.Equal(0xff, result.Color.A);
        }

        [Fact]
        public void Parse_Parses_Named_Brush_Uppercase()
        {
            var result = (ISolidColorBrush)Brush.Parse("RED");

            Assert.Equal(0xff, result.Color.R);
            Assert.Equal(0x00, result.Color.G);
            Assert.Equal(0x00, result.Color.B);
            Assert.Equal(0xff, result.Color.A);
        }

        [Fact]
        public void Parse_ToString_Named_Brush_Roundtrip()
        {
            const string expectedName = "Red";
            var brush = (ISolidColorBrush)Brush.Parse(expectedName);
            var name = brush.ToString();

            Assert.Equal(expectedName, name);
        }

        [Fact]
        public void Parse_Hex_Value_Doesnt_Accept_Too_Few_Chars()
        {
            Assert.Throws<FormatException>(() => Brush.Parse("#ff"));
        }

        [Fact]
        public void Parse_Hex_Value_Doesnt_Accept_Too_Many_Chars()
        {
            Assert.Throws<FormatException>(() => Brush.Parse("#ff5555555"));
        }

        [Fact]
        public void Parse_Hex_Value_Doesnt_Accept_Invalid_Number()
        {
            Assert.Throws<FormatException>(() => Brush.Parse("#ff808g80"));
        }

        [Theory]
        [InlineData("rgb(255, 128, 64)")]
        [InlineData("rgba(255, 128, 64, 0.5)")]
        [InlineData("hsl(120, 100%, 50%)")]
        [InlineData("hsla(120, 100%, 50%, 0.5)")]
        [InlineData("hsv(300, 100%, 25%)")]
        [InlineData("hsva(300, 100%, 25%, 0.75)")]
        [InlineData("#40ff8844")]
        [InlineData("Green")]
        public void Parse_Parses_All_Color_Format_Brushes(string input)
        {
            var brush = Brush.Parse(input);
            Assert.IsAssignableFrom<ISolidColorBrush>(brush);

            // The ColorTests already validate all color formats are parsed properly
            // Since Brush.Parse() forwards to Color.Parse() we don't need to repeat this
            // We can simply check if the parsed Brush's color matches what Color.Parse provides
            var expected = Color.Parse(input);
            Assert.Equal(expected, (brush as ISolidColorBrush)?.Color);
        }

        [Fact]
        public void Changing_Opacity_Raises_Invalidated()
        {
            var target = new SolidColorBrush();

            RenderResourceTestHelper.AssertResourceInvalidation(target, () => { target.Opacity = 0.5; });
        }

        [Fact]
        public void Changing_Transform_Angle_Updates_Server_Brush_Transform()
        {
            var transform = new RotateTransform(0);
            AssertServerBrushTransformUpdated(transform, () => transform.Angle = 90);
        }

        [Fact]
        public void Changing_Transform_CenterX_Updates_Server_Brush_Transform()
        {
            var transform = new RotateTransform(90);
            AssertServerBrushTransformUpdated(transform, () => transform.CenterX = 10);
        }

        [Fact]
        public void Changing_Transform_CenterY_Updates_Server_Brush_Transform()
        {
            var transform = new RotateTransform(90);
            AssertServerBrushTransformUpdated(transform, () => transform.CenterY = 10);
        }

        [Fact]
        public void Changing_Transform_Scale_Updates_Server_Brush_Transform()
        {
            var transform = new ScaleTransform(1, 1);
            AssertServerBrushTransformUpdated(transform, () => transform.ScaleX = 2);
        }

        [Fact]
        public void Changing_Transform_Translate_Updates_Server_Brush_Transform()
        {
            var transform = new TranslateTransform(0, 0);
            AssertServerBrushTransformUpdated(transform, () => transform.X = 15);
        }

        [Fact]
        public void Changing_Transform_Matrix_Updates_Server_Brush_Transform()
        {
            var transform = new MatrixTransform();
            AssertServerBrushTransformUpdated(transform, () => transform.Matrix = Matrix.CreateScale(2, 3));
        }

        [Fact]
        public void Changing_TransformGroup_Child_Updates_Server_Brush_Transform()
        {
            var rotate = new RotateTransform(0);
            var group = new TransformGroup { Children = { rotate } };
            AssertServerBrushTransformUpdated(group, () => rotate.Angle = 90);
        }

        [Fact]
        public void Released_Brush_Is_Removed_From_Shared_Transform_Observers()
        {
            var transform = new RotateTransform(0);
            var brush1 = new SolidColorBrush(Colors.Red) { Transform = transform };
            var brush2 = new SolidColorBrush(Colors.Blue) { Transform = transform };
            using var helper = new RenderResourceTestHelper();
            helper.AddToCompositor(brush1);
            helper.AddToCompositor(brush2);
            Render(helper);

            var serverTransform = (ServerCompositionSimpleTransform)((ICompositorSerializable)transform).TryGetServer(helper.Compositor)!;
            var serverBrush1 = GetServerBrush(helper, brush1);
            var serverBrush2 = GetServerBrush(helper, brush2);
            Assert.True(serverTransform.UnitTestHasObserver(serverBrush1));
            Assert.True(serverTransform.UnitTestHasObserver(serverBrush2));

            ((ICompositionRenderResource)brush1).ReleaseOnCompositor(helper.Compositor);
            Render(helper);

            Assert.False(serverTransform.UnitTestHasObserver(serverBrush1));
            Assert.True(serverTransform.UnitTestHasObserver(serverBrush2));
        }

        private static void AssertServerBrushTransformUpdated(Transform transform, Action mutate)
        {
            var brush = new SolidColorBrush(Colors.Red) { Transform = transform };
            using var helper = new RenderResourceTestHelper();
            helper.AddToCompositor(brush);
            Render(helper);

            var serverBrush = GetServerBrush(helper, brush);
            var before = serverBrush.Transform?.Value;
            Assert.Equal(transform.Value, before);

            mutate();
            Assert.NotEqual(before, transform.Value);
            Render(helper);

            Assert.Equal(transform.Value, serverBrush.Transform?.Value);
        }

        private static ServerCompositionSimpleBrush GetServerBrush(RenderResourceTestHelper helper, Brush brush) =>
            (ServerCompositionSimpleBrush)((ICompositorSerializable)brush).TryGetServer(helper.Compositor)!;

        private static void Render(RenderResourceTestHelper helper)
        {
            helper.Compositor.Commit();
            helper.Compositor.Server.Render(false);
        }
    }
}
