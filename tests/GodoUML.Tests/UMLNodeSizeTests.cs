using Godot;
using Xunit;

namespace GodoUML.Tests;

public class UMLNodeSizeTests
{
	/// <summary>
	/// How much larger than the real container an estimate may be: it is
	/// rounded up from measurements, never down.
	/// </summary>
	private const float Slack = 24.0f;

	private static UMLNode Node(params string[] lines)
	{
		UMLParseResult result = UMLParser.Parse(string.Join("\n", lines));
		Assert.True(result.IsSuccess, result.ErrorMessage);
		return result.Diagram.Nodes[0];
	}

	private static Vector2 Estimate(params string[] lines) => UMLNodeSize.Estimate(Node(lines));

	[Fact]
	public void Estimate_LongerMember_IsWider()
	{
		Vector2 shorter = Estimate("class C", "\t+ name: String");
		Vector2 longer = Estimate("class C", "\t+ fullPostalAddress: String");

		Assert.True(longer.X > shorter.X);
		Assert.Equal(shorter.Y, longer.Y);
	}

	[Fact]
	public void Estimate_LongerName_IsWider()
	{
		Assert.True(Estimate("class AVeryLongClassNameIndeed").X > Estimate("class Short").X);
	}

	[Fact]
	public void Estimate_MoreMembers_IsOneLineTallerPerMember()
	{
		Vector2 one = Estimate("class C", "\t+ a: String");
		Vector2 three = Estimate("class C", "\t+ a: String", "\t+ b: String", "\t+ c(): void");

		Assert.Equal(one.X, three.X);
		Assert.Equal(one.Y + (2 * UMLNodeSize.LineHeight), three.Y);
	}

	[Fact]
	public void Estimate_Stereotype_AddsLine()
	{
		Assert.Equal(Estimate("class C").Y + UMLNodeSize.LineHeight, Estimate("interface C").Y);
	}

	[Fact]
	public void Estimate_StereotypeLongerThanName_WidensToStereotype()
	{
		// «enumeration» is longer than the name.
		Assert.True(Estimate("enum E").X > Estimate("class E").X);
	}

	[Fact]
	public void Estimate_EnumLiterals_CountsLinesAndLeavesOutEmptyOperationCompartment()
	{
		Vector2 literals = Estimate("enum E", "\tRED", "\tGREEN");
		Vector2 withOperation = Estimate("enum E", "\tRED", "\tGREEN", "\t+ next(): E");

		Assert.Equal(Estimate("enum E").Y + (2 * UMLNodeSize.LineHeight), literals.Y);
		Assert.True(withOperation.Y > literals.Y + UMLNodeSize.LineHeight);
	}

	[Fact]
	public void Estimate_UseCaseOrActor_SizesByName()
	{
		Assert.True(Estimate("usecase AVeryLongUseCaseName").X > Estimate("usecase U").X);
		Assert.True(Estimate("actor AVeryLongActorName").X > Estimate("actor A").X);
		Assert.Equal(Estimate("usecase U").Y, Estimate("usecase AVeryLongUseCaseName").Y);
	}

	[Fact]
	public void ForLayout_NeverGoesBelowLayoutMinimum()
	{
		Assert.True(Estimate("class A").X < UMLNodeSize.LayoutMinimum.X);
		Assert.Equal(UMLNodeSize.LayoutMinimum, UMLNodeSize.ForLayout(Node("class A")));
		Assert.Equal(UMLNodeSize.LayoutMinimum, UMLNodeSize.ForLayout(Node("node N")));
		Assert.Equal(
			Estimate("class C", "\t+ aMemberLongEnoughToWidenTheBox: String").X,
			UMLNodeSize.ForLayout(Node("class C", "\t+ aMemberLongEnoughToWidenTheBox: String")).X
		);
	}

	/// <summary>
	/// The nodes of <c>manual-checks.guml</c> and a few more, each with the
	/// size its container was measured at in the running app (Godot 4.7.1,
	/// 2026-11-30). Lines are joined with <c>|</c>.
	/// </summary>
	// [Theory] runs the test once per [InlineData] row, the row's values as arguments.
	[Theory]
	[InlineData(
		"abstract Product|\t# name: String|\t# price: Decimal|\t+ total(quantity: Integer): Decimal",
		347,
		144
	)]
	[InlineData("class Book|\t- isbn: String|\t+ total(quantity: Integer): Decimal", 347, 122)]
	[InlineData("class Ebook|\t- fileSize: Integer|\t+ download(): void", 193, 122)]
	[InlineData("interface Shippable|\t+ weight(): Decimal", 193, 122)]
	[InlineData("enum OrderStatus|\tNEW|\tPAID|\tSHIPPED", 145, 148)]
	[InlineData("class Order|\t- status: OrderStatus|\t+ submit(): void", 212, 122)]
	[InlineData("class OrderLine|\t~ quantity: Integer", 193, 100)]
	[InlineData("class Customer|\t+ email: String", 155, 100)]
	[InlineData("class Address|\t+ city: String", 145, 100)]
	[InlineData("node PaymentGateway", 155, 56)]
	[InlineData("actor Shopper", 100, 106)]
	[InlineData("usecase PlaceOrder", 148, 56)]
	[InlineData("usecase TrackParcel", 158, 56)]
	[InlineData("class Warehouse|\t+ stock(product: Product): Integer", 337, 100)]
	[InlineData("class A", 100, 78)]
	[InlineData("class AAAAAAAAAAAAAAAAAAAA", 212, 78)]
	[InlineData("abstract ABBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB", 404, 78)]
	[InlineData("interface IIIIIIIIIIIIIIIIIIIIIIIIIIIIIIII", 327, 100)]
	[InlineData("class Long40|\t+ abcdefghijabcdefghijabcdefghijabcdefghij", 414, 100)]
	[InlineData("class Attr10|\t+ a|\t+ b|\t+ c|\t+ d|\t+ e|\t+ f|\t+ g|\t+ h|\t+ i|\t+ j", 100, 298)]
	[InlineData("class Meth3|\t+ m()|\t+ n()|\t+ o()", 100, 144)]
	[InlineData("enum EM|\tRED|\t+ m()", 145, 144)]
	[InlineData("enum EEmpty", 145, 82)]
	[InlineData("node NNNNNNNNNNNNNNNNNNNNNNNNNNNNNN", 308, 56)]
	[InlineData("usecase UUUUUUUUUUUUUUUUUUUUUUUUUUUUUU", 340, 56)]
	[InlineData("actor XXXXXXXXXXXXXXXXXXXXXXXXXXXXXX", 304, 106)]
	public void Estimate_MeasuredContainer_IsNeverSmallerAndOnlySlightlyLarger(string source, float width, float height)
	{
		Vector2 estimate = Estimate(source.Split('|'));

		Assert.InRange(estimate.X, width, width + Slack);
		Assert.InRange(estimate.Y, height, height + Slack);
	}
}
