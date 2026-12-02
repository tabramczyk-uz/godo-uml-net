using System.Collections.Generic;
using Godot;
using Xunit;

namespace GodoUML.Tests;

/// <summary>
/// The engine-free side of <see cref="RelationshipLines"/>: where lines run,
/// which one a point picks, and where its texts go. Drawing needs Godot and is
/// checked by hand.
/// </summary>
public class RelationshipLinesTests
{
	private static UMLDiagram Parse(string code)
	{
		UMLParseResult result = UMLParser.Parse(code);
		Assert.True(result.IsSuccess, result.ErrorMessage);
		return result.Diagram;
	}

	/// <summary>Lines between boxes given by node name.</summary>
	private static RelationshipLines LinesBetween(Dictionary<string, Rect2> boxes)
	{
		return new RelationshipLines(node => boxes[node.Name]);
	}

	private static void AssertNear(Vector2 expected, Vector2 actual)
	{
		Assert.Equal(expected.X, actual.X, 4);
		Assert.Equal(expected.Y, actual.Y, 4);
	}

	[Fact]
	public void TryGetEdges_TwoBoxes_RunsBetweenFacingSides()
	{
		UMLDiagram diagram = Parse("class A\nclass B\nA --> B\n");
		RelationshipLines lines = LinesBetween(new()
		{
			["A"] = new Rect2(0.0f, 0.0f, 100.0f, 50.0f),
			["B"] = new Rect2(300.0f, 0.0f, 100.0f, 50.0f),
		});

		Assert.True(lines.TryGetEdges(diagram.Relationships[0], out Vector2 fromEdge, out Vector2 toEdge));
		AssertNear(new Vector2(100.0f, 25.0f), fromEdge);
		AssertNear(new Vector2(300.0f, 25.0f), toEdge);
	}

	[Fact]
	public void TryGetEdges_UseCase_MeetsItsEllipse()
	{
		// Diagonally below-right of the use case, the line leaves the ellipse
		// before it reaches the bounding box's corner.
		UMLDiagram diagram = Parse("actor User\nusecase Order\nUser -- Order\n");
		Rect2 useCase = new(0.0f, 0.0f, 200.0f, 100.0f);
		RelationshipLines lines = LinesBetween(new()
		{
			["User"] = new Rect2(390.0f, 290.0f, 20.0f, 20.0f),
			["Order"] = useCase,
		});

		Assert.True(lines.TryGetEdges(diagram.Relationships[0], out _, out Vector2 toEdge));
		AssertNear(UMLGeometry.ClipToEllipse(useCase, new Vector2(400.0f, 300.0f)), toEdge);
		Assert.True(toEdge.X < 200.0f && toEdge.Y < 100.0f);
	}

	[Fact]
	public void TryGetEdges_OverlappingBoxes_ReturnsFalse()
	{
		UMLDiagram diagram = Parse("class A\nclass B\nA --> B\n");
		Rect2 box = new(0.0f, 0.0f, 100.0f, 50.0f);
		RelationshipLines lines = LinesBetween(new() { ["A"] = box, ["B"] = box });

		Assert.False(lines.TryGetEdges(diagram.Relationships[0], out _, out _));
		Assert.Null(lines.GetRelationshipAt(diagram.Relationships, box.GetCenter(), 1000.0f));
	}

	private static readonly UMLDiagram Triangle = Parse("class A\nclass B\nclass C\nA --> B\nA --> C\n");

	/// <summary>
	/// A on the left, B to its right and C below it, so A → B runs along
	/// y = 25 from x = 100 to 300, and A → C along x = 50 from y = 50 to 300.
	/// </summary>
	private static readonly RelationshipLines TriangleLines = LinesBetween(new()
	{
		["A"] = new Rect2(0.0f, 0.0f, 100.0f, 50.0f),
		["B"] = new Rect2(300.0f, 0.0f, 100.0f, 50.0f),
		["C"] = new Rect2(0.0f, 300.0f, 100.0f, 50.0f),
	});

	[Fact]
	public void GetRelationshipAt_PointNearLine_ReturnsClosestLine()
	{
		Assert.Same(
			Triangle.Relationships[0],
			TriangleLines.GetRelationshipAt(Triangle.Relationships, new Vector2(200.0f, 28.0f), 6.0f)
		);
		Assert.Same(
			Triangle.Relationships[1],
			TriangleLines.GetRelationshipAt(Triangle.Relationships, new Vector2(46.0f, 200.0f), 6.0f)
		);
	}

	[Fact]
	public void GetRelationshipAt_TwoLinesInReach_ReturnsNearer()
	{
		// Two parallel lines, along y = 10 and y = 40, both in reach of a point
		// between them.
		UMLDiagram diagram = Parse("class A\nclass B\nclass C\nclass D\nA --> B\nC --> D\n");
		RelationshipLines lines = LinesBetween(new()
		{
			["A"] = new Rect2(0.0f, 0.0f, 100.0f, 20.0f),
			["B"] = new Rect2(300.0f, 0.0f, 100.0f, 20.0f),
			["C"] = new Rect2(0.0f, 30.0f, 100.0f, 20.0f),
			["D"] = new Rect2(300.0f, 30.0f, 100.0f, 20.0f),
		});

		Assert.Same(
			diagram.Relationships[0],
			lines.GetRelationshipAt(diagram.Relationships, new Vector2(200.0f, 22.0f), 20.0f)
		);
		Assert.Same(
			diagram.Relationships[1],
			lines.GetRelationshipAt(diagram.Relationships, new Vector2(200.0f, 27.0f), 20.0f)
		);
	}

	[Fact]
	public void GetRelationshipAt_PointBeyondDistance_ReturnsNull()
	{
		Assert.Null(TriangleLines.GetRelationshipAt(Triangle.Relationships, new Vector2(200.0f, 32.0f), 6.0f));
	}

	/// <summary>Every text measures 8 wide per character and 14 high.</summary>
	private static Vector2 Measure(string text)
	{
		return new Vector2(8.0f * text.Length, 14.0f);
	}

	private static readonly Rect2 Left = new(0.0f, 0.0f, 100.0f, 50.0f);
	private static readonly Rect2 Right = new(300.0f, 0.0f, 100.0f, 50.0f);

	/// <summary>
	/// The texts of the diagram's only relationship, with A and B placed at the
	/// given boxes.
	/// </summary>
	private static Dictionary<string, Rect2> TextBoxes(string code, Rect2 a, Rect2 b)
	{
		UMLDiagram diagram = Parse(code);
		RelationshipLines lines = LinesBetween(new() { ["A"] = a, ["B"] = b });
		var boxes = new Dictionary<string, Rect2>();
		foreach ((string text, Rect2 box) in lines.GetTextBoxes(diagram.Relationships[0], Measure))
		{
			boxes.Add(text, box);
		}

		return boxes;
	}

	[Fact]
	public void GetTextBoxes_Label_CentresItAboveMiddleOfLine()
	{
		// The line runs along y = 25 from x = 100 to 300.
		Rect2 label = TextBoxes("class A\nclass B\nA --> B : owns\n", Left, Right)["owns"];

		Assert.Equal(new Vector2(32.0f, 14.0f), label.Size);
		Assert.Equal(200.0f, label.GetCenter().X, 4);
		Assert.True(label.End.Y <= 25.0f - 4.0f + 0.001f);
	}

	[Fact]
	public void GetTextBoxes_NodesSwapped_KeepsTextsAboveLine()
	{
		const string Code = "class A\nclass B\nA \"1\" <--> \"0..*\" B : owns\n";

		Dictionary<string, Rect2> leftToRight = TextBoxes(Code, Left, Right);
		Dictionary<string, Rect2> rightToLeft = TextBoxes(Code, Right, Left);

		Assert.Equal(leftToRight["owns"], rightToLeft["owns"]);
		foreach (Dictionary<string, Rect2> boxes in new[] { leftToRight, rightToLeft })
		{
			Assert.Equal(3, boxes.Count);
			Assert.All(boxes.Values, box => Assert.True(box.End.Y <= 25.0f - 4.0f + 0.001f, $"{box} is not above"));
		}
	}

	[Fact]
	public void GetTextBoxes_MultiplicitiesWithEndings_PutsEachPastEndingAndClearOfNode()
	{
		// An arrowhead at each end, each 16 long.
		const string Code = "class A\nclass B\nA \"1\" <--> \"0..*\" B\n";

		Dictionary<string, Rect2> leftToRight = TextBoxes(Code, Left, Right);
		Assert.True(leftToRight["1"].Position.X >= 100.0f + 16.0f + 4.0f - 0.001f);
		Assert.True(leftToRight["0..*"].End.X <= 300.0f - 16.0f - 4.0f + 0.001f);

		Dictionary<string, Rect2> rightToLeft = TextBoxes(Code, Right, Left);
		Assert.True(rightToLeft["1"].End.X <= 300.0f - 16.0f - 4.0f + 0.001f);
		Assert.True(rightToLeft["0..*"].Position.X >= 100.0f + 16.0f + 4.0f - 0.001f);
	}

	[Fact]
	public void GetTextBoxes_EndWithoutEnding_StartsMultiplicityMarginFromEnd()
	{
		Rect2 box = TextBoxes("class A\nclass B\nA \"1\" -- B\n", Left, Right)["1"];

		Assert.Equal(100.0f + 4.0f, box.Position.X, 4);
	}

	[Fact]
	public void GetTextBoxes_NoLine_ReturnsNoBoxes()
	{
		Assert.Empty(TextBoxes("class A\nclass B\nA \"1\" --> \"2\" B : owns\n", Left, Left));
	}
}
