using Xunit;

namespace GodoUML.Tests;

public class UMLNotationTests
{
	// [Theory] runs the test once per [InlineData] row, passing the row's values
	// as the arguments.
	[Theory]
	[InlineData(UMLNodeType.Interface, "«interface»")]
	[InlineData(UMLNodeType.Enum, "«enumeration»")]
	public void GetStereotype_InterfaceOrEnum_ReturnsStereotype(UMLNodeType type, string stereotype)
	{
		Assert.Equal(stereotype, UMLNotation.GetStereotype(type));
	}

	[Theory]
	[InlineData(UMLNodeType.Node)]
	[InlineData(UMLNodeType.Class)]
	[InlineData(UMLNodeType.AbstractClass)]
	[InlineData(UMLNodeType.UseCase)]
	[InlineData(UMLNodeType.Actor)]
	public void GetStereotype_OtherNodeType_ReturnsNull(UMLNodeType type)
	{
		Assert.Null(UMLNotation.GetStereotype(type));
	}
}
