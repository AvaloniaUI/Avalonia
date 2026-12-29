using System.Globalization;
using System.IO;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Visuals.Platform;
using Moq;
using Xunit;
using Avalonia.UnitTests;

namespace Avalonia.Base.UnitTests.Media
{
    public class PathMarkupParserTests : ScopedTestBase
    {
        [Fact]
        public void Parses_Move()
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse("M10 10");

                Assert.NotNull(pathGeometry.Figures);
                var figure = pathGeometry.Figures[0];

                Assert.Equal(new Point(10, 10), figure.StartPoint);
            }
        }

        [Fact]
        public void Parses_Line()
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse("M0 0L10 10");

                Assert.NotNull(pathGeometry.Figures);
                var figure = pathGeometry.Figures[0];

                Assert.NotNull(figure.Segments);
                var segment = figure.Segments[0];

                Assert.IsType<LineSegment>(segment);

                var lineSegment = (LineSegment)segment;

                Assert.Equal(new Point(10, 10), lineSegment.Point);
            }
        }

        [Fact]
        public void Parses_Close()
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse("M0 0L10 10z");

                Assert.NotNull(pathGeometry.Figures);
                var figure = pathGeometry.Figures[0];

                Assert.True(figure.IsClosed);
            }
        }

        [Fact]
        public void Parses_FillMode_Before_Move()
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse("F 1M0,0");

                Assert.Equal(FillRule.NonZero, pathGeometry.FillRule);
            }
        }

        [Theory]
        [InlineData("M0 0 10 10 20 20")]
        [InlineData("M0,0 10,10 20,20")]
        [InlineData("M0,0,10,10,20,20")]
        public void Parses_Implicit_Line_Command_After_Move(string pathData)
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse(pathData);

                Assert.NotNull(pathGeometry.Figures);
                var figure = pathGeometry.Figures[0];

                Assert.NotNull(figure.Segments);
                var segment = figure.Segments[0];

                Assert.IsType<LineSegment>(segment);

                var lineSegment = (LineSegment)segment;

                Assert.Equal(new Point(10, 10), lineSegment.Point);

                segment = figure.Segments[1];

                Assert.IsType<LineSegment>(segment);

                lineSegment = (LineSegment)segment;

                Assert.Equal(new Point(20, 20), lineSegment.Point);
            }
        }

        [Theory]
        [InlineData("m0 0 10 10 20 20")]
        [InlineData("m0,0 10,10 20,20")]
        [InlineData("m0,0,10,10,20,20")]
        public void Parses_Implicit_Line_Command_After_Relative_Move(string pathData)
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse(pathData);

                Assert.NotNull(pathGeometry.Figures);
                var figure = pathGeometry.Figures[0];

                Assert.NotNull(figure.Segments);
                var segment = figure.Segments[0];

                Assert.IsType<LineSegment>(segment);

                var lineSegment = (LineSegment)segment;

                Assert.Equal(new Point(10, 10), lineSegment.Point);

                segment = figure.Segments[1];

                Assert.IsType<LineSegment>(segment);

                lineSegment = (LineSegment)segment;

                Assert.Equal(new Point(30, 30), lineSegment.Point);
            }
        }

        [Fact]
        public void Parses_Scientific_Notation_Double()
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse("M -1.01725E-005 -1.01725e-005");

                Assert.NotNull(pathGeometry.Figures);
                var figure = pathGeometry.Figures[0];

                Assert.Equal(
                    new Point(
                        double.Parse("-1.01725E-005", NumberStyles.Float, CultureInfo.InvariantCulture),
                        double.Parse("-1.01725E-005", NumberStyles.Float, CultureInfo.InvariantCulture)),
                    figure.StartPoint);
            }
        }

        [Theory]
        [InlineData("M5.5.5 5.5.5 5.5.5")]
        [InlineData("F1M9.0771,11C9.1161,10.701,9.1801,10.352,9.3031,10L9.0001,10 9.0001,6.166 3.0001,9.767 3.0001,10 "
                    + "9.99999999997669E-05,10 9.99999999997669E-05,0 3.0001,0 3.0001,0.234 9.0001,3.834 9.0001,0 "
                    + "12.0001,0 12.0001,8.062C12.1861,8.043 12.3821,8.031 12.5941,8.031 15.3481,8.031 15.7961,9.826 "
                    + "15.9201,11L16.0001,16 9.0001,16 9.0001,12.562 9.0001,11z")] // issue #1708
        [InlineData("         M0 0")]
        [InlineData("F1 M24,14 A2,2,0,1,1,20,14 A2,2,0,1,1,24,14 z")] // issue #1107
        [InlineData("M0 0L10 10z")]
        [InlineData("M50 50 L100 100 L150 50")]
        [InlineData("M50 50L100 100L150 50")]
        [InlineData("M50,50 L100,100 L150,50")]
        [InlineData("M50 50 L-10 -10 L10 50")]
        [InlineData("M50 50L-10-10L10 50")]
        [InlineData("M50 50 L100 100 L150 50zM50 50 L70 70 L120 50z")]
        [InlineData("M 50 50 L 100 100 L 150 50")]
        [InlineData("M50 50 L100 100 L150 50 H200 V100Z")]
        [InlineData("M 80 200 A 100 50 45 1 0 100 50")]
        [InlineData(
            "F1 M 16.6309 18.6563C 17.1309 8.15625 29.8809 14.1563 29.8809 14.1563C 30.8809 11.1563 34.1308 11.4063" +
            " 34.1308 11.4063C 33.5 12 34.6309 13.1563 34.6309 13.1563C 32.1309 13.1562 31.1309 14.9062 31.1309 14.9" +
            "062C 41.1309 23.9062 32.6309 27.9063 32.6309 27.9062C 24.6309 24.9063 21.1309 22.1562 16.6309 18.6563 Z" +
            " M 16.6309 19.9063C 21.6309 24.1563 25.1309 26.1562 31.6309 28.6562C 31.6309 28.6562 26.3809 39.1562 18" +
            ".3809 36.1563C 18.3809 36.1563 18 38 16.3809 36.9063C 15 36 16.3809 34.9063 16.3809 34.9063C 16.3809 34" +
            ".9063 10.1309 30.9062 16.6309 19.9063 Z ")]
        [InlineData(
            "F1M16,12C16,14.209 14.209,16 12,16 9.791,16 8,14.209 8,12 8,11.817 8.03,11.644 8.054,11.467L6.585,10 4,10 " +
            "4,6.414 2.5,7.914 0,5.414 0,3.586 3.586,0 4.414,0 7.414,3 7.586,3 9,1.586 11.914,4.5 10.414,6 " +
            "12.461,8.046C14.45,8.278,16,9.949,16,12")]
        public void Should_Parse(string pathData)
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse(pathData);

                Assert.True(true);
            }
        }

        [Theory]
        [InlineData("M0 0L10 10")]
        [InlineData("M0 0L10 10z")]
        [InlineData("M0 0L10 10 \n ")]
        [InlineData("M0 0L10 10z \n ")]
        [InlineData("M0 0L10 10 ")]
        [InlineData("M0 0L10 10z ")]
        public void Should_AlwaysEndFigure(string pathData)
        {
            var context = new Mock<IGeometryContext>();

            using (var parser = new PathMarkupParser(context.Object))
            {
                parser.Parse(pathData);
            }

            context.Verify(v => v.EndFigure(It.IsAny<bool>()), Times.AtLeastOnce());
        }

        [Theory]
        [InlineData("M 5.5, 5 L 5.5, 5 L 5.5, 5")]
        [InlineData("F1 M 9.0771, 11 C 9.1161, 10.701 9.1801, 10.352 9.3031, 10 L 9.0001, 10 L 9.0001, 6.166 L 3.0001, 9.767 L 3.0001, 10 "
            + "L 9.99999999997669E-05, 10 L 9.99999999997669E-05, 0 L 3.0001, 0 L 3.0001, 0.234 L 9.0001, 3.834 L 9.0001, 0 "
            + "L 12.0001, 0 L 12.0001, 8.062 C 12.1861, 8.043 12.3821, 8.031 12.5941, 8.031 C 15.3481, 8.031 15.7961, 9.826 "
            + "15.9201, 11 L 16.0001, 16 L 9.0001, 16 L 9.0001, 12.562 L 9.0001, 11Z")]
        [InlineData("F1 M 24, 14 A 2, 2 0 1 1 20, 14 A 2, 2 0 1 1 24, 14Z")]
        [InlineData("M 0, 0 L 10, 10Z")]
        [InlineData("M 50, 50 L 100, 100 L 150, 50")]
        [InlineData("M 50, 50 L -10, -10 L 10, 50")]
        [InlineData("M 50, 50 L 100, 100 L 150, 50Z M 50, 50 L 70, 70 L 120, 50Z")]
        [InlineData("M 80, 200 A 100, 50 45 1 0 100, 50")]
        [InlineData("F1 M 16, 12 C 16, 14.209 14.209, 16 12, 16 C 9.791, 16 8, 14.209 8, 12 C 8, 11.817 8.03, 11.644 8.054, 11.467 L 6.585, 10 "
            + "L 4, 10 L 4, 6.414 L 2.5, 7.914 L 0, 5.414 L 0, 3.586 L 3.586, 0 L 4.414, 0 L 7.414, 3 L 7.586, 3 L 9, 1.586 L "
            + "11.914, 4.5 L 10.414, 6 L 12.461, 8.046 C 14.45, 8.278 16, 9.949 16, 12")]
        public void Parsed_Geometry_ToString_Should_Produce_Valid_Value(string pathData)
        {
            var target = PathGeometry.Parse(pathData);

            string output = target.ToString();

            Assert.Equal(pathData, output);
        }

        [Theory]
        [InlineData("M5.5.5 5.5.5 5.5.5", "M 5.5, 0.5 L 5.5, 0.5 L 5.5, 0.5")]
        [InlineData("F1 M24,14 A2,2,0,1,1,20,14 A2,2,0,1,1,24,14 z", "F1 M 24, 14 A 2, 2 0 1 1 20, 14 A 2, 2 0 1 1 24, 14Z")]
        [InlineData("F1M16,12C16,14.209 14.209,16 12,16 9.791,16 8,14.209 8,12 8,11.817 8.03,11.644 8.054,11.467L6.585,10 4,10 "
                    + "4,6.414 2.5,7.914 0,5.414 0,3.586 3.586,0 4.414,0 7.414,3 7.586,3 9,1.586 11.914,4.5 10.414,6 "
                    + "12.461,8.046C14.45,8.278,16,9.949,16,12",
                    "F1 M 16, 12 C 16, 14.209 14.209, 16 12, 16 C 9.791, 16 8, 14.209 8, 12 C 8, 11.817 8.03, 11.644 8.054, 11.467 L 6.585, 10 "
                    + "L 4, 10 L 4, 6.414 L 2.5, 7.914 L 0, 5.414 L 0, 3.586 L 3.586, 0 L 4.414, 0 L 7.414, 3 L 7.586, 3 L 9, 1.586 L "
                    + "11.914, 4.5 L 10.414, 6 L 12.461, 8.046 C 14.45, 8.278 16, 9.949 16, 12")]
        public void Parsed_Geometry_ToString_Should_Format_Value(string pathData, string formattedPathData)
        {
            var target = PathGeometry.Parse(pathData);

            string output = target.ToString();

            Assert.Equal(formattedPathData, output);
        }

        [Theory]
        [InlineData("0 0")]
        [InlineData("j")]
        public void Throws_InvalidDataException_On_None_Defined_Command(string pathData)
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                Assert.Throws<InvalidDataException>(() => parser.Parse(pathData));
            }
        }

        [Fact]
        public void CloseFigure_Should_Move_CurrentPoint_To_CreateFigurePoint()
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse("M10,10L100,100Z m10,10");

                Assert.NotNull(pathGeometry.Figures);
                Assert.Equal(2, pathGeometry.Figures.Count);

                var figure = pathGeometry.Figures[0];

                Assert.Equal(new Point(10, 10), figure.StartPoint);

                Assert.Equal(true, figure.IsClosed);

                Assert.NotNull(figure.Segments);
                Assert.Equal(new Point(100, 100), ((LineSegment)figure.Segments[0]).Point);

                figure = pathGeometry.Figures[1];

                Assert.Equal(new Point(20, 20), figure.StartPoint);
            }
        }

        [Fact]
        public void Should_Parse_Flags_Without_Separator()
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse("a.898.898 0 01.27.188");

                Assert.NotNull(pathGeometry.Figures);
                var figure = pathGeometry.Figures[0];

                var segments = figure.Segments;
                
                Assert.NotNull(segments);
                
                Assert.Equal(1, segments.Count);

                var arcSegment = segments[0];

                Assert.IsType<ArcSegment>(arcSegment);
            }
        }

        [Fact]
        public void Should_Handle_StartPoint_After_Empty_Figure()
        {
            var pathGeometry = new PathGeometry();
            using var context = new PathGeometryContext(pathGeometry);
            using var parser = new PathMarkupParser(context);
            parser.Parse("M50,50z l -5,-5");

            Assert.NotNull(pathGeometry.Figures);
            Assert.Equal(2, pathGeometry.Figures.Count);

            var firstFigure = pathGeometry.Figures[0];

            Assert.Equal(new Point(50, 50), firstFigure.StartPoint);

            var secondFigure = pathGeometry.Figures[1];

            Assert.Equal(new Point(50, 50), secondFigure.StartPoint);
        }

        private static PathFigures ParseFigures(string pathData)
        {
            var pathGeometry = new PathGeometry();
            using (var context = new PathGeometryContext(pathGeometry))
            using (var parser = new PathMarkupParser(context))
            {
                parser.Parse(pathData);
            }

            Assert.NotNull(pathGeometry.Figures);
            return pathGeometry.Figures;
        }

        private static PathSegments ParseSingleFigureSegments(string pathData)
        {
            var figure = Assert.Single(ParseFigures(pathData));

            Assert.NotNull(figure.Segments);
            return figure.Segments;
        }

        [Fact]
        public void Smooth_Cubic_Reflects_Previous_Cubic_Control_Point()
        {
            var segments = ParseSingleFigureSegments("M0,0 C10,10 20,10 30,0 S50,-10 60,0");

            var segment = Assert.IsType<BezierSegment>(segments[1]);

            Assert.Equal(new Point(40, -10), segment.Point1);
            Assert.Equal(new Point(50, -10), segment.Point2);
            Assert.Equal(new Point(60, 0), segment.Point3);
        }

        [Fact]
        public void Relative_Smooth_Cubic_Reflects_Previous_Cubic_Control_Point()
        {
            var segments = ParseSingleFigureSegments("M0,0 c10,10 20,10 30,0 s20,-10 30,0 s20,10 30,0");

            var first = Assert.IsType<BezierSegment>(segments[1]);
            var second = Assert.IsType<BezierSegment>(segments[2]);

            Assert.Equal(new Point(40, -10), first.Point1);
            Assert.Equal(new Point(50, -10), first.Point2);
            Assert.Equal(new Point(60, 0), first.Point3);

            Assert.Equal(new Point(70, 10), second.Point1);
            Assert.Equal(new Point(80, 10), second.Point2);
            Assert.Equal(new Point(90, 0), second.Point3);
        }

        [Theory]
        [InlineData("M0,0 C10,10 20,10 20,0 L30,0 S50,10 60,0")]
        [InlineData("M0,0 C10,10 20,10 20,0 H30 S50,10 60,0")]
        [InlineData("M0,0 C10,10 20,10 30,10 V0 S50,10 60,0")]
        [InlineData("M0,0 C10,10 20,10 20,0 A5,5 0 0 1 30,0 S50,10 60,0")]
        [InlineData("M0,0 C10,10 20,10 20,0 M30,0 S50,10 60,0")]
        [InlineData("M0,0 c10,10 20,10 20,0 l10,0 s20,10 30,0")]
        public void Smooth_Cubic_Uses_Current_Point_When_Previous_Command_Is_Not_Cubic(string pathData)
        {
            var figures = ParseFigures(pathData);
            var segments = figures[figures.Count - 1].Segments;

            Assert.NotNull(segments);
            var segment = Assert.IsType<BezierSegment>(segments[segments.Count - 1]);

            Assert.Equal(new Point(30, 0), segment.Point1);
            Assert.Equal(new Point(50, 10), segment.Point2);
            Assert.Equal(new Point(60, 0), segment.Point3);
        }

        [Fact]
        public void Smooth_Cubic_Uses_Current_Point_After_Quadratic()
        {
            var segments = ParseSingleFigureSegments("M0,0 Q10,10 20,0 S30,10 40,0");

            var segment = Assert.IsType<BezierSegment>(segments[1]);

            Assert.Equal(new Point(20, 0), segment.Point1);
            Assert.Equal(new Point(30, 10), segment.Point2);
            Assert.Equal(new Point(40, 0), segment.Point3);
        }

        [Theory]
        [InlineData("M0,0 C10,10 20,10 30,0 Z S50,10 60,0")]
        [InlineData("M0,0 c10,10 20,10 30,0 z s50,10 60,0")]
        public void Smooth_Cubic_Uses_Current_Point_After_Close(string pathData)
        {
            var figures = ParseFigures(pathData);

            Assert.Equal(2, figures.Count);
            Assert.Equal(new Point(0, 0), figures[1].StartPoint);

            var segments = figures[1].Segments;

            Assert.NotNull(segments);
            var segment = Assert.IsType<BezierSegment>(Assert.Single(segments));

            Assert.Equal(new Point(0, 0), segment.Point1);
            Assert.Equal(new Point(50, 10), segment.Point2);
            Assert.Equal(new Point(60, 0), segment.Point3);
        }

        [Fact]
        public void Smooth_Quadratic_Reflects_Previous_Quadratic_Control_Point()
        {
            var segments = ParseSingleFigureSegments("M0,0 Q10,10 20,0 T40,0 T60,0");

            var first = Assert.IsType<QuadraticBezierSegment>(segments[1]);
            var second = Assert.IsType<QuadraticBezierSegment>(segments[2]);

            Assert.Equal(new Point(30, -10), first.Point1);
            Assert.Equal(new Point(40, 0), first.Point2);
            Assert.Equal(new Point(50, 10), second.Point1);
            Assert.Equal(new Point(60, 0), second.Point2);
        }

        [Fact]
        public void Relative_Smooth_Quadratic_Reflects_Previous_Quadratic_Control_Point()
        {
            var segments = ParseSingleFigureSegments("M0,0 q10,10 20,0 t20,0 t20,0");

            var first = Assert.IsType<QuadraticBezierSegment>(segments[1]);
            var second = Assert.IsType<QuadraticBezierSegment>(segments[2]);

            Assert.Equal(new Point(30, -10), first.Point1);
            Assert.Equal(new Point(40, 0), first.Point2);
            Assert.Equal(new Point(50, 10), second.Point1);
            Assert.Equal(new Point(60, 0), second.Point2);
        }

        [Theory]
        [InlineData("M0,0 C1,1 2,2 3,3 T10,10")]
        [InlineData("M0,0 Q1,2 2,2 L3,3 T10,10")]
        [InlineData("M0,0 Q1,2 2,2 A1,1 0 0 1 3,3 T10,10")]
        [InlineData("M0,0 q1,2 2,2 l1,1 t7,7")]
        public void Smooth_Quadratic_Uses_Current_Point_When_Previous_Command_Is_Not_Quadratic(string pathData)
        {
            var segments = ParseSingleFigureSegments(pathData);

            var segment = Assert.IsType<QuadraticBezierSegment>(segments[segments.Count - 1]);

            Assert.Equal(new Point(3, 3), segment.Point1);
            Assert.Equal(new Point(10, 10), segment.Point2);
        }

        [Theory]
        [InlineData("M0,0 Q10,10 20,0 Z T40,0")]
        [InlineData("M0,0 q10,10 20,0 z t40,0")]
        public void Smooth_Quadratic_Uses_Current_Point_After_Close(string pathData)
        {
            var figures = ParseFigures(pathData);

            Assert.Equal(2, figures.Count);
            Assert.Equal(new Point(0, 0), figures[1].StartPoint);

            var segments = figures[1].Segments;

            Assert.NotNull(segments);
            var segment = Assert.IsType<QuadraticBezierSegment>(Assert.Single(segments));

            Assert.Equal(new Point(0, 0), segment.Point1);
            Assert.Equal(new Point(40, 0), segment.Point2);
        }

        [Theory]
        [InlineData("M0,0 T10,0 T20,0")]
        [InlineData("M0,0 t10,0 t10,0")]
        public void Smooth_Quadratic_Chain_Reflects_Implicit_Control_Point(string pathData)
        {
            var segments = ParseSingleFigureSegments(pathData);

            var first = Assert.IsType<QuadraticBezierSegment>(segments[0]);
            var second = Assert.IsType<QuadraticBezierSegment>(segments[1]);

            // The first T has no previous quadratic curve: its control point is the current point (0,0).
            Assert.Equal(new Point(0, 0), first.Point1);
            Assert.Equal(new Point(10, 0), first.Point2);

            // The second T reflects that control point about its start point (10,0).
            Assert.Equal(new Point(20, 0), second.Point1);
            Assert.Equal(new Point(20, 0), second.Point2);
        }
    }
}
