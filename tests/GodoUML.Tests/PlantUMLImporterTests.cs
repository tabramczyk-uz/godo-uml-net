using System.Linq;
using Godot;
using Xunit;

namespace GodoUML.Tests;

public class PlantUMLImporterTests
{
	[Fact]
	public void Import_Declarations_ReadsNodesAndTheirTypes()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import(
			string.Join(
				"\n",
				"@startuml",
				"class Account",
				"interface Payable",
				"abstract class Shape",
				"enum Currency",
				"usecase Withdraw",
				"actor Client",
				"rectangle Box",
				"@enduml"
			)
		);

		Assert.True(result.IsComplete);
		Assert.Equal(
			[
				UMLNodeType.Class,
				UMLNodeType.Interface,
				UMLNodeType.AbstractClass,
				UMLNodeType.Enum,
				UMLNodeType.UseCase,
				UMLNodeType.Actor,
				UMLNodeType.Node,
			],
			result.Diagram.Nodes.Select(node => node.Type)
		);
	}

	[Fact]
	public void Import_MembersInBothSpellings_ReadsMembers()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import(
			string.Join(
				"\n",
				"@startuml",
				"class Account {",
				"  - balance : Decimal",
				"  {static} + int count",
				"  .. Operations ..",
				"  + deposit(amount : Decimal) : void",
				"  + void close()",
				"}",
				"@enduml"
			)
		);

		var account = (UMLClass)Assert.Single(result.Diagram.Nodes);
		Assert.Equal(["balance", "count"], account.Attributes.Select(attribute => attribute.Name));
		Assert.Equal(["Decimal", "int"], account.Attributes.Select(attribute => attribute.Type));
		Assert.Equal(["deposit", "close"], account.Methods.Select(method => method.Name));
		Assert.Equal("void", account.Methods[1].ReturnType);
		Assert.Equal("amount", Assert.Single(account.Methods[0].Arguments).Name);
	}

	// [Theory] runs the test once per [InlineData] row, passing the row's values
	// as the arguments.
	[Theory]
	[InlineData("A <|-- B", UMLRelationshipType.Generalization, UMLRelationshipDirection.Backward)]
	[InlineData("A ..|> B", UMLRelationshipType.Realization, UMLRelationshipDirection.Forward)]
	[InlineData("A *-- B", UMLRelationshipType.Composition, UMLRelationshipDirection.Backward)]
	[InlineData("A o--> B", UMLRelationshipType.Aggregation, UMLRelationshipDirection.Backward)]
	[InlineData("A --> B", UMLRelationshipType.Association, UMLRelationshipDirection.Forward)]
	[InlineData("A ----> B", UMLRelationshipType.Association, UMLRelationshipDirection.Forward)]
	[InlineData("A -up-> B", UMLRelationshipType.Association, UMLRelationshipDirection.Forward)]
	[InlineData("A .down.> B", UMLRelationshipType.Dependency, UMLRelationshipDirection.Forward)]
	[InlineData("A -- B", UMLRelationshipType.Association, UMLRelationshipDirection.None)]
	public void Import_SupportedArrow_ReadsTypeAndDirection(
		string line,
		UMLRelationshipType expectedType,
		UMLRelationshipDirection expectedDirection
	)
	{
		PlantUMLImportResult result = PlantUMLImporter.Import($"@startuml\n{line}\n@enduml");

		UMLRelationship relationship = Assert.Single(result.Diagram.Relationships);
		Assert.True(result.IsComplete, string.Join("; ", result.Warnings));
		Assert.Equal(expectedType, relationship.Type);
		Assert.Equal(expectedDirection, relationship.Direction);
	}

	[Fact]
	public void Import_NodeOnlyInRelationship_DeclaresNode()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import("@startuml\nClass01 <|-- Class02\n@enduml");

		Assert.Equal(["Class01", "Class02"], result.Diagram.Nodes.Select(node => node.Name));
		Assert.All(result.Diagram.Nodes, node => Assert.Equal(UMLNodeType.Class, node.Type));
	}

	[Fact]
	public void Import_MultiplicitiesAndLabel_ReadsThem()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import(
			"@startuml\nOrder \"1\" *-- \"0..*\" Item : contains\n@enduml"
		);

		UMLRelationship relationship = Assert.Single(result.Diagram.Relationships);
		Assert.Equal("1", relationship.FromMultiplicity);
		Assert.Equal("0..*", relationship.ToMultiplicity);
		Assert.Equal("contains", relationship.Label);
	}

	[Fact]
	public void Import_NameWithSpaces_TurnsItIntoIdentifierAndKeepsAlias()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import(
			string.Join(
				"\n",
				"@startuml",
				"class \"Bank Account\" as BA",
				"class \"Plain Label\"",
				"BA --> \"Plain Label\"",
				"@enduml"
			)
		);

		Assert.Equal(["BA", "Plain_Label"], result.Diagram.Nodes.Select(node => node.Name));
		UMLRelationship relationship = Assert.Single(result.Diagram.Relationships);
		Assert.Same(result.Diagram.Nodes[0], relationship.From);
		Assert.Same(result.Diagram.Nodes[1], relationship.To);
	}

	[Fact]
	public void Import_UseCaseAndActorShorthand_ReadsThem()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import("@startuml\n:Client: --> (Withdraw)\n@enduml");

		Assert.Equal(UMLNodeType.Actor, result.Diagram.Nodes[0].Type);
		Assert.Equal(UMLNodeType.UseCase, result.Diagram.Nodes[1].Type);
		Assert.Equal(["Client", "Withdraw"], result.Diagram.Nodes.Select(node => node.Name));
	}

	[Fact]
	public void Import_DirectivesCommentsNotesAndGroups_SkipsThem()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import(
			string.Join(
				"\n",
				"@startuml",
				"' a comment",
				"/' a block",
				"   comment '/",
				"skinparam classAttributeIconSize 0",
				"hide empty members",
				"left to right direction",
				"title A title",
				"package Domain {",
				"  class Account",
				"}",
				"note left of Account",
				"  something",
				"end note",
				"note right of Account : inline",
				"@enduml"
			)
		);

		Assert.True(result.IsComplete, string.Join("; ", result.Warnings));
		Assert.Equal("Account", Assert.Single(result.Diagram.Nodes).Name);
	}

	[Fact]
	public void Import_UnreadableLine_ReportsWarning()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import("@startuml\nclass A\n?? nonsense ??\n@enduml");

		Assert.False(result.IsComplete);
		Assert.Contains("Line 3", Assert.Single(result.Warnings));
		Assert.Single(result.Diagram.Nodes);
	}

	[Fact]
	public void Import_NoPositions_LaysOutDiagram()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import("@startuml\nA <|-- B\nA <|-- C\n@enduml");

		Assert.All(result.Diagram.Nodes, node => Assert.NotEqual(Vector2.Zero, node.Position));
		Assert.True(result.Diagram.Nodes[1].Position.Value.Y > result.Diagram.Nodes[0].Position.Value.Y);
	}

	[Fact]
	public void Import_NodesWithAndWithoutPosition_KeepsThemApart()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import(
			"@startuml\n'@position B [60, 60]\nclass A\nclass B\n@enduml"
		);

		Rect2 a = new(result.Diagram.FindNode("A").Position.Value, UMLNodeSize.Estimate(result.Diagram.FindNode("A")));
		Rect2 b = new(result.Diagram.FindNode("B").Position.Value, UMLNodeSize.Estimate(result.Diagram.FindNode("B")));
		Assert.False(a.Intersects(b));
	}

	[Fact]
	public void Import_BigNodes_KeepsThemApartByEstimatedSize()
	{
		string members = string.Join(
			"\n",
			[
				"+aVeryLongAttributeNameThatMakesTheBoxWide : SomeEquallyLongTypeName",
				.. Enumerable.Range(1, 9).Select(i => $"+attribute{i} : String"),
			]
		);
		PlantUMLImportResult result = PlantUMLImporter.Import(
			$"@startuml\n'@position B [60, 60]\nclass A {{\n{members}\n}}\nclass B {{\n{members}\n}}\n@enduml"
		);

		UMLNode a = result.Diagram.FindNode("A");
		UMLNode b = result.Diagram.FindNode("B");
		Assert.Equal(10, ((UMLClass)a).Attributes.Count);
		Assert.False(
			new Rect2(a.Position.Value, UMLNodeSize.Estimate(a)).Intersects(new Rect2(b.Position.Value, UMLNodeSize.Estimate(b)))
		);
	}

	[Fact]
	public void Import_PositionComments_ReadsPositions()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import(
			"@startuml\n'@position Foo [120, 340]\nclass Foo\n@enduml"
		);

		Assert.Equal(new Vector2(120.0f, 340.0f), Assert.Single(result.Diagram.Nodes).Position);
	}

	[Fact]
	public void Import_TypeGodoUMLCannotSpell_DropsType()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import(
			"@startuml\nclass A {\n  + weird : <<what>>\n}\n@enduml"
		);

		var node = (UMLClass)Assert.Single(result.Diagram.Nodes);
		Assert.Equal("", Assert.Single(node.Attributes).Type);
	}

	[Fact]
	public void DescribeSkippedLines_CompleteImport_ReturnsNull()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import("@startuml\nclass A\n@enduml");

		Assert.False(result.IsEmpty);
		Assert.Null(result.DescribeSkippedLines());
	}

	[Theory]
	[InlineData("")]
	[InlineData("@startuml\n@enduml")]
	[InlineData("@startuml\nskinparam monochrome true\n@enduml")]
	public void Import_NoNodes_IsEmpty(string source)
	{
		Assert.True(PlantUMLImporter.Import(source).IsEmpty);
	}

	[Fact]
	public void DescribeSkippedLines_SkippedLines_ListsThem()
	{
		PlantUMLImportResult result = PlantUMLImporter.Import(
			"@startuml\nclass A\nfoo bar baz\n@enduml"
		);

		Assert.Equal(
			"1 line could not be imported and will be left out:\n" + result.Warnings[0],
			result.DescribeSkippedLines()
		);
	}

	[Fact]
	public void DescribeSkippedLines_MoreLinesThanMaxListed_ShortensList()
	{
		string source = "@startuml\nclass A\n" + string.Concat(Enumerable.Repeat("foo bar baz\n", 5)) + "@enduml";
		PlantUMLImportResult result = PlantUMLImporter.Import(source);

		string description = result.DescribeSkippedLines(maxListed: 2);

		Assert.StartsWith("5 lines could not be imported and will be left out:\n", description);
		Assert.Equal(4, description.Split('\n').Length);
		Assert.EndsWith("\n...and 3 more.", description);
	}
}
