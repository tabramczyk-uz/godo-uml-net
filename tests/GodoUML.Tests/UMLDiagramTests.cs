using Xunit;

namespace GodoUML.Tests;

public class UMLDiagramTests
{
	private static UMLDiagram Parse(string code)
	{
		UMLParseResult result = UMLParser.Parse(code);
		Assert.True(result.IsSuccess, result.ErrorMessage);
		return result.Diagram;
	}

	private static readonly UMLDiagram Shop = Parse("class Customer\nclass Order\nCustomer --> Order\n");

	[Fact]
	public void DescribeRenameProblem_NameAnotherNodeHas_ReportsDuplicate()
	{
		Assert.Equal(
			"There is already a node named \"Order\".",
			Shop.DescribeRenameProblem(Shop.FindNode("Customer"), "Order")
		);
	}

	// [Theory] runs the test once per [InlineData] row, passing the row's values
	// as the arguments.
	[Theory]
	[InlineData("Client")]
	[InlineData("Customer")]
	[InlineData("order")]
	public void DescribeRenameProblem_FreeSameOrRecasedName_ReturnsNull(string newName)
	{
		Assert.Null(Shop.DescribeRenameProblem(Shop.FindNode("Customer"), newName));
	}

	[Fact]
	public void DescribeRenameProblem_InvalidName_ReportsInvalidNameFirst()
	{
		Assert.Equal(
			UMLSyntax.DescribeInvalidNodeName("My Order"),
			Shop.DescribeRenameProblem(Shop.FindNode("Customer"), "My Order")
		);
	}

	[Fact]
	public void DescribeRenameProblem_RenameParserWouldReject_ReturnsProblem()
	{
		UMLNode customer = Shop.FindNode("Customer");
		Assert.NotNull(Shop.DescribeRenameProblem(customer, "Order"));

		string renamed = UMLCodeWriter.RenameNode("class Customer\nclass Order\nCustomer --> Order\n", customer, "Order");
		Assert.False(UMLParser.Parse(renamed).IsSuccess);
	}
}
