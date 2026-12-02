using Xunit;

namespace GodoUML.Tests;

public class PlantUMLExporterTests
{
	private static UMLDiagram Parse(string code)
	{
		UMLParseResult result = UMLParser.Parse(code);
		Assert.True(result.IsSuccess, result.ErrorMessage);
		return result.Diagram;
	}

	[Fact]
	public void Export_Diagram_WrapsItInStartAndEndMarkers()
	{
		string plantUml = PlantUMLExporter.Export(Parse("class Foo"), includePositions: false);

		Assert.StartsWith("@startuml", plantUml);
		Assert.EndsWith("@enduml\n", plantUml);
	}

	[Fact]
	public void Export_EveryNodeType_WritesItsPlantUMLKeyword()
	{
		string plantUml = PlantUMLExporter.Export(
			Parse("node A\nclass B\ninterface C\nabstract D\nenum E\nusecase F\nactor G"),
			includePositions: false
		);

		Assert.Contains("rectangle A\n", plantUml);
		Assert.Contains("class B\n", plantUml);
		Assert.Contains("interface C\n", plantUml);
		Assert.Contains("abstract class D\n", plantUml);
		Assert.Contains("enum E\n", plantUml);
		Assert.Contains("usecase F\n", plantUml);
		Assert.Contains("actor G\n", plantUml);
	}

	[Fact]
	public void Export_ClassWithMembers_WritesMembersInsideBlock()
	{
		string plantUml = PlantUMLExporter.Export(
			Parse("class Account\n\t- balance: Decimal\n\t+ deposit(amount: Decimal): void"),
			includePositions: false
		);

		Assert.Contains(
			"class Account {\n  - balance : Decimal\n  + deposit(amount : Decimal) : void\n}\n",
			plantUml
		);
	}

	[Fact]
	public void Export_ClassWithoutMembers_LeavesOutBlock()
	{
		string plantUml = PlantUMLExporter.Export(Parse("class Empty"), includePositions: false);

		Assert.DoesNotContain("{", plantUml);
	}

	// [Theory] runs the test once per [InlineData] row, passing the row's values
	// as the arguments.
	[Theory]
	[InlineData("A --> B", "A --> B")]
	[InlineData("A - B", "A -- B")]
	[InlineData("A <|-- B", "A <|-- B")]
	[InlineData("A ..|> B", "A ..|> B")]
	[InlineData("A *-- B", "A *-- B")]
	[InlineData("A --o B", "A --o B")]
	[InlineData("A <.. B", "A <.. B")]
	public void Export_Relationship_WritesMatchingArrow(string line, string expected)
	{
		string plantUml = PlantUMLExporter.Export(
			Parse($"class A\nclass B\n{line}"),
			includePositions: false
		);

		Assert.Contains(expected + "\n", plantUml);
	}

	[Fact]
	public void Export_MultiplicitiesAndLabel_WritesThem()
	{
		string plantUml = PlantUMLExporter.Export(
			Parse("class A\nclass B\nA \"1\" *-- \"0..*\" B : contains"),
			includePositions: false
		);

		Assert.Contains("A \"1\" *-- \"0..*\" B : contains\n", plantUml);
	}

	[Fact]
	public void Export_Positions_WritesThemAsPlantUMLComments()
	{
		string plantUml = PlantUMLExporter.Export(Parse("class Foo\n\tposition: [12, 34]"));

		Assert.Contains("'@position Foo [12, 34]\n", plantUml);
	}
}
