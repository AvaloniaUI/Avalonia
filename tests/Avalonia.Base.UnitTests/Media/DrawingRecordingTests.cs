using System;
using System.Threading;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Drawing;
using Avalonia.Rendering.SceneGraph;
using Avalonia.UnitTests;
using Avalonia.Utilities;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.Media;

public class DrawingRecordingTests : ScopedTestBase
{
    [Fact]
    public void Create_Returns_NonNull()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        Assert.NotNull(recording);
        Assert.False(recording.IsDisposed);
        Assert.Null(recording.Compositor);
        recording.Dispose();
    }

    [Fact]
    public void Empty_Recording_Returns_NonNull()
    {
        var recording = DrawingRecording.Create(_ => { });

        Assert.NotNull(recording);
        Assert.False(recording.IsDisposed);
        recording.Dispose();
    }

    [Fact]
    public void Empty_Recording_Has_Default_Bounds()
    {
        var recording = DrawingRecording.Create(_ => { });

        Assert.Equal(default, recording.Bounds);
        recording.Dispose();
    }

    [Fact]
    public void Bounds_Available_Immediately()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        var bounds = recording.Bounds;
        Assert.Equal(new Rect(10, 10, 100, 50), bounds);
        recording.Dispose();
    }

    [Fact]
    public void Multiple_Primitives_Union_Bounds()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 50, 50));
            ctx.DrawRectangle(Brushes.Blue, null, new Rect(100, 100, 50, 50));
        });

        var bounds = recording.Bounds;
        Assert.Equal(new Rect(0, 0, 150, 150), bounds);
        recording.Dispose();
    }

    [Fact]
    public void Nested_Recordings_Work()
    {
        var inner = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Green, null, new Rect(0, 0, 20, 20));
        });

        var outer = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(inner);
            ctx.DrawRectangle(Brushes.Red, null, new Rect(30, 30, 20, 20));
        });

        Assert.NotNull(outer);
        outer.Dispose();
        inner.Dispose();
    }

    [Fact]
    public void HitTest_Inside_Returns_True()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        Assert.True(recording.HitTest(new Point(50, 30)));
        recording.Dispose();
    }

    [Fact]
    public void HitTest_Outside_Returns_False()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        Assert.False(recording.HitTest(new Point(0, 0)));
        recording.Dispose();
    }

    [Fact]
    public void HitTest_Geometry_Intersecting_Reports_Intersection()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        Assert.True(recording.HitTest(new RectangleGeometry(new Rect(40, 20, 20, 20))) > IntersectionResult.Empty);
    }

    [Fact]
    public void HitTest_Geometry_Outside_Reports_No_Intersection()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        Assert.False(recording.HitTest(new RectangleGeometry(new Rect(200, 200, 20, 20))) > IntersectionResult.Empty);
    }

    [Fact]
    public void HitTest_Geometry_Finds_Content_Behind_A_Missed_Shape()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
            ctx.DrawRectangle(Brushes.Red, null, new Rect(100, 100, 10, 10));
        });

        Assert.True(recording.HitTest(new RectangleGeometry(new Rect(102, 102, 2, 2))) > IntersectionResult.Empty);
    }

    [Fact]
    public void HitTest_Geometry_Reports_Empty_When_Nothing_Is_Hit()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
        var geometry = new RectangleGeometry(new Rect(500, 500, 5, 5));

        using var empty = DrawingRecording.Create(_ => { });
        using var child = DrawingRecording.Create(ctx =>
            ctx.DrawGeometry(Brushes.Red, null, new RectangleGeometry(new Rect(0, 0, 10, 10))));
        using var parent = DrawingRecording.Create(ctx => ctx.DrawRecording(child));

        Assert.Equal(IntersectionResult.Empty, empty.HitTest(geometry));
        Assert.Equal(IntersectionResult.Empty, child.HitTest(geometry));
        Assert.Equal(IntersectionResult.Empty, parent.HitTest(geometry));
    }

    [Fact]
    public void Disposed_Recording_Throws_On_Bounds()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        recording.Dispose();
        Assert.True(recording.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => recording.Bounds);
    }

    [Fact]
    public void Disposed_Recording_Throws_On_HitTest()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        recording.Dispose();
        Assert.Throws<ObjectDisposedException>(() => recording.HitTest(default(Point)));
    }

    [Fact]
    public void Recording_With_Transform_Has_Correct_Bounds()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            using (ctx.PushTransform(Matrix.CreateTranslation(10, 10)))
            {
                ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 50, 50));
            }
        });

        var bounds = recording.Bounds;
        Assert.Equal(new Rect(10, 10, 50, 50), bounds);
        recording.Dispose();
    }

    [Fact]
    public void Recording_With_Clip_And_Opacity()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            using (ctx.PushOpacity(0.5))
            using (ctx.PushClip(new Rect(0, 0, 200, 200)))
            {
                ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 100));
            }
        });

        var bounds = recording.Bounds;
        Assert.Equal(new Rect(10, 10, 100, 100), bounds);
        recording.Dispose();
    }

    [Fact]
    public void Recording_With_Pen_Has_Inflated_Bounds()
    {
        var pen = new ImmutablePen(Brushes.Black, 2);
        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(null, pen, new Rect(10, 10, 100, 50));
        });

        var bounds = recording.Bounds;
        Assert.True(bounds.Width >= 100);
        Assert.True(bounds.Height >= 50);
        recording.Dispose();
    }

    [Fact]
    public void DrawRecording_With_Matrix_Translates_Bounds()
    {
        using var inner = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        using var outer = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(inner, Matrix.CreateTranslation(100, 100));
        });

        Assert.Equal(new Rect(100, 100, 10, 10), outer.Bounds);
    }

    [Fact]
    public void DrawRecording_With_Matrix_Scales_Bounds()
    {
        using var inner = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        using var outer = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(inner, Matrix.CreateScale(3, 2));
        });

        Assert.Equal(new Rect(0, 0, 30, 20), outer.Bounds);
    }

    [Fact]
    public void DrawRecording_With_Identity_Matrix_Matches_Unmatrixed()
    {
        using var inner = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 20, 30, 40));
        });

        using var withMatrix = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(inner, Matrix.Identity);
        });

        using var withoutMatrix = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(inner);
        });

        Assert.Equal(withoutMatrix.Bounds, withMatrix.Bounds);
    }

    [Fact]
    public void DrawRecording_With_Matrix_HitTest_Uses_Transformed_Bounds()
    {
        using var inner = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        using var outer = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(inner, Matrix.CreateTranslation(100, 100));
        });

        Assert.True(outer.HitTest(new Point(105, 105)));
        Assert.False(outer.HitTest(new Point(5, 5)));
    }

    [Fact]
    public void DrawRecording_With_Matrix_Geometry_HitTest_Uses_Transformed_Bounds()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        using var inner = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        using var outer = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(inner, Matrix.CreateTranslation(100, 100));
        });

        Assert.True(outer.HitTest(new RectangleGeometry(new Rect(105, 105, 10, 10))) > IntersectionResult.Empty);
        Assert.False(outer.HitTest(new RectangleGeometry(new Rect(5, 5, 10, 10))) > IntersectionResult.Empty);
    }

    [Fact]
    public void Disposed_Recording_Throws_On_Geometry_HitTest()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        recording.Dispose();
        Assert.Throws<ObjectDisposedException>(() => recording.HitTest(new RectangleGeometry(new Rect(0, 0, 1, 1))));
    }

    [Fact]
    public void DrawRecording_With_Matrix_Throws_OnNull()
    {
        using var outer = DrawingRecording.Create(_ => { });

        Assert.Throws<ArgumentNullException>(() =>
        {
            using var _ = DrawingRecording.Create(ctx =>
            {
                ctx.DrawRecording(null!, Matrix.CreateTranslation(10, 10));
            });
        });
    }

    [Fact]
    public void Immutable_Parent_Bounds_Include_Nested_Immutable_Child()
    {
        using var child = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        using var parent = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(child);
        });

        Assert.Equal(new Rect(10, 10, 100, 50), parent.Bounds);
        Assert.True(parent.HitTest(new Point(50, 30)));
    }

    [Fact]
    public void DrawRecording_Throws_On_Disposed_Immutable_Recording()
    {
        var child = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });
        child.Dispose();

        Assert.Throws<ObjectDisposedException>(() =>
        {
            using var _ = DrawingRecording.Create(ctx =>
            {
                ctx.DrawRecording(child);
            });
        });
    }

    [Fact]
    public void GetBounds_Identity_Matches_Bounds()
    {
        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 20, 30, 40));
        });

        Assert.Equal(recording.Bounds, recording.GetBounds(Matrix.Identity));
    }

    [Fact]
    public void GetBounds_Translate_Offsets_Bounds()
    {
        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        Assert.Equal(
            new Rect(100, 200, 10, 10),
            recording.GetBounds(Matrix.CreateTranslation(100, 200)));
    }

    [Fact]
    public void GetBounds_Scale_Scales_Bounds()
    {
        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 20, 30, 40));
        });

        Assert.Equal(
            new Rect(20, 60, 60, 120),
            recording.GetBounds(Matrix.CreateScale(2, 3)));
    }

    [Fact]
    public void GetBounds_Rotate_Gives_Tight_Union_Of_Per_Item_Aabb()
    {
        // Two small shapes at opposite corners. Under 45° rotation about origin,
        // the per-item-AABB union is much tighter than the AABB of the unrotated
        // union — the rotated unioned-rect spans the full 144-unit diagonal width
        // while the per-item AABBs each stay near the rotation axis.
        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(-1, -1, 2, 2));
            ctx.DrawRectangle(Brushes.Red, null, new Rect(99, 99, 2, 2));
        });

        var tight = recording.GetBounds(Matrix.CreateRotation(Math.PI / 4));
        var loose = recording.Bounds.TransformToAABB(Matrix.CreateRotation(Math.PI / 4));

        // Tight bounds should be dramatically smaller in area than the loose AABB.
        var tightArea = tight.Width * tight.Height;
        var looseArea = loose.Width * loose.Height;
        Assert.True(
            tightArea < looseArea / 10,
            $"tight area {tightArea:F1} should be at least 10x smaller than loose {looseArea:F1}");
    }

    [Fact]
    public void GetBounds_Empty_Recording_Returns_Default()
    {
        using var recording = DrawingRecording.Create(_ => { });

        Assert.Equal(default, recording.GetBounds(Matrix.CreateTranslation(100, 100)));
    }

    [Fact]
    public void GetBounds_Throws_On_Disposed()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });
        recording.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => recording.GetBounds(Matrix.Identity));
    }

    [Fact]
    public void Shared_Ownership_Does_Not_Dispose_Child()
    {
        var child = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        var parent = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(child, DrawingRecordingOwnership.Shared);
        });

        parent.Dispose();

        Assert.False(child.IsDisposed);
        child.Dispose();
    }

    [Fact]
    public void Owned_Ownership_Disposes_Child_With_Parent()
    {
        var child = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        var parent = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(child, DrawingRecordingOwnership.Owned);
        });

        Assert.False(child.IsDisposed);
        parent.Dispose();

        Assert.True(child.IsDisposed);
    }

    [Fact]
    public void Owned_Ownership_Disposes_Transitively()
    {
        var grandchild = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });
        var child = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(grandchild, DrawingRecordingOwnership.Owned);
        });
        var parent = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(child, DrawingRecordingOwnership.Owned);
        });

        parent.Dispose();

        Assert.True(child.IsDisposed);
        Assert.True(grandchild.IsDisposed);
    }

    [Fact]
    public void Owned_Ownership_Handles_Double_Reference()
    {
        var child = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        var parent = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(child, DrawingRecordingOwnership.Owned);
            // Referenced twice as Owned — dispose must be idempotent (not duplicated).
            ctx.DrawRecording(child, DrawingRecordingOwnership.Owned);
        });

        parent.Dispose();
        Assert.True(child.IsDisposed);
    }

    [Fact]
    public void Owned_Ownership_With_Matrix_Overload()
    {
        var child = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        var parent = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(child, Matrix.CreateTranslation(50, 50),
                DrawingRecordingOwnership.Owned);
        });

        parent.Dispose();
        Assert.True(child.IsDisposed);
    }

    [Fact]
    public void DrawRecording_Ownership_Throws_On_Null()
    {
        Assert.Throws<ArgumentNullException>(() =>
        {
            using var _ = DrawingRecording.Create(ctx =>
            {
                ctx.DrawRecording(null!, DrawingRecordingOwnership.Owned);
            });
        });
    }

    [Fact]
    public void DrawRecording_Ownership_Throws_On_Disposed()
    {
        var child = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });
        child.Dispose();

        Assert.Throws<ObjectDisposedException>(() =>
        {
            using var _ = DrawingRecording.Create(ctx =>
            {
                ctx.DrawRecording(child, DrawingRecordingOwnership.Owned);
            });
        });
    }

    private static IBrush? ReplayAndCaptureBrush(DrawingRecording recording)
    {
        var mockImpl = new Mock<IDrawingContextImpl>();
        mockImpl.Setup(x => x.Transform).Returns(Matrix.Identity);
        IBrush? captured = null;
        mockImpl.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Callback<IBrush?, IPen?, RoundedRect, BoxShadows>((b, _, _, _) => captured = b);

        using (var platformCtx = new PlatformDrawingContext(mockImpl.Object, false))
            platformCtx.DrawRecording(recording);

        return captured;
    }

    [Fact]
    public void Immutable_Create_Snapshots_Mutable_Brush()
    {
        var brush = new SolidColorBrush(Colors.Red);
        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(brush, null, new Rect(0, 0, 100, 50));
        });

        // Later mutations must not leak into the immutable recording.
        brush.Color = Colors.Blue;

        var captured = ReplayAndCaptureBrush(recording);
        var immutable = Assert.IsType<ImmutableSolidColorBrush>(captured);
        Assert.Equal(Colors.Red, immutable.Color);
    }

    [Fact]
    public void Immutable_Create_Snapshots_Mutable_Pen()
    {
        var pen = new Pen(new SolidColorBrush(Colors.Red), 4);
        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawLine(pen, new Point(0, 50), new Point(100, 50));
        });

        var boundsBefore = recording.Bounds;

        // Mutating the live pen must not affect the recording's bounds.
        pen.Thickness = 40;

        Assert.Equal(boundsBefore, recording.Bounds);
    }

    [Fact]
    public void Immutable_Create_Snapshots_Scene_Brush()
    {
        using var source = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Lime, null, new Rect(0, 0, 8, 8));
        });
        var pattern = new DrawingRecordingBrush(source) { TileMode = TileMode.Tile };

        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(pattern, null, new Rect(0, 0, 100, 100));
        });

        // The live scene brush is an AvaloniaObject and cannot be touched at
        // replay time; the recording must capture an immutable content snapshot.
        var captured = ReplayAndCaptureBrush(recording);
        Assert.NotNull(captured);
        Assert.NotSame(pattern, captured);
        Assert.IsAssignableFrom<IImmutableBrush>(captured);
    }

    private sealed class FakeBrush : IBrush
    {
        public double Opacity => 1;
        public ITransform? Transform => null;
        public RelativePoint TransformOrigin => default;
        public ITransform? RelativeTransform => null;
    }

    [Fact]
    public void Immutable_Create_Throws_On_Brush_That_Cannot_Be_Snapshotted()
    {
        Assert.Throws<InvalidOperationException>(() => DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(new FakeBrush(), null, new Rect(0, 0, 10, 10));
        }));
    }

    [Fact]
    public void Owned_Children_Disposed_When_Record_Delegate_Throws()
    {
        var child = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        Assert.Throws<InvalidOperationException>(() => DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(child, DrawingRecordingOwnership.Owned);
            throw new InvalidOperationException("record failed");
        }));

        // Ownership transferred at the DrawRecording call; the failed recording
        // must not leak the child.
        Assert.True(child.IsDisposed);
    }

    [Fact]
    public void DrawRecording_With_Rotation_Has_Per_Item_Tight_Bounds()
    {
        // Two small far-apart squares: per-item transformed bounds stay narrow,
        // while transforming the child's overall AABB would be ~10x wider. This
        // verifies the matrix overload fuses into the recording node instead of
        // wrapping the child's united bounds in a transform.
        using var child = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
            ctx.DrawRectangle(Brushes.Red, null, new Rect(90, 90, 10, 10));
        });

        using var parent = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(child, Matrix.CreateRotation(Math.PI / 4));
        });

        Assert.Equal(new Rect(-8, 0, 16, 142), parent.Bounds);
    }

    [Fact]
    public void Disposing_A_Recording_Releases_Its_Bitmaps()
    {
        var bitmap = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var rect = new Rect(0, 0, 10, 10);
        var recording = DrawingRecording.Create(ctx => ctx.DrawBitmap(bitmap, 1, rect, rect));

        // The recording holds its own reference, next to the one this test owns.
        Assert.Equal(2, bitmap.RefCount);

        recording.Dispose();

        Assert.Equal(1, bitmap.RefCount);
    }

    [Fact]
    public void Embedded_Recording_Keeps_Its_Bitmaps_Until_The_Parent_Is_Disposed()
    {
        var bitmap = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var rect = new Rect(0, 0, 10, 10);
        var child = DrawingRecording.Create(ctx => ctx.DrawBitmap(bitmap, 1, rect, rect));
        var parent = DrawingRecording.Create(ctx => ctx.DrawRecording(child));

        // The parent still replays the child's content, so disposing the child alone
        // must not release what that content uses.
        child.Dispose();
        Assert.Equal(2, bitmap.RefCount);

        var context = new Mock<IDrawingContextImpl>();
        context.Setup(x => x.Transform).Returns(Matrix.Identity);
        parent.Render(context.Object);
        context.Verify(x => x.DrawBitmap(bitmap.Item, 1, rect, rect), Times.Once);

        parent.Dispose();
        Assert.Equal(1, bitmap.RefCount);
    }

    [Fact]
    public void Disposing_A_Recording_Releases_Its_Scene_Brush_Snapshots()
    {
        var bitmap = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var rect = new Rect(0, 0, 10, 10);
        var tile = DrawingRecording.Create(ctx => ctx.DrawBitmap(bitmap, 1, rect, rect));
        var brush = new DrawingRecordingBrush(tile);
        var recording = DrawingRecording.Create(ctx => ctx.DrawRectangle(brush, null, new Rect(0, 0, 100, 100)));

        // The recording snapshotted the brush, and that snapshot embeds the tile.
        tile.Dispose();
        Assert.Equal(2, bitmap.RefCount);

        recording.Dispose();
        Assert.Equal(1, bitmap.RefCount);
    }

    [Fact]
    public void Disposing_A_Recording_Releases_The_Scene_Brush_Snapshots_Of_Its_Pens()
    {
        var bitmap = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var rect = new Rect(0, 0, 10, 10);
        var tile = DrawingRecording.Create(ctx => ctx.DrawBitmap(bitmap, 1, rect, rect));
        var pen = new Pen(new DrawingRecordingBrush(tile), 4);
        var recording = DrawingRecording.Create(ctx => ctx.DrawLine(pen, new Point(0, 0), new Point(100, 0)));

        tile.Dispose();
        Assert.Equal(2, bitmap.RefCount);

        recording.Dispose();
        Assert.Equal(1, bitmap.RefCount);
    }

    [Fact]
    public void Bitmaps_Are_Released_When_The_Record_Delegate_Throws()
    {
        var bitmap = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var rect = new Rect(0, 0, 10, 10);

        Assert.Throws<InvalidOperationException>(() => DrawingRecording.Create(ctx =>
        {
            ctx.DrawBitmap(bitmap, 1, rect, rect);
            throw new InvalidOperationException("record failed");
        }));

        Assert.Equal(1, bitmap.RefCount);
    }

    /// <summary>Draws a counted bitmap together with a brush that cannot be snapshotted.</summary>
    private sealed class RejectedContentImage(IRef<IBitmapImpl> bitmap) : IImage
    {
        public Size Size => new(10, 10);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
            context.DrawBitmap(bitmap, 1, sourceRect, destRect);
            context.DrawRectangle(new FakeBrush(), null, destRect);
        }
    }

    [Fact]
    public void A_Rejected_Scene_Brush_Snapshot_Releases_Its_Bitmaps()
    {
        var bitmap = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var rect = new Rect(0, 0, 10, 10);
        var brush = new DrawingBrush(new ImageDrawing { ImageSource = new RejectedContentImage(bitmap), Rect = rect });

        // The snapshot has already taken its reference to the bitmap when it refuses the brush.
        Assert.Throws<InvalidOperationException>(() =>
            DrawingRecording.Create(ctx => ctx.DrawRectangle(brush, null, rect)));

        Assert.Equal(1, bitmap.RefCount);
    }

    [Fact]
    public void A_Rejected_Pen_Brush_Snapshot_Releases_Its_Bitmaps()
    {
        var bitmap = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var rect = new Rect(0, 0, 10, 10);
        var brush = new DrawingBrush(new ImageDrawing { ImageSource = new RejectedContentImage(bitmap), Rect = rect });
        var pen = new Pen(brush, 4);

        Assert.Throws<InvalidOperationException>(() =>
            DrawingRecording.Create(ctx => ctx.DrawLine(pen, new Point(0, 0), new Point(10, 0))));

        Assert.Equal(1, bitmap.RefCount);
    }

    public enum ImageBrushUse
    {
        MutableBrush,
        ImmutableBrush,
        MutablePen,
        ImmutablePen,
        OpacityMask
    }

    [Theory]
    [InlineData(ImageBrushUse.MutableBrush)]
    [InlineData(ImageBrushUse.ImmutableBrush)]
    [InlineData(ImageBrushUse.MutablePen)]
    [InlineData(ImageBrushUse.ImmutablePen)]
    [InlineData(ImageBrushUse.OpacityMask)]
    public void Recording_Keeps_The_Bitmap_Of_An_Image_Brush_Until_It_Is_Disposed(ImageBrushUse use)
    {
        var impl = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var bitmap = new Bitmap(impl);
        var brush = new ImageBrush(bitmap);
        var rect = new Rect(0, 0, 10, 10);
        var recording = DrawingRecording.Create(ctx =>
        {
            switch (use)
            {
                case ImageBrushUse.MutableBrush:
                    ctx.DrawRectangle(brush, null, rect);
                    break;
                case ImageBrushUse.ImmutableBrush:
                    ctx.DrawRectangle(brush.ToImmutable(), null, rect);
                    break;
                case ImageBrushUse.MutablePen:
                    ctx.DrawRectangle(null, new Pen(brush, 2), rect);
                    break;
                case ImageBrushUse.ImmutablePen:
                    ctx.DrawRectangle(null, new ImmutablePen(brush.ToImmutable(), 2), rect);
                    break;
                case ImageBrushUse.OpacityMask:
                    using (ctx.PushOpacityMask(brush, rect))
                        ctx.DrawRectangle(Brushes.Red, null, rect);
                    break;
            }
        });

        bitmap.Dispose();
        Assert.Equal(2, impl.RefCount);

        IBrush? drawn = null;
        var context = new Mock<IDrawingContextImpl>();
        context.Setup(x => x.Transform).Returns(Matrix.Identity);
        context.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Callback<IBrush?, IPen?, RoundedRect, BoxShadows>((b, p, _, _) => drawn ??= b ?? p?.Brush);
        context.Setup(x => x.PushOpacityMask(It.IsAny<IBrush>(), It.IsAny<Rect>()))
            .Callback<IBrush, Rect>((b, _) => drawn = b);
        recording.Render(context.Object);

        Assert.Same(impl.Item, Assert.IsAssignableFrom<IImageBrush>(drawn).Source?.GetBitmap());

        recording.Dispose();
        Assert.Equal(1, impl.RefCount);
    }

    [Fact]
    public void Image_Brush_Bitmaps_Are_Released_When_The_Record_Delegate_Throws()
    {
        var impl = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var bitmap = new Bitmap(impl);

        Assert.Throws<InvalidOperationException>(() => DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(new ImageBrush(bitmap), null, new Rect(0, 0, 10, 10));
            throw new InvalidOperationException("record failed");
        }));

        Assert.Equal(2, impl.RefCount);
    }

    [Fact]
    public void Create_Closes_Scopes_Left_Open_By_The_Record_Delegate()
    {
        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.PushOpacity(0.5);
            ctx.PushClip(new Rect(0, 0, 100, 100));
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        var context = new Mock<IDrawingContextImpl>();
        recording.Render(context.Object);
        context.Verify(x => x.PopClip(), Times.Once);
        context.Verify(x => x.PopOpacity(), Times.Once);
    }

    [Fact]
    public void Geometry_Hit_Test_Applies_The_Transforms_Of_Parent_And_Child()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        using var child = DrawingRecording.Create(ctx =>
        {
            using (ctx.PushTransform(Matrix.CreateTranslation(50, 0)))
                ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });
        using var parent = DrawingRecording.Create(ctx =>
            ctx.DrawRecording(child, Matrix.CreateTranslation(100, 0)));

        Assert.Equal(IntersectionResult.FullyContains,
            parent.HitTest(new RectangleGeometry(new Rect(152, 2, 2, 2))));
        Assert.Equal(IntersectionResult.Empty,
            parent.HitTest(new RectangleGeometry(new Rect(102, 2, 2, 2))));
    }

    [Fact]
    public void Geometry_Hit_Test_Ignores_Empty_Children()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        using var empty = DrawingRecording.Create(_ => { });
        using var parent = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(empty);
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        Assert.Equal(IntersectionResult.FullyInside,
            parent.HitTest(new RectangleGeometry(new Rect(-5, -5, 30, 30))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Bounds_Of_A_Scaled_Child_Are_Rounded_After_Scaling(bool pushTransform)
    {
        var scale = Matrix.CreateScale(100, 100);
        using var child = DrawingRecording.Create(ctx =>
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0.25, 0.25, 0.5, 0.5)));
        using var parent = DrawingRecording.Create(ctx =>
        {
            if (pushTransform)
            {
                using (ctx.PushTransform(scale))
                    ctx.DrawRecording(child);
            }
            else
                ctx.DrawRecording(child, scale);
        });

        Assert.Equal(new Rect(25, 25, 50, 50), parent.Bounds);
    }

    private sealed class CallbackOperation(Action callback) : ICustomDrawOperation
    {
        private bool _disposed;

        public Rect Bounds => new(0, 0, 10, 10);

        public void Dispose() => _disposed = true;

        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);

        public bool HitTest(Point p)
        {
            Use();
            return false;
        }

        public void Render(ImmediateDrawingContext context) => Use();

        private void Use()
        {
            callback();
            Assert.False(_disposed);
        }
    }

    private static DrawingRecording RecordCollectingOperations()
    {
        // The second operation is read from the stream after the first one ran the finalizers.
        return DrawingRecording.Create(ctx =>
        {
            ctx.Custom(new CallbackOperation(Collect));
            ctx.Custom(new CallbackOperation(static () => { }));
        });

        static void Collect()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }

    // Lifetimes only end early in optimized code, so these two guard release builds.
    [Fact]
    public void Unreferenced_Recording_Stays_Alive_While_It_Is_Drawn()
    {
        var impl = new Mock<IDrawingContextImpl>();
        impl.SetupProperty(x => x.Transform, Matrix.Identity);
        using var context = new PlatformDrawingContext(impl.Object, false);

        // Errors of an operation are logged, so a lost second one is what the replay itself throws.
        context.DrawRecording(RecordCollectingOperations());
    }

    [Fact]
    public void Unreferenced_Recording_Stays_Alive_While_It_Is_Hit_Tested()
    {
        Assert.False(RecordCollectingOperations().HitTest(new Point(1, 1)));
    }

    [Fact]
    public void Custom_Operation_Is_Not_Rendered_By_Two_Threads_At_Once()
    {
        var active = 0;
        var overlapped = false;
        using var entered = new ManualResetEventSlim();
        using var recording = DrawingRecording.Create(ctx => ctx.Custom(new CallbackOperation(() =>
        {
            overlapped |= Interlocked.Increment(ref active) > 1;
            entered.Set();
            Thread.Sleep(100);
            Interlocked.Decrement(ref active);
        })));

        void Render()
        {
            var impl = new Mock<IDrawingContextImpl>();
            impl.SetupProperty(x => x.Transform, Matrix.Identity);
            recording.Render(impl.Object);
        }

        var other = new Thread(Render);
        other.Start();
        entered.Wait(TestContext.Current.CancellationToken);
        Render();
        other.Join();

        Assert.False(overlapped);
    }

    [Fact]
    public void Deepest_Allowed_Nesting_Can_Be_Read_On_A_Small_Stack()
    {
        Exception? error = null;
        // The stack of the main thread on Windows.
        var thread = new Thread(() => error = Record.Exception(ReadNested), 1024 * 1024);
        thread.Start();
        thread.Join();
        Assert.Null(error);

        static void ReadNested()
        {
            var recording = DrawingRecording.Create(
                ctx => ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10)));
            for (var i = 0; i < RenderDataStream.MaxNestingDepth; i++)
            {
                var inner = recording;
                recording = Nest(inner);
                inner.Dispose();
            }

            Assert.Equal(new Rect(0, 0, 10, 10), recording.Bounds);
            Assert.True(recording.HitTest(new Point(5, 5)));
            var impl = new Mock<IDrawingContextImpl>();
            impl.SetupProperty(x => x.Transform, Matrix.Identity);
            recording.Render(impl.Object);
            Assert.Throws<InvalidOperationException>(() => Nest(recording));
            recording.Dispose();
        }

        static DrawingRecording Nest(DrawingRecording inner) => DrawingRecording.Create(ctx =>
        {
            // Scopes take stack space as well.
            for (var i = 0; i < 64; i++)
                ctx.PushOpacity(0.99);
            ctx.DrawRecording(inner);
        });
    }
}
