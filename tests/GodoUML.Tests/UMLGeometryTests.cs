using Godot;
using Xunit;

namespace GodoUML.Tests;

public class UMLGeometryTests
{
	private static readonly Vector2 Start = new(0.0f, 0.0f);
	private static readonly Vector2 End = new(100.0f, 0.0f);

	[Fact]
	public void DistanceToSegment_PointBesideSegment_MeasuresStraightAcross()
	{
		Assert.Equal(5.0f, UMLGeometry.DistanceToSegment(new Vector2(40.0f, 5.0f), Start, End), 4);
		Assert.Equal(5.0f, UMLGeometry.DistanceToSegment(new Vector2(40.0f, -5.0f), Start, End), 4);
	}

	[Fact]
	public void DistanceToSegment_PointBeyondEnd_MeasuresToNearestEnd()
	{
		Assert.Equal(5.0f, UMLGeometry.DistanceToSegment(new Vector2(-3.0f, 4.0f), Start, End), 4);
		Assert.Equal(5.0f, UMLGeometry.DistanceToSegment(new Vector2(103.0f, -4.0f), Start, End), 4);
	}

	[Fact]
	public void DistanceToSegment_PointOnSegment_IsZero()
	{
		Assert.Equal(0.0f, UMLGeometry.DistanceToSegment(new Vector2(70.0f, 0.0f), Start, End), 4);
	}

	[Fact]
	public void DistanceToSegment_DiagonalSegment_MeasuresPerpendicularDistance()
	{
		Vector2 end = new(10.0f, 10.0f);

		Assert.Equal(
			Mathf.Sqrt(2.0f) * 5.0f,
			UMLGeometry.DistanceToSegment(new Vector2(10.0f, 0.0f), Start, end),
			4
		);
	}

	[Fact]
	public void DistanceToSegment_ZeroLengthSegment_TreatsItAsPoint()
	{
		Assert.Equal(5.0f, UMLGeometry.DistanceToSegment(new Vector2(3.0f, 4.0f), Start, Start), 4);
	}

	private static readonly Rect2 Box = new(0.0f, 0.0f, 200.0f, 100.0f);

	private static void AssertNear(Vector2 expected, Vector2 actual)
	{
		Assert.Equal(expected.X, actual.X, 4);
		Assert.Equal(expected.Y, actual.Y, 4);
	}

	[Fact]
	public void ClipToRect_TargetOutside_ClipsToSideSegmentLeavesThrough()
	{
		Vector2 center = Box.GetCenter();

		AssertNear(new Vector2(200.0f, 50.0f), UMLGeometry.ClipToRect(Box, center, new Vector2(400.0f, 50.0f)));
		AssertNear(new Vector2(100.0f, 0.0f), UMLGeometry.ClipToRect(Box, center, new Vector2(100.0f, -300.0f)));
	}

	[Fact]
	public void ClipToRect_Diagonal_ClipsToNearerSide()
	{
		// Heading right and down at 45°, the line meets the bottom edge, 50
		// below the center, long before the right edge, 100 across.
		AssertNear(
			new Vector2(150.0f, 100.0f),
			UMLGeometry.ClipToRect(Box, Box.GetCenter(), new Vector2(400.0f, 350.0f))
		);
	}

	[Fact]
	public void ClipToRect_TargetInside_ReturnsTarget()
	{
		Vector2 inside = new(150.0f, 60.0f);

		Assert.Equal(inside, UMLGeometry.ClipToRect(Box, Box.GetCenter(), inside));
		Assert.Equal(Box.GetCenter(), UMLGeometry.ClipToRect(Box, Box.GetCenter(), Box.GetCenter()));
	}

	/// <summary>
	/// 1 for a point on the outline of the ellipse inscribed in <see cref="Box"/>.
	/// </summary>
	private static float EllipseEquation(Vector2 point)
	{
		Vector2 relative = (point - Box.GetCenter()) / (Box.Size / 2.0f);
		return relative.LengthSquared();
	}

	[Fact]
	public void ClipToEllipse_TargetAlongAxis_ClipsToEllipse()
	{
		Assert.Equal(new Vector2(200.0f, 50.0f), UMLGeometry.ClipToEllipse(Box, new Vector2(300.0f, 50.0f)));
		Assert.Equal(new Vector2(100.0f, 100.0f), UMLGeometry.ClipToEllipse(Box, new Vector2(100.0f, 200.0f)));
	}

	[Fact]
	public void ClipToEllipse_DiagonalTarget_ClipsToEllipse()
	{
		Vector2 clipped = UMLGeometry.ClipToEllipse(Box, new Vector2(300.0f, 250.0f));

		Assert.Equal(1.0f, EllipseEquation(clipped), 4);
		Assert.Equal(clipped.X - 100.0f, clipped.Y - 50.0f, 4);
	}

	[Fact]
	public void ClipToEllipse_TargetInside_ReturnsTarget()
	{
		Vector2 inside = new(110.0f, 50.0f);

		Assert.Equal(inside, UMLGeometry.ClipToEllipse(Box, inside));
		Assert.Equal(Box.GetCenter(), UMLGeometry.ClipToEllipse(Box, Box.GetCenter()));
	}

	[Fact]
	public void GetEllipsePoints_PlacesPointsOnOutline()
	{
		Vector2[] points = UMLGeometry.GetEllipsePoints(Box, 32);

		Assert.Equal(32, points.Length);
		Assert.Equal(new Vector2(200.0f, 50.0f), points[0]);
		Assert.All(points, point => Assert.Equal(1.0f, EllipseEquation(point), 4));
	}

	private static readonly Rect2 Obstacle = new(new Vector2(100.0f, 100.0f), new Vector2(160.0f, 100.0f));

	private static bool Hits(Vector2 start, Vector2 end) =>
		UMLGeometry.SegmentIntersectsRect(start, end, Obstacle);

	[Fact]
	public void SegmentIntersectsRect_SegmentRunningThrough_ReturnsTrue()
	{
		Assert.True(Hits(new(0.0f, 150.0f), new(400.0f, 150.0f)));
		Assert.True(Hits(new(0.0f, 0.0f), new(400.0f, 300.0f)));
	}

	[Fact]
	public void SegmentIntersectsRect_SegmentEndingInside_ReturnsTrue()
	{
		Assert.True(Hits(new(0.0f, 0.0f), new(150.0f, 150.0f)));
	}

	[Fact]
	public void SegmentIntersectsRect_SegmentTouchingOutline_ReturnsTrue()
	{
		Assert.True(Hits(new(0.0f, 100.0f), new(400.0f, 100.0f)));
	}

	[Fact]
	public void SegmentIntersectsRect_SegmentPassingBeside_ReturnsFalse()
	{
		Assert.False(Hits(new(0.0f, 50.0f), new(400.0f, 50.0f)));
		Assert.False(Hits(new(300.0f, 0.0f), new(300.0f, 400.0f)));
	}

	[Fact]
	public void SegmentIntersectsRect_SegmentPassingCornerDiagonally_ReturnsFalse()
	{
		// The line x + y = 180 passes the top-left corner (100, 100) on the outside.
		Assert.False(Hits(new(0.0f, 180.0f), new(180.0f, 0.0f)));
	}

	[Fact]
	public void SegmentIntersectsRect_SegmentStoppingShort_ReturnsFalse()
	{
		Assert.False(Hits(new(0.0f, 150.0f), new(90.0f, 150.0f)));
	}

	private const float TextMargin = 4.0f;
	private const float Ending = 16.0f;
	private static readonly Vector2 TextSize = new(40.0f, 14.0f);

	/// <summary>The node the multiplicity tests' lines leave.</summary>
	private static readonly Rect2 Node = new(0.0f, 0.0f, 100.0f, 50.0f);

	private static Vector2[] Corners(Rect2 box)
	{
		return [box.Position, new(box.End.X, box.Position.Y), box.End, new(box.Position.X, box.End.Y)];
	}

	/// <summary>
	/// Every corner of the box is at least the margin away from the line, on
	/// the line's text side.
	/// </summary>
	private static void AssertBesideLine(Rect2 box, Vector2 pointOnLine, Vector2 direction)
	{
		Vector2 side = UMLGeometry.GetTextSide(direction);
		foreach (Vector2 corner in Corners(box))
		{
			Assert.True((corner - pointOnLine).Dot(side) >= TextMargin - 0.001f, $"{box} crosses the line");
		}
	}

	// [Theory] runs the test once per [InlineData] row, passing the row's values
	// as the arguments.
	[Theory]
	[InlineData(1.0f, 0.0f)]
	[InlineData(-1.0f, 0.0f)]
	[InlineData(0.0f, 1.0f)]
	[InlineData(0.0f, -1.0f)]
	[InlineData(3.0f, 4.0f)]
	[InlineData(-3.0f, -4.0f)]
	[InlineData(3.0f, -4.0f)]
	[InlineData(-3.0f, 4.0f)]
	public void PlaceBesideLine_AnyDirection_CentresBoxOnLineAndKeepsItClear(float x, float y)
	{
		Vector2 direction = new Vector2(x, y).Normalized();
		Vector2 midpoint = new(200.0f, 100.0f);

		Rect2 box = UMLGeometry.PlaceBesideLine(TextSize, midpoint, direction, TextMargin);

		Assert.Equal(TextSize, box.Size);
		Assert.Equal(0.0f, (box.GetCenter() - midpoint).Dot(direction), 3);
		AssertBesideLine(box, midpoint, direction);
	}

	[Fact]
	public void PlaceBesideLine_HorizontalOrVerticalLine_PutsBoxAboveOrRight()
	{
		Vector2 midpoint = new(200.0f, 100.0f);

		Rect2 above = UMLGeometry.PlaceBesideLine(TextSize, midpoint, Vector2.Right, TextMargin);
		Assert.Equal(midpoint.Y - TextMargin, above.End.Y, 3);
		Assert.Equal(midpoint.X, above.GetCenter().X, 3);

		Rect2 right = UMLGeometry.PlaceBesideLine(TextSize, midpoint, Vector2.Down, TextMargin);
		Assert.Equal(midpoint.X + TextMargin, right.Position.X, 3);
		Assert.Equal(midpoint.Y, right.GetCenter().Y, 3);
	}

	[Fact]
	public void PlaceBesideLine_ReversedLine_KeepsBoxOnSameSide()
	{
		Vector2 midpoint = new(200.0f, 100.0f);

		foreach (Vector2 direction in new[] { Vector2.Right, Vector2.Down, new Vector2(3.0f, 4.0f).Normalized() })
		{
			Assert.Equal(
				UMLGeometry.PlaceBesideLine(TextSize, midpoint, direction, TextMargin),
				UMLGeometry.PlaceBesideLine(TextSize, midpoint, -direction, TextMargin)
			);
		}
	}

	/// <summary>
	/// The box is on the line's text side, past the ending along the line, and
	/// clear of the node, each by at least the margin.
	/// </summary>
	private static void AssertClearOfLineEnd(Rect2 box, Vector2 end, Vector2 direction, Rect2 node)
	{
		AssertBesideLine(box, end, direction);
		foreach (Vector2 corner in Corners(box))
		{
			Assert.True((corner - end).Dot(direction) >= Ending + TextMargin - 0.001f, $"{box} overlaps the ending");
		}

		Assert.False(box.Intersects(node.Grow(TextMargin - 0.001f)), $"{box} overlaps the node");
	}

	[Theory]
	[InlineData(1.0f, 0.0f)]
	[InlineData(-1.0f, 0.0f)]
	[InlineData(0.0f, 1.0f)]
	[InlineData(0.0f, -1.0f)]
	[InlineData(1.0f, 1.0f)]
	[InlineData(-1.0f, -1.0f)]
	[InlineData(1.0f, -1.0f)]
	[InlineData(-1.0f, 1.0f)]
	[InlineData(4.0f, 1.0f)]
	[InlineData(1.0f, 4.0f)]
	public void PlaceAtLineEnd_AnyDirection_KeepsBoxClearOfLineEndingAndNode(float x, float y)
	{
		Vector2 direction = new Vector2(x, y).Normalized();
		Vector2 end = UMLGeometry.ClipToRect(Node, Node.GetCenter(), Node.GetCenter() + direction * 1000.0f);

		Rect2 box = UMLGeometry.PlaceAtLineEnd(TextSize, end, direction, Node, Ending, TextMargin);

		Assert.Equal(TextSize, box.Size);
		AssertClearOfLineEnd(box, end, direction, Node);
	}

	[Fact]
	public void PlaceAtLineEnd_NodeBehindEnd_PutsBoxJustPastEnding()
	{
		// Leaving the right side, all of the node is behind the line's end, so
		// nothing pushes the box further out than the ending and the margin.
		Vector2 end = new(100.0f, 25.0f);

		Rect2 box = UMLGeometry.PlaceAtLineEnd(TextSize, end, Vector2.Right, Node, Ending, TextMargin);

		Assert.Equal(new Vector2(100.0f + Ending + TextMargin, 25.0f - TextMargin - TextSize.Y), box.Position);
	}

	[Fact]
	public void PlaceAtLineEnd_NodeBesideLine_SlidesBoxAlongLinePastNode()
	{
		// A shallow line leaving the bottom of a wide node, down and to the
		// left. Its text side is up and to the left, back over the node's
		// bottom, so the box has to move further along the line than the
		// ending alone asks for, until its top clears the node by the margin.
		Rect2 wide = new(0.0f, 0.0f, 400.0f, 50.0f);
		Vector2 direction = new Vector2(-4.0f, 1.0f).Normalized();
		Vector2 end = UMLGeometry.ClipToRect(wide, wide.GetCenter(), wide.GetCenter() + direction * 1000.0f);
		Assert.Equal(50.0f, end.Y, 3);

		Rect2 box = UMLGeometry.PlaceAtLineEnd(TextSize, end, direction, wide, Ending, TextMargin);

		AssertClearOfLineEnd(box, end, direction, wide);
		Assert.Equal(50.0f + TextMargin, box.Position.Y, 3);
	}
}
