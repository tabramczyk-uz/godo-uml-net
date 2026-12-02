using System.Collections.Generic;
using Godot;
using Xunit;

namespace GodoUML.Tests;

public class UMLCodeWriterTests
{
	private static UMLDiagram Parse(string code)
	{
		UMLParseResult result = UMLParser.Parse(code);
		Assert.True(result.IsSuccess, result.ErrorMessage);
		return result.Diagram;
	}

	[Fact]
	public void RenameNode_NodeWithRelationships_RenamesDeclarationAndEveryRelationship()
	{
		string code = "class Foo\nclass Bar\nFoo --> Bar\nBar --> Foo";
		UMLDiagram diagram = Parse(code);

		string renamed = UMLCodeWriter.RenameNode(code, diagram.Nodes[0], "Baz");

		Assert.Equal("class Baz\nclass Bar\nBaz --> Bar\nBar --> Baz", renamed);
	}

	[Fact]
	public void RenameNode_NamesContainingOldName_LeavesThemAlone()
	{
		string code = "class Foo\nclass FooBar\nFoo --> FooBar";
		UMLDiagram diagram = Parse(code);

		string renamed = UMLCodeWriter.RenameNode(code, diagram.Nodes[0], "Qux");

		Assert.Equal("class Qux\nclass FooBar\nQux --> FooBar", renamed);
	}

	[Fact]
	public void RenameNode_CommentsSpacingAndMultiplicities_KeepsThem()
	{
		string code = "class  Foo   // the source\nclass Bar\nFoo \"1\" *-- \"*\" Bar : owns // link";
		UMLDiagram diagram = Parse(code);

		string renamed = UMLCodeWriter.RenameNode(code, diagram.Nodes[0], "Root");

		Assert.Equal(
			"class  Root   // the source\nclass Bar\nRoot \"1\" *-- \"*\" Bar : owns // link",
			renamed
		);
	}

	[Fact]
	public void SetNodePosition_ExistingPosition_RewritesIt()
	{
		string code = "class Foo\n\tposition: [1, 2]\nclass Bar";
		UMLDiagram diagram = Parse(code);

		string moved = UMLCodeWriter.SetNodePosition(code, diagram.Nodes[0], new Vector2(30, 40));

		Assert.Equal("class Foo\n\tposition: [30, 40]\nclass Bar", moved);
	}

	[Fact]
	public void SetNodePosition_NoPosition_InsertsItBelowDeclaration()
	{
		string code = "class Foo\n\t+ field: Integer\nclass Bar";
		UMLDiagram diagram = Parse(code);

		string moved = UMLCodeWriter.SetNodePosition(code, diagram.Nodes[0], new Vector2(5, 6));

		Assert.Equal("class Foo\n\tposition: [5, 6]\n\t+ field: Integer\nclass Bar", moved);
	}

	[Fact]
	public void SetNodePosition_CommentOnPositionLine_KeepsComment()
	{
		string code = "class Foo\n\tposition: [1, 2] // placed by hand";
		UMLDiagram diagram = Parse(code);

		string moved = UMLCodeWriter.SetNodePosition(code, diagram.Nodes[0], new Vector2(7, 8));

		Assert.Equal("class Foo\n\tposition: [7, 8] // placed by hand", moved);
	}

	[Fact]
	public void SetNodePositions_SeveralNodes_MovesThemInOneRewrite()
	{
		string code = "class A // first\nclass B\n\tposition: [1, 2]\nclass C\n\tposition: [3, 4]\nA --> B";
		UMLDiagram diagram = Parse(code);

		// A has no position line yet, so writing it pushes B's lines down.
		string moved = UMLCodeWriter.SetNodePositions(
			code,
			new Dictionary<UMLNode, Vector2>
			{
				[diagram.FindNode("A")] = new(10, 20),
				[diagram.FindNode("B")] = new(30, 40),
			}
		);

		Assert.Equal(
			"class A // first\n\tposition: [10, 20]\nclass B\n\tposition: [30, 40]\nclass C\n\tposition: [3, 4]\nA --> B",
			moved
		);
		UMLDiagram reparsed = Parse(moved);
		Assert.Equal(new Vector2(10, 20), reparsed.FindNode("A").Position);
		Assert.Equal(new Vector2(30, 40), reparsed.FindNode("B").Position);
		Assert.Equal(new Vector2(3, 4), reparsed.FindNode("C").Position);
	}

	[Fact]
	public void RemoveNodePositions_SomeNodes_RemovesOnlyTheirPositionLines()
	{
		string code = string.Join(
			"\n",
			"class A // keep me",
			"\tposition: [1, 2] // placed by hand",
			"\t+ field: Integer",
			"class B",
			"\t+ other: Integer",
			"\tposition: [3, 4]",
			"class C",
			"\tposition: [5, 6]",
			"A --> B"
		);
		UMLDiagram diagram = Parse(code);

		string reset = UMLCodeWriter.RemoveNodePositions(code, [diagram.FindNode("A"), diagram.FindNode("B")]);

		Assert.Equal(
			"class A // keep me\n\t+ field: Integer\nclass B\n\t+ other: Integer\nclass C\n\tposition: [5, 6]\nA --> B",
			reset
		);
		UMLDiagram reparsed = Parse(reset);
		Assert.Null(reparsed.FindNode("A").Position);
		Assert.Null(reparsed.FindNode("B").Position);
		Assert.Equal(new Vector2(5, 6), reparsed.FindNode("C").Position);
	}

	[Fact]
	public void RemoveNodePositions_NodeWithoutPosition_LeavesCodeAlone()
	{
		string code = "class A\n\t+ field: Integer\nclass B\n\tposition: [3, 4]";
		UMLDiagram diagram = Parse(code);

		Assert.Equal(code, UMLCodeWriter.RemoveNodePositions(code, [diagram.FindNode("A")]));
		Assert.Equal(code, UMLCodeWriter.RemoveNodePositions(code, [new UMLClass("Ghost")]));
	}

	[Fact]
	public void SetNodePositions_NoNodes_LeavesCodeAlone()
	{
		string code = "class A\n\tposition: [1, 2]";

		Assert.Equal(code, UMLCodeWriter.SetNodePositions(code, new Dictionary<UMLNode, Vector2>()));
	}

	[Fact]
	public void SetNodePosition_FractionalPosition_WritesInvariantDecimalPoint()
	{
		string code = "class Foo";
		UMLDiagram diagram = Parse(code);

		string moved = UMLCodeWriter.SetNodePosition(code, diagram.Nodes[0], new Vector2(1.5f, -2.25f));

		Assert.Equal("class Foo\n\tposition: [1.5, -2.25]", moved);
	}

	[Fact]
	public void AddNode_NewNode_AppendsItWithPosition()
	{
		string added = UMLCodeWriter.AddNode(
			"class Foo\n",
			UMLNodeType.UseCase,
			"Login",
			new Vector2(10, 20)
		);

		Assert.Equal("class Foo\nusecase Login\n\tposition: [10, 20]\n", added);
	}

	[Fact]
	public void AddNode_CodeWithoutTrailingNewline_AppendsNodeOnNewLine()
	{
		string added = UMLCodeWriter.AddNode("class Foo", UMLNodeType.Node, "N", Vector2.Zero);

		Assert.Equal("class Foo\nnode N\n\tposition: [0, 0]\n", added);
	}

	[Fact]
	public void RemoveNode_Node_RemovesDeclarationBodyAndRelationships()
	{
		string code = string.Join(
			"\n",
			"class Foo",
			"\tposition: [1, 2]",
			"\t+ field: Integer",
			"class Bar",
			"\tposition: [3, 4]",
			"Foo --> Bar",
			"Bar --> Bar"
		);
		UMLDiagram diagram = Parse(code);

		string removed = UMLCodeWriter.RemoveNode(code, diagram.Nodes[0]);

		Assert.Equal("class Bar\n\tposition: [3, 4]\nBar --> Bar", removed);
	}

	[Fact]
	public void RemoveNodes_SeveralNodes_RemovesThemAndEveryRelationshipTouchingThem()
	{
		string code = string.Join(
			"\n",
			"// shop",
			"class A",
			"\tposition: [1, 2]",
			"class B",
			"\t+ field: Integer",
			"class C // stays",
			"A --> B",
			"B --> C",
			"C --> C",
			"A -- C"
		);
		UMLDiagram diagram = Parse(code);

		string removed = UMLCodeWriter.RemoveNodes(code, [diagram.FindNode("A"), diagram.FindNode("B")]);

		Assert.Equal("// shop\nclass C // stays\nC --> C", removed);
		UMLNode remaining = Assert.Single(Parse(removed).Nodes);
		Assert.Equal("C", remaining.Name);
	}

	[Fact]
	public void AddRelationship_NewRelationship_AppendsSpellingParserReadsBack()
	{
		UMLDiagram diagram = Parse("class Foo\nclass Bar");

		string added = UMLCodeWriter.AddRelationship(
			"class Foo\nclass Bar\n",
			diagram.Nodes[0],
			diagram.Nodes[1],
			UMLRelationshipType.Generalization,
			UMLRelationshipDirection.Forward
		);

		Assert.Equal("class Foo\nclass Bar\nFoo --|> Bar\n", added);
		UMLRelationship parsed = Assert.Single(Parse(added).Relationships);
		Assert.Equal(UMLRelationshipType.Generalization, parsed.Type);
		Assert.Equal(UMLRelationshipDirection.Forward, parsed.Direction);
	}

	[Fact]
	public void RemoveRelationship_Relationship_RemovesOnlyItsLine()
	{
		string code = "class A\nclass B\nA --> B\nA <-- B";
		UMLDiagram diagram = Parse(code);

		string removed = UMLCodeWriter.RemoveRelationship(code, diagram.Relationships[0]);

		Assert.Equal("class A\nclass B\nA <-- B", removed);
	}

	[Fact]
	public void SetRelationshipType_Relationship_SwapsOperatorAndLeavesRestOfLine()
	{
		string code = "class A\nclass B\nA \"1\" --> \"*\" B : uses // note";
		UMLDiagram diagram = Parse(code);

		string retyped = UMLCodeWriter.SetRelationshipType(
			code,
			diagram.Relationships[0],
			UMLRelationshipType.Composition,
			UMLRelationshipDirection.Backward
		);

		Assert.Equal("class A\nclass B\nA \"1\" *-- \"*\" B : uses // note", retyped);
	}

	[Fact]
	public void SetNodePositionAndRemoveNode_NodeNotInCode_LeavesCodeUnchanged()
	{
		string code = "class Foo";
		var stranger = new UMLClass("Ghost");

		Assert.Equal(code, UMLCodeWriter.SetNodePosition(code, stranger, Vector2.One));
		Assert.Equal(code, UMLCodeWriter.RemoveNode(code, stranger));
	}

	[Fact]
	public void SetNodePosition_StaleSourceLine_FindsDeclarationByName()
	{
		UMLDiagram diagram = Parse("class Foo");
		diagram.Nodes[0].SourceLine = 42;

		string moved = UMLCodeWriter.SetNodePosition("\n\nclass Foo", diagram.Nodes[0], Vector2.Zero);

		Assert.Equal("\n\nclass Foo\n\tposition: [0, 0]", moved);
	}
}
