using System.Collections.Generic;
using System.Linq;
using Godot;
using Xunit;

namespace GodoUML.Tests;

public class UMLAutoLayoutTests
{
	private static UMLDiagram Build(params string[] lines)
	{
		UMLParseResult result = UMLParser.Parse(string.Join("\n", lines));
		Assert.True(result.IsSuccess, result.ErrorMessage);
		UMLAutoLayout.Apply(result.Diagram);
		return result.Diagram;
	}

	[Fact]
	public void Apply_EmptyDiagram_LeavesItEmpty()
	{
		var diagram = new UMLDiagram();

		UMLAutoLayout.Apply(diagram);

		Assert.Empty(diagram.Nodes);
	}

	[Fact]
	public void Apply_FewUnrelatedNodes_SpreadsThemAcrossOneRow()
	{
		UMLDiagram diagram = Build("class A", "class B", "class C");

		Assert.All(diagram.Nodes, node => Assert.Equal(UMLAutoLayout.Margin, node.Position.Value.Y));
		Assert.Equal(3, diagram.Nodes.Select(node => node.Position.Value.X).Distinct().Count());
	}

	[Fact]
	public void Apply_Generalization_PutsSuperclassAboveSubclasses()
	{
		UMLDiagram diagram = Build("class Base", "class Left", "class Right", "Left --|> Base", "Right --|> Base");

		float baseY = diagram.FindNode("Base").Position.Value.Y;
		Assert.True(diagram.FindNode("Left").Position.Value.Y > baseY);
		Assert.True(diagram.FindNode("Right").Position.Value.Y > baseY);
		Assert.Equal(diagram.FindNode("Left").Position.Value.Y, diagram.FindNode("Right").Position.Value.Y);
	}

	[Fact]
	public void Apply_GeneralizationWrittenOtherWayRound_PutsSuperclassAbove()
	{
		UMLDiagram diagram = Build("class Base", "class Derived", "Base <|-- Derived");

		Assert.True(diagram.FindNode("Derived").Position.Value.Y > diagram.FindNode("Base").Position.Value.Y);
	}

	[Fact]
	public void Apply_AggregationOrComposition_PutsWholeAboveParts()
	{
		UMLDiagram diagram = Build("class Car", "class Wheel", "Car \"1\" *-- \"4\" Wheel");

		Assert.True(diagram.FindNode("Wheel").Position.Value.Y > diagram.FindNode("Car").Position.Value.Y);
	}

	[Fact]
	public void Apply_OnlyAssociationsAndDependencies_PutsNodesOnArcBelowFirst()
	{
		UMLDiagram diagram = Build("class A", "class B", "class C", "A --> B", "B ..> C", "C -- A");

		Vector2 a = CellOf(diagram, "A");
		Vector2 b = CellOf(diagram, "B");
		Vector2 c = CellOf(diagram, "C");
		Assert.True(b.Y > a.Y && c.Y > a.Y);
		Assert.Equal(b.Y, c.Y, 0.01f);
		Assert.True(b.X < a.X && a.X < c.X);
	}

	[Fact]
	public void Apply_AssociationsToRowAbove_OrderRow()
	{
		// X and Y share their parent P, so without the associations they would
		// keep declaration order, Y first. Each is pulled towards the node it is
		// associated with in the row above: X towards A on the left, Y towards B.
		// A and B each have a subclass, which keeps them in the top row; without
		// one they would be satellites, hanging below X and Y.
		UMLDiagram diagram = Build(
			"class A",
			"class B",
			"class P",
			"class Y",
			"class X",
			"class A2",
			"class B2",
			"Y --|> P",
			"X --|> P",
			"A2 --|> A",
			"B2 --|> B",
			"X --> A",
			"Y --> B"
		);

		Assert.Equal(Row(0), diagram.FindNode("A").Position.Value.Y);
		Assert.Equal(Row(0), diagram.FindNode("B").Position.Value.Y);

		Assert.Equal(diagram.FindNode("X").Position.Value.Y, diagram.FindNode("Y").Position.Value.Y);
		Assert.True(diagram.FindNode("X").Position.Value.X < diagram.FindNode("Y").Position.Value.X);
	}

	[Fact]
	public void Apply_InheritanceChain_StacksIt()
	{
		UMLDiagram diagram = Build("class A", "class B", "class C", "B --|> A", "C --|> B");

		Assert.Equal(UMLAutoLayout.Margin, diagram.FindNode("A").Position.Value.Y);
		Assert.Equal(UMLAutoLayout.Margin + UMLAutoLayout.RowSpacing, diagram.FindNode("B").Position.Value.Y);
		Assert.Equal(
			UMLAutoLayout.Margin + (2 * UMLAutoLayout.RowSpacing),
			diagram.FindNode("C").Position.Value.Y
		);
	}

	[Fact]
	public void Apply_HierarchicalCycle_Terminates()
	{
		UMLDiagram diagram = Build("class A", "class B", "class C", "A *-- B", "B *-- C", "C *-- A");

		Assert.Equal(3, diagram.Nodes.Count);
	}

	private static float Row(int row) => UMLAutoLayout.Margin + (row * UMLAutoLayout.RowSpacing);

	private static float Column(int column) => UMLAutoLayout.Margin + (column * UMLAutoLayout.ColumnSpacing);

	/// <summary>
	/// The top-left corner of the room the layout gives <paramref name="name"/>,
	/// on the grid; a node narrower than the room is drawn centred in it.
	/// </summary>
	private static Vector2 RoomOf(UMLDiagram diagram, string name) =>
		UMLNodeSize.LayoutBox(diagram.FindNode(name)).Position;

	[Fact]
	public void Apply_ThreeNodeCycle_PutsItRoundTwoByTwoBlock()
	{
		UMLDiagram diagram = Build("class A", "class B", "class C", "A *-- B", "B *-- C", "C *-- A");

		Assert.Equal(new Vector2(Column(0), Row(0)), RoomOf(diagram, "A"));
		Assert.Equal(new Vector2(Column(1), Row(0)), RoomOf(diagram, "B"));
		Assert.Equal(new Vector2(Column(1), Row(1)), RoomOf(diagram, "C"));
	}

	[Fact]
	public void Apply_TwoNodesPointingAtEachOther_PutsThemSideBySide()
	{
		UMLDiagram diagram = Build("class A", "class B", "A *-- B", "B *-- A");

		Assert.Equal(new Vector2(Column(0), Row(0)), RoomOf(diagram, "A"));
		Assert.Equal(new Vector2(Column(1), Row(0)), RoomOf(diagram, "B"));
	}

	[Fact]
	public void Apply_Cycle_LeavesNoEmptyRowsAroundIt()
	{
		UMLDiagram diagram = Build(
			"class Top",
			"class A",
			"class B",
			"class Bottom",
			"class Loose",
			"Top *-- A",
			"A *-- B",
			"B *-- A",
			"B *-- Bottom"
		);

		Assert.Equal(Row(0), diagram.FindNode("Top").Position.Value.Y);
		Assert.Equal(Row(1), diagram.FindNode("A").Position.Value.Y);
		Assert.Equal(Row(1), diagram.FindNode("B").Position.Value.Y);
		Assert.Equal(Row(2), diagram.FindNode("Bottom").Position.Value.Y);
		Assert.Equal(Row(4), diagram.FindNode("Loose").Position.Value.Y);
	}

	/// <summary>A cycle of compositions: <c>C1 *-- C2</c>, …, <c>Cn *-- C1</c>.</summary>
	private static string[] Cycle(int count) =>
		[
			.. Classes(count),
			.. Enumerable.Range(1, count).Select(i => $"C{i} *-- C{(i % count) + 1}"),
		];

	// [Theory] runs the test once per [InlineData] row, passing the row's values
	// as the arguments.
	[Theory]
	[InlineData(2, 2, 1)]
	[InlineData(3, 2, 2)]
	[InlineData(4, 2, 2)]
	[InlineData(5, 3, 2)]
	[InlineData(6, 3, 2)]
	[InlineData(7, 3, 3)]
	[InlineData(8, 3, 3)]
	public void Apply_CycleOfEachSize_PutsNodesRoundBorderOfBlock(int count, int width, int height)
	{
		UMLDiagram diagram = Build(Cycle(count));

		List<Vector2> cells = diagram.Nodes.Select(node => CellOf(diagram, node.Name)).ToList();
		Assert.Equal(count, cells.Distinct().Count());
		Assert.All(cells, cell => Assert.Equal(cell.Round(), cell));
		Assert.Equal(width - 1, cells.Max(cell => cell.X));
		Assert.Equal(height - 1, cells.Max(cell => cell.Y));
		Assert.All(cells, cell => Assert.True(cell.X == 0 || cell.Y == 0 || cell.X == width - 1 || cell.Y == height - 1));
	}

	[Theory]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[InlineData(7)]
	[InlineData(8)]
	public void Apply_CycleOfEachSize_KeepsEveryLineClear(int count)
	{
		UMLDiagram diagram = Build(Cycle(count));

		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_AssociationOrSelfRelationshipLoop_IsNotTreatedAsCycle()
	{
		UMLDiagram diagram = Build("class A", "class B", "A *-- B", "B --> A", "A *-- A");

		Assert.Equal(new Vector2(Column(0), Row(0)), RoomOf(diagram, "A"));
		Assert.Equal(new Vector2(Column(0), Row(1)), RoomOf(diagram, "B"));
	}

	[Fact]
	public void Apply_CycleWithLinesUpAndDown_TurnsItSoLinesLeaveTopAndBottom()
	{
		// A, declared first, would be top-left; but its child K is below.
		UMLDiagram diagram = Build(
			"class A",
			"class B",
			"class C",
			"class P",
			"class K",
			"A *-- B",
			"B *-- C",
			"C *-- A",
			"P *-- B",
			"A *-- K"
		);

		Assert.Equal(Row(0), diagram.FindNode("P").Position.Value.Y);
		Assert.Equal(Row(1), diagram.FindNode("B").Position.Value.Y);
		Assert.Equal(Row(2), diagram.FindNode("A").Position.Value.Y);
		Assert.Equal(Row(3), diagram.FindNode("K").Position.Value.Y);
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_CycleWithAssociationToAnotherRow_TurnsItToo()
	{
		UMLDiagram diagram = Build(
			"class A",
			"class B",
			"class C",
			"class Top",
			"class Mid",
			"class Under",
			"A *-- B",
			"B *-- C",
			"C *-- A",
			"Top *-- Mid",
			"Mid *-- Under",
			"Top *-- B",
			"A -- Under"
		);

		Assert.Equal(Row(1), diagram.FindNode("B").Position.Value.Y);
		Assert.Equal(Row(2), diagram.FindNode("A").Position.Value.Y);
	}

	[Fact]
	public void Apply_Cycle_MakesItsRowAsTallAsCycle()
	{
		UMLDiagram diagram = Build(
			"class Top",
			"class A",
			"class B",
			"class C",
			"class Side",
			"class Below",
			"A *-- B",
			"B *-- C",
			"C *-- A",
			"Top *-- A",
			"Top *-- Side",
			"C *-- Below"
		);

		Assert.Equal(Row(1), diagram.FindNode("A").Position.Value.Y);
		Assert.Equal(Row(2), diagram.FindNode("C").Position.Value.Y);
		Assert.Equal(Row(1), diagram.FindNode("Side").Position.Value.Y);
		Assert.Equal(Row(3), diagram.FindNode("Below").Position.Value.Y);
		Assert.Equal(6, diagram.Nodes.Select(node => node.Position.Value).Distinct().Count());
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_LineSkippingRowOfCycle_KeepsItClearOfCycle()
	{
		UMLDiagram diagram = Build(
			"class Top",
			"class A",
			"class B",
			"class C",
			"class Bottom",
			"A *-- B",
			"B *-- C",
			"C *-- A",
			"Top *-- A",
			"C *-- Bottom",
			"Top *-- Bottom"
		);

		AssertLinesClear(diagram, [("Top", "Bottom")]);
	}

	[Fact]
	public void Apply_ChildOfNodeInCycle_PutsItUnderThatNode()
	{
		UMLDiagram diagram = Build("class A", "class B", "class C", "class K", "A *-- B", "B *-- C", "C *-- A", "C *-- K");

		Assert.Equal(new Vector2(Column(1), Row(1)), RoomOf(diagram, "C"));
		Assert.Equal(new Vector2(Column(1), Row(2)), RoomOf(diagram, "K"));
	}

	private static readonly string[] CycleWithChild =
	[
		"class A",
		"class B",
		"class C",
		"class K",
		"class P",
		"A *-- B",
		"B *-- C",
		"C *-- A",
		"C *-- K",
		"P *-- A",
	];

	[Fact]
	public void Apply_Cycle_GivesSamePositionsEveryTime()
	{
		Assert.Equal(
			Build(CycleWithChild).Nodes.Select(node => node.Position),
			Build(CycleWithChild).Nodes.Select(node => node.Position)
		);
	}

	[Fact]
	public void ApplyToUnpositioned_NodeOfCyclePinned_LeavesOthersInPlace()
	{
		string code = string.Join("\n", CycleWithChild);
		string pinned = code.Replace("class B", "class B\n\tposition: [900, 900]");

		UMLDiagram before = Open(code);
		UMLDiagram after = Open(pinned);

		foreach (string name in new[] { "A", "C", "K", "P" })
		{
			Assert.Equal(PositionOf(before, name), PositionOf(after, name));
		}
	}

	private static string[] Classes(int count, string prefix = "C") =>
		Enumerable.Range(1, count).Select(i => $"class {prefix}{i}").ToArray();

	[Fact]
	public void Apply_ManyUnconnectedNodes_PutsThemInGridRatherThanOneRow()
	{
		UMLDiagram diagram = Build(Classes(10));

		int columns = diagram.Nodes.Select(node => node.Position.Value.X).Distinct().Count();
		int rows = diagram.Nodes.Select(node => node.Position.Value.Y).Distinct().Count();
		Assert.True(columns >= UMLAutoLayout.MinimumGridColumns);
		Assert.True(rows > 1);
		Assert.Equal(10, diagram.Nodes.Select(node => node.Position.Value).Distinct().Count());
	}

	[Fact]
	public void Apply_UnconnectedNodes_FillsGridRowByRowInDeclarationOrder()
	{
		UMLDiagram diagram = Build(Classes(6));

		Assert.Equal(new Vector2(Column(0), Row(0)), RoomOf(diagram, "C1"));
		Assert.Equal(new Vector2(Column(3), Row(0)), RoomOf(diagram, "C4"));
		Assert.Equal(new Vector2(Column(0), Row(1)), RoomOf(diagram, "C5"));
	}

	[Fact]
	public void Apply_UnconnectedAndConnectedNodes_PutsUnconnectedBelowEverythingElse()
	{
		UMLDiagram diagram = Build(["class Loose", "class Base", "class Derived", "Derived --|> Base"]);

		Assert.Equal(Row(0), diagram.FindNode("Base").Position.Value.Y);
		Assert.Equal(Row(1), diagram.FindNode("Derived").Position.Value.Y);
		Assert.Equal(new Vector2(Column(0), Row(3)), RoomOf(diagram, "Loose"));
	}

	/// <summary>
	/// <paramref name="count"/> separate groups, each a subclass under its own
	/// base: <c>B1</c> above <c>D1</c>, <c>B2</c> above <c>D2</c>, …
	/// </summary>
	private static string[] SeparateHierarchies(int count) =>
		Enumerable
			.Range(1, count)
			.SelectMany(i => new[] { $"class B{i}", $"class D{i}", $"D{i} --|> B{i}" })
			.ToArray();

	private static Vector2 CellOf(UMLDiagram diagram, string name)
	{
		Vector2 position = UMLNodeSize.LayoutBox(diagram.FindNode(name)).Position - (Vector2.One * UMLAutoLayout.Margin);
		return new Vector2(position.X / UMLAutoLayout.ColumnSpacing, position.Y / UMLAutoLayout.RowSpacing);
	}

	[Fact]
	public void Apply_SeparateGroups_KeepsEmptyCellBetweenThem()
	{
		UMLDiagram diagram = Build(SeparateHierarchies(6));

		for (int i = 1; i <= 6; i++)
		{
			for (int j = i + 1; j <= 6; j++)
			{
				foreach (string a in new[] { $"B{i}", $"D{i}" })
				{
					foreach (string b in new[] { $"B{j}", $"D{j}" })
					{
						Vector2 apart = (CellOf(diagram, a) - CellOf(diagram, b)).Abs();
						Assert.True(apart.X >= 2 || apart.Y >= 2, $"{a} and {b} are only {apart} cells apart");
					}
				}
			}
		}
	}

	[Fact]
	public void Apply_ManyGroups_PacksThemOnSeveralShelves()
	{
		UMLDiagram diagram = Build(SeparateHierarchies(6));

		Assert.True(diagram.Nodes.Select(node => node.Position.Value.Y).Distinct().Count() > 2);
		Assert.Equal(new Vector2(0, 0), CellOf(diagram, "B1"));
		Assert.Equal(new Vector2(2, 0), CellOf(diagram, "B2"));
	}

	[Fact]
	public void Apply_ShelvesAndUnconnectedNodes_PutsGridBelowEveryShelf()
	{
		UMLDiagram diagram = Build([.. SeparateHierarchies(6), "class Loose"]);

		float lowestInAGroup = diagram.Nodes.Where(node => node.Name != "Loose").Max(node => node.Position.Value.Y);
		Assert.Equal(lowestInAGroup + (2 * UMLAutoLayout.RowSpacing), diagram.FindNode("Loose").Position.Value.Y);
		Assert.Equal(Column(0), RoomOf(diagram, "Loose").X);
	}

	[Fact]
	public void Apply_ManySubclassesOfOneBase_NeverWrapsThem()
	{
		UMLDiagram diagram = Build(
			[.. Classes(12, "Sub"), "class Base", .. Enumerable.Range(1, 12).Select(i => $"Sub{i} --|> Base")]
		);

		IEnumerable<UMLNode> subclasses = diagram.Nodes.Where(node => node.Name != "Base");
		Assert.Single(subclasses.Select(node => node.Position.Value.Y).Distinct());
	}

	[Fact]
	public void Apply_LongInheritanceChain_StacksItInOneColumn()
	{
		UMLDiagram diagram = Build(
			[.. Classes(10), .. Enumerable.Range(2, 9).Select(i => $"C{i} --|> C{i - 1}")]
		);

		Assert.Single(diagram.Nodes.Select(node => node.Position.Value.X).Distinct());
		Assert.Equal(10, diagram.Nodes.Select(node => node.Position.Value.Y).Distinct().Count());
	}

	[Fact]
	public void Apply_NodeAssociatedWithHierarchy_KeepsItInHierarchyGroup()
	{
		UMLDiagram diagram = Build(
			"class Friend",
			"class Base",
			"class Derived",
			"Derived --|> Base",
			"Friend --> Base"
		);

		// Friend has no hierarchical relationship, so it hangs below Base.
		Assert.Equal(Row(1), diagram.FindNode("Friend").Position.Value.Y);
		Assert.True(Mathf.Abs(CellOf(diagram, "Friend").X - CellOf(diagram, "Base").X) <= 1);
	}

	/// <summary>
	/// A satellite node, <c>Warehouse</c>, joined only to <c>Product</c>,
	/// which has a parent above it.
	/// </summary>
	[Theory]
	[InlineData("Warehouse --> Product")]
	[InlineData("Product --> Warehouse")]
	[InlineData("Warehouse ..> Product")]
	[InlineData("Product ..> Warehouse")]
	[InlineData("Warehouse -- Product")]
	public void Apply_SatelliteByAnyAssociation_HangsItStraightBelowOnlyNeighbour(string association)
	{
		UMLDiagram diagram = Build("class Warehouse", "class Shop", "class Product", "Product --|> Shop", association);

		Assert.Equal(Row(1), diagram.FindNode("Product").Position.Value.Y);
		Assert.Equal(Row(2), diagram.FindNode("Warehouse").Position.Value.Y);
		Assert.Equal(CellOf(diagram, "Product").X, CellOf(diagram, "Warehouse").X);
	}

	[Fact]
	public void Apply_ChainOfSatellites_HangsOneRowPerNode()
	{
		UMLDiagram diagram = Build(
			"class Order",
			"class OrderLine",
			"actor Shopper",
			"usecase PlaceOrder",
			"usecase TrackParcel",
			"Order *-- OrderLine",
			"Shopper -- PlaceOrder",
			"Shopper --> TrackParcel",
			"PlaceOrder ..> Order"
		);

		Assert.Equal(1, RowIndexOf(diagram, "PlaceOrder"));
		Assert.Equal(2, RowIndexOf(diagram, "Shopper"));
		Assert.Equal(3, RowIndexOf(diagram, "TrackParcel"));
		Assert.Equal(CenterOf(diagram, "PlaceOrder").X, CenterOf(diagram, "Shopper").X);
		Assert.Equal(CenterOf(diagram, "Shopper").X, CenterOf(diagram, "TrackParcel").X);
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	/// <summary>
	/// <c>Friend</c> is joined to <c>Top</c> in row 0 and <c>Mid</c> in row 1,
	/// and hangs below whichever the walk reaches it from first, the one
	/// declared first.
	/// </summary>
	[Theory]
	[InlineData(true, 1)]
	[InlineData(false, 2)]
	public void Apply_SatelliteWithTwoNeighbours_HangsItBelowNeighbourReachedFirst(bool topFirst, int row)
	{
		string[] classes = topFirst ? ["class Top", "class Mid"] : ["class Mid", "class Top"];
		UMLDiagram diagram = Build([.. classes, "class Friend", "Mid --|> Top", "Friend --> Top", "Friend --> Mid"]);

		Assert.Equal(Row(row), diagram.FindNode("Friend").Position.Value.Y);
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_RingOfSatellites_BreaksRing()
	{
		UMLDiagram diagram = Build(
			[
				"class Top",
				"class Bottom",
				"Bottom --|> Top",
				.. Classes(5, "S"),
				"S1 -- Bottom",
				.. Enumerable.Range(2, 4).Select(i => $"S{i} -- S{i - 1}"),
				"S5 -- S1",
			]
		);

		List<Vector2> positions = diagram.Nodes.Select(node => node.Position.Value).ToList();
		Assert.Equal(positions.Count, positions.Distinct().Count());
		Assert.Equal(Row(2), diagram.FindNode("S1").Position.Value.Y);
		Assert.Equal(Row(3), diagram.FindNode("S2").Position.Value.Y);
		Assert.Equal(Row(3), diagram.FindNode("S5").Position.Value.Y);
	}

	[Fact]
	public void Apply_SatellitesAdded_LeavesRowsOfOtherNodesAlone()
	{
		UMLDiagram without = Build(Shop);
		UMLDiagram with = Build(
			[
				.. Shop,
				"class Stock",
				"class Supplier",
				"class Invoice",
				"Stock --> Ebook",
				"Supplier -- Stock",
				"Invoice ..> Shop",
				"Invoice ..> Paperback",
			]
		);

		Assert.All(
			without.Nodes,
			node => Assert.Equal(node.Position.Value.Y, with.FindNode(node.Name).Position.Value.Y)
		);
	}

	/// <summary>
	/// <c>manual-checks.guml</c> with its positions and members left out: a
	/// class without a parent far above its child (Shippable), and satellites
	/// alone (Warehouse, PaymentGateway, OrderStatus) and in a chain
	/// (PlaceOrder, Shopper, TrackParcel). Before task 3.6, 9 of its 14 nodes
	/// stood in the top row.
	/// </summary>
	private static readonly string[] ManualChecks =
	[
		"abstract Product",
		"class Book",
		"class Ebook",
		"interface Shippable",
		"enum OrderStatus",
		"class Order",
		"class OrderLine",
		"class Customer",
		"class Address",
		"node PaymentGateway",
		"actor Shopper",
		"usecase PlaceOrder",
		"usecase TrackParcel",
		"class Warehouse",
		"Book --|> Product",
		"Ebook --|> Product",
		"Book ..|> Shippable",
		"Order \"1\" *-- \"1..*\" OrderLine : lines",
		"OrderLine \"0..*\" o-- \"1\" Product : item",
		"Customer \"1\" o-- \"0..*\" Address : ships to",
		"Customer \"1\" --> \"0..*\" Order : places",
		"Order ..> PaymentGateway : pays via",
		"Order ..> OrderStatus",
		"Warehouse --> Product : holds",
		"Shopper -- PlaceOrder",
		"Shopper --> TrackParcel",
		"PlaceOrder ..> Order",
	];

	/// <summary>
	/// <see cref="ManualChecks"/> with each node's members, as in
	/// <c>manual-checks.guml</c>: Product and Book are about 350 px wide,
	/// Warehouse 340 and Order 210.
	/// </summary>
	private static readonly string[] ManualChecksWithMembers =
	[
		"abstract Product",
		"\t# name: String",
		"\t# price: Decimal",
		"\t+ total(quantity: Integer): Decimal",
		"class Book",
		"\t- isbn: String",
		"\t+ total(quantity: Integer): Decimal",
		"class Ebook",
		"\t- fileSize: Integer",
		"\t+ download(): void",
		"interface Shippable",
		"\t+ weight(): Decimal",
		"enum OrderStatus",
		"\tNEW",
		"\tPAID",
		"\tSHIPPED",
		"class Order",
		"\t- status: OrderStatus",
		"\t+ submit(): void",
		"class OrderLine",
		"\t~ quantity: Integer",
		"class Customer",
		"\t+ email: String",
		"class Address",
		"\t+ city: String",
		"node PaymentGateway",
		"actor Shopper",
		"usecase PlaceOrder",
		"usecase TrackParcel",
		"class Warehouse",
		"\t+ stock(product: Product): Integer",
		.. ManualChecks.Skip(14),
	];

	[Fact]
	public void Apply_ManualCheckDiagram_PlacesNodesNearWhatTheyJoin()
	{
		UMLDiagram diagram = Build(ManualChecks);

		Assert.Equal(
			["Order", "Customer"],
			diagram.Nodes.Where(node => node.Position.Value.Y == Row(0)).Select(node => node.Name).OrderDescending()
		);
		Assert.Equal(RowIndexOf(diagram, "Book") - 1, RowIndexOf(diagram, "Shippable"));
		Assert.Equal(CenterOf(diagram, "Book").X, CenterOf(diagram, "Shippable").X);
		Assert.Equal(RowIndexOf(diagram, "Product") + 1, RowIndexOf(diagram, "Warehouse"));
		Assert.Equal(CenterOf(diagram, "Product").X, CenterOf(diagram, "Warehouse").X);
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	/// <summary>
	/// Which row of a layered layout <paramref name="name"/> stands in, 0 being
	/// the top: rows take the height of their tallest node, so a row's index
	/// can't be read off its pixels, but nodes are top-aligned in their row,
	/// so it is the place of the node's top among those of all the nodes.
	/// </summary>
	private static int RowIndexOf(UMLDiagram diagram, string name) =>
		diagram
			.Nodes.Select(node => node.Position.Value.Y)
			.Distinct()
			.Order()
			.ToList()
			.IndexOf(diagram.FindNode(name).Position.Value.Y);

	/// <summary>The centre of <paramref name="name"/>'s box as the layout sizes it.</summary>
	private static Vector2 CenterOf(UMLDiagram diagram, string name)
	{
		UMLNode node = diagram.FindNode(name);
		return UMLNodeSize.LayoutBox(node).GetCenter();
	}

	[Fact]
	public void Apply_ManualCheckDiagram_GivesSamePositionsEveryTime()
	{
		Assert.Equal(
			Build(ManualChecks).Nodes.Select(node => node.Position),
			Build(ManualChecks).Nodes.Select(node => node.Position)
		);
	}

	[Theory]
	[InlineData("Shippable")]
	[InlineData("Shopper")]
	[InlineData("Order")]
	public void ApplyToUnpositioned_NodeOfManualCheckDiagramPinned_LeavesOthersInPlace(string pinned)
	{
		// Declarations come first, so the first line ending in the name is its own.
		string declaration = ManualChecks.First(line => line.EndsWith($" {pinned}"));
		UMLDiagram before = Open(string.Join("\n", ManualChecks));
		UMLDiagram after = Open(
			string.Join(
				"\n",
				ManualChecks.Select(line => line == declaration ? $"{line}\n\tposition: [2000, 2000]" : line)
			)
		);

		Assert.Equal(new Vector2(2000, 2000), PositionOf(after, pinned));
		Assert.All(
			before.Nodes.Where(node => node.Name != pinned),
			node => Assert.Equal(node.Position, PositionOf(after, node.Name))
		);
	}

	[Fact]
	public void Apply_ClassWithoutParentWithOneChild_MovesItDownToJustAboveChild()
	{
		// Shippable has no parent, so longest-path layering alone leaves it in
		// the top row, two rows above Leaf.
		UMLDiagram diagram = Build(
			"class Top",
			"class Mid",
			"class Leaf",
			"interface Shippable",
			"Mid --|> Top",
			"Leaf --|> Mid",
			"Leaf ..|> Shippable"
		);

		Assert.Equal(Row(1), diagram.FindNode("Shippable").Position.Value.Y);
		Assert.Equal(Row(2), diagram.FindNode("Leaf").Position.Value.Y);
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_ClassWithoutParentWithSeveralChildren_MovesItDownToJustAboveHighestChild()
	{
		UMLDiagram diagram = Build(
			"class Top",
			"class Mid",
			"class Low",
			"class Leaf",
			"class Whole",
			"Mid --|> Top",
			"Low --|> Mid",
			"Leaf --|> Low",
			"Whole *-- Low",
			"Whole *-- Leaf"
		);

		Assert.Equal(Row(1), diagram.FindNode("Whole").Position.Value.Y);
		Assert.Equal(Row(2), diagram.FindNode("Low").Position.Value.Y);
	}

	[Fact]
	public void Apply_ClassWithParent_LeavesItInRowBelowParent()
	{
		// X's children C1 and C2 are two rows down, as D's children, but X has
		// a parent, so it stays right under A. Network simplex layering would
		// move it down next to D; that was deferred (docs/ideas.md).
		UMLDiagram diagram = Build(
			"class A",
			"class X",
			"class B",
			"class D",
			"class C1",
			"class C2",
			"X --|> A",
			"C1 --|> X",
			"C2 --|> X",
			"B --|> A",
			"D --|> B",
			"C1 --|> D",
			"C2 --|> D"
		);

		Assert.Equal(Row(1), diagram.FindNode("X").Position.Value.Y);
		Assert.Equal(Row(3), diagram.FindNode("C1").Position.Value.Y);
	}

	[Fact]
	public void Apply_NodeRelatedOnlyToItself_CountsItAsUnconnected()
	{
		UMLDiagram diagram = Build("class Base", "class Derived", "class Self", "Derived --|> Base", "Self --> Self");

		Assert.Equal(Row(3), diagram.FindNode("Self").Position.Value.Y);
	}

	/// <summary>
	/// Whether the straight line drawn between the centres of two nodes touches
	/// a third, taking every node to be the size the layout gives it. The part
	/// of the line inside its own two nodes is never drawn, but it can't reach a
	/// third node unless the nodes overlap, so the centres stand in for the
	/// outlines.
	/// </summary>
	private static bool LineCrosses(UMLDiagram diagram, string from, string to, string through)
	{
		return UMLGeometry.SegmentIntersectsRect(
			CenterOf(diagram, from),
			CenterOf(diagram, to),
			BoxOf(diagram.FindNode(through))
		);
	}

	/// <summary>The box the layout gives <paramref name="node"/>.</summary>
	private static Rect2 BoxOf(UMLNode node) => UMLNodeSize.LayoutBox(node);

	/// <summary>The box <paramref name="node"/> will be drawn in.</summary>
	private static Rect2 DrawnBoxOf(UMLNode node) => new(node.Position.Value, UMLNodeSize.Estimate(node));

	/// <summary>
	/// Checks that no two nodes' boxes overlap, and with
	/// <paramref name="keepGaps"/>, that every two are at least
	/// <see cref="UMLAutoLayout.ColumnGap"/> apart across or
	/// <see cref="UMLAutoLayout.RowGap"/> apart down.
	/// </summary>
	private static void AssertApart(UMLDiagram diagram, bool keepGaps = true)
	{
		Vector2 gaps = keepGaps ? new Vector2(UMLAutoLayout.ColumnGap, UMLAutoLayout.RowGap) : Vector2.Zero;
		for (int i = 0; i < diagram.Nodes.Count; i++)
		{
			for (int j = i + 1; j < diagram.Nodes.Count; j++)
			{
				Rect2 a = BoxOf(diagram.Nodes[i]);
				Rect2 b = BoxOf(diagram.Nodes[j]);
				float across = Mathf.Max(b.Position.X - a.End.X, a.Position.X - b.End.X);
				float down = Mathf.Max(b.Position.Y - a.End.Y, a.Position.Y - b.End.Y);
				Assert.True(
					across >= gaps.X - 0.01f || down >= gaps.Y - 0.01f,
					$"{diagram.Nodes[i].Name} and {diagram.Nodes[j].Name} are only {across} across and {down} down apart"
				);
			}
		}
	}

	/// <summary>A class with one attribute long enough to make it about 500 px wide.</summary>
	private static string[] WideClass(string name) =>
		[$"class {name}", "\t+ aVeryLongAttributeNameThatMakesTheBoxWide: SomeEquallyLongTypeName"];

	/// <summary>A class with ten attributes, about 300 px tall.</summary>
	private static string[] TallClass(string name) =>
		[$"class {name}", .. Enumerable.Range(1, 10).Select(i => $"\t+ attribute{i}: String")];

	[Fact]
	public void Apply_WideNode_WidensItsColumnAndKeepsRowApart()
	{
		UMLDiagram diagram = Build(
			[
				"class Base",
				"class Left",
				.. WideClass("Wide"),
				"class Right",
				"Left --|> Base",
				"Wide --|> Base",
				"Right --|> Base",
			]
		);

		Assert.True(UMLNodeSize.ForLayout(diagram.FindNode("Wide")).X > 400.0f);
		Assert.Equal(diagram.FindNode("Left").Position.Value.Y, diagram.FindNode("Wide").Position.Value.Y);
		Assert.Equal(diagram.FindNode("Right").Position.Value.Y, diagram.FindNode("Wide").Position.Value.Y);
		AssertApart(diagram);
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_TallNode_MakesItsRowTallerAndStartsNextBelowIt()
	{
		UMLDiagram diagram = Build(
			[
				"class Base",
				.. TallClass("Tall"),
				"class Short",
				"class Below",
				"Tall --|> Base",
				"Short --|> Base",
				"Below --|> Short",
			]
		);

		UMLNode tall = diagram.FindNode("Tall");
		Assert.Equal(tall.Position.Value.Y, diagram.FindNode("Short").Position.Value.Y);
		Assert.True(
			diagram.FindNode("Below").Position.Value.Y
				>= tall.Position.Value.Y + UMLNodeSize.ForLayout(tall).Y + UMLAutoLayout.RowGap
		);
		AssertApart(diagram);
	}

	[Fact]
	public void Apply_MuchWiderOnlyChild_KeepsLineToItVertical()
	{
		UMLDiagram diagram = Build(["class Parent", .. WideClass("Child"), "Child --|> Parent"]);

		Assert.Equal(CenterOf(diagram, "Parent").X, CenterOf(diagram, "Child").X);
	}

	[Fact]
	public void Apply_NodesNarrowerThanTheirRoom_DrawsThemOnColumnCentreLine()
	{
		// Shopper (an actor, 100 px), PlaceOrder (148 px) and TrackParcel
		// (158 px) are all narrower than the 160 px a node is given, and hang
		// in one column; drawn at the left of their room, the actor stood
		// 24 px left of the line through the other two.
		UMLDiagram diagram = Build(ManualChecks);

		float centre = DrawnBoxOf(diagram.FindNode("PlaceOrder")).GetCenter().X;
		Assert.Equal(centre, DrawnBoxOf(diagram.FindNode("Shopper")).GetCenter().X);
		Assert.Equal(centre, DrawnBoxOf(diagram.FindNode("TrackParcel")).GetCenter().X);
	}

	[Fact]
	public void Apply_LineSkippingRowWithWideNode_KeepsItClearOfWideNode()
	{
		UMLDiagram diagram = Build(
			[
				"class Top",
				.. WideClass("Mid"),
				"class Bottom",
				"class Side",
				"Mid --|> Top",
				"Bottom --|> Mid",
				"Side --|> Top",
				"Top *-- Bottom",
			]
		);

		AssertLinesClear(diagram, LinesOf(diagram));
		AssertApart(diagram);
	}

	[Theory]
	[InlineData(3)]
	[InlineData(7)]
	[InlineData(12)]
	public void Apply_AssociationGroupOfEachSize_SpacesItForWidestNode(int count)
	{
		UMLDiagram diagram = Build(
			[
				"class Hub",
				.. WideClass("Wide"),
				.. TallClass("Tall"),
				.. Enumerable.Range(1, count).Select(i => $"class N{i}"),
				"class Leaf",
				"Hub -- Wide",
				"Hub -- Tall",
				.. Enumerable.Range(1, count).Select(i => $"Hub -- N{i}"),
				"Wide -- Leaf",
			]
		);

		AssertApart(diagram, keepGaps: false);
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_UnconnectedNodesOfMixedSizes_SizesGridColumnsAndRowsToThem()
	{
		UMLDiagram diagram = Build(
			[
				"class A",
				.. WideClass("Wide"),
				"class B",
				"class C",
				.. TallClass("Tall"),
				"class D",
				"class E",
				"class F",
				"class G",
				"class H",
			]
		);

		Assert.Equal(diagram.FindNode("A").Position.Value.Y, diagram.FindNode("Wide").Position.Value.Y);
		AssertApart(diagram);
	}

	[Fact]
	public void Apply_GroupsWithWideNodes_PacksThemWithoutOverlap()
	{
		UMLDiagram diagram = Build(
			[
				.. WideClass("W1"),
				"class D1",
				"D1 --|> W1",
				"class Hub",
				.. TallClass("T2"),
				"class N2",
				"Hub -- T2",
				"Hub -- N2",
				"class B3",
				.. WideClass("W3"),
				"W3 --|> B3",
				.. WideClass("Loose1"),
				.. TallClass("Loose2"),
				"class Loose3",
			]
		);

		AssertApart(diagram, keepGaps: false);
		float lowestInAGroup = new[] { "W1", "D1", "Hub", "T2", "N2", "B3", "W3" }
			.Select(name => BoxOf(diagram.FindNode(name)).End.Y)
			.Max();
		Assert.All(
			new[] { "Loose1", "Loose2", "Loose3" },
			name => Assert.True(diagram.FindNode(name).Position.Value.Y > lowestInAGroup)
		);
	}

	[Fact]
	public void Apply_ManualCheckDiagramWithMembers_KeepsNodesApart()
	{
		UMLDiagram diagram = Build(ManualChecksWithMembers);

		AssertApart(diagram);
		AssertLinesClear(diagram, LinesOf(diagram));
		Assert.Equal(
			diagram.Nodes.Select(node => node.Position),
			Build(ManualChecksWithMembers).Nodes.Select(node => node.Position)
		);
	}

	[Theory]
	[InlineData("Product")]
	[InlineData("Warehouse")]
	[InlineData("Shopper")]
	public void ApplyToUnpositioned_WideNodePinned_LeavesOthersInPlace(string pinned)
	{
		string declaration = ManualChecksWithMembers.First(line => line.EndsWith($" {pinned}"));
		UMLDiagram before = Open(string.Join("\n", ManualChecksWithMembers));
		UMLDiagram after = Open(
			string.Join(
				"\n",
				ManualChecksWithMembers.Select(line =>
					line == declaration ? $"{line}\n\tposition: [3000, 3000]" : line
				)
			)
		);

		Assert.All(
			before.Nodes.Where(node => node.Name != pinned),
			node => Assert.Equal(node.Position, PositionOf(after, node.Name))
		);
	}

	[Fact]
	public void Apply_CycleWithWideNode_FitsItIntoRing()
	{
		UMLDiagram diagram = Build(
			[
				"class A",
				.. WideClass("B"),
				"class C",
				.. TallClass("D"),
				"A *-- B",
				"B *-- C",
				"C *-- D",
				"D *-- A",
			]
		);

		AssertApart(diagram);
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_LineClosingCycle_KeepsItClearOfNodesInBetween()
	{
		UMLDiagram diagram = Build("class A", "class B", "class C", "A *-- B", "B *-- C", "C *-- A");

		Assert.False(LineCrosses(diagram, "C", "A", "B"));
	}

	[Fact]
	public void Apply_LineSkippingRow_KeepsItClearOfNodesInRow()
	{
		UMLDiagram diagram = Build("class A", "class B", "class C", "A *-- B", "B *-- C", "A *-- C");

		Assert.False(LineCrosses(diagram, "A", "C", "B"));
	}

	[Fact]
	public void Apply_LineSkippingSeveralRows_KeepsItClearOfNodesInThem()
	{
		UMLDiagram diagram = Build(
			"class A",
			"class B",
			"class C",
			"class D",
			"A *-- B",
			"B *-- C",
			"C *-- D",
			"A *-- D"
		);

		Assert.False(LineCrosses(diagram, "A", "D", "B"));
		Assert.False(LineCrosses(diagram, "A", "D", "C"));
	}

	[Fact]
	public void Apply_LineSkippingRowOfSiblings_RunsItThroughEmptyCell()
	{
		// Base's line to Leaf skips the row of Base's three children; without
		// its placeholder lined up under Base, it runs through Mid.
		UMLDiagram diagram = Build(
			"class Base",
			"class Left",
			"class Mid",
			"class Right",
			"class Leaf",
			"Left --|> Base",
			"Mid --|> Base",
			"Right --|> Base",
			"Leaf --|> Mid",
			"Base *-- Leaf"
		);

		AssertLinesClear(diagram, LinesOf(diagram));

		// Where the line crosses the middle row, there is a cell, and it is empty.
		float crossing = (CellOf(diagram, "Base").X + CellOf(diagram, "Leaf").X) / 2.0f;
		Assert.Equal(Mathf.Round(crossing), crossing);
		Assert.DoesNotContain(
			diagram.Nodes,
			node => CellOf(diagram, node.Name) == new Vector2(crossing, 1)
		);
	}

	[Fact]
	public void Apply_TwoLinesSkippingRowFromOneNode_KeepsBothClear()
	{
		// P's lines to R and S both skip the row of Q1–Q3 and want the column
		// straight below P.
		UMLDiagram diagram = Build(
			"class P",
			"class Q1",
			"class Q2",
			"class Q3",
			"class R",
			"class S",
			"Q1 --|> P",
			"Q2 --|> P",
			"Q3 --|> P",
			"R --|> Q2",
			"S --|> Q2",
			"P *-- R",
			"P *-- S"
		);

		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Theory]
	[InlineData("Leaf --> Base")]
	[InlineData("Base ..> Leaf")]
	[InlineData("Leaf -- Base")]
	public void Apply_AnyAssociationSkippingRow_KeepsItClear(string association)
	{
		UMLDiagram diagram = Build(
			"class Base",
			"class Left",
			"class Mid",
			"class Right",
			"class Leaf",
			"Left --|> Base",
			"Mid --|> Base",
			"Right --|> Base",
			"Leaf --|> Mid",
			association
		);

		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_AssociationFromTopRowToBottom_KeepsItClear()
	{
		// Friend's subclass Pal keeps it in the top row, two rows above the
		// class it uses.
		UMLDiagram diagram = Build(
			"class Base",
			"class Left",
			"class Right",
			"class Leaf",
			"class Friend",
			"class Pal",
			"Left --|> Base",
			"Right --|> Base",
			"Leaf --|> Left",
			"Pal --|> Friend",
			"Friend --> Leaf"
		);

		Assert.Equal(Row(0), diagram.FindNode("Friend").Position.Value.Y);
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_TwoAssociatedNodesInOneRow_PutsThemSideBySide()
	{
		// The three subclasses would keep declaration order, with Mid between
		// the two that are associated.
		UMLDiagram diagram = Build(
			"class Base",
			"class Left",
			"class Mid",
			"class Right",
			"Left --|> Base",
			"Mid --|> Base",
			"Right --|> Base",
			"Left -- Right"
		);

		Assert.Equal(1, Mathf.Abs(CellOf(diagram, "Left").X - CellOf(diagram, "Right").X));
		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_NodesAssociatedWithCousins_PutsThemSideBySide()
	{
		// Dog and Eagle have different parents, so their row is ordered
		// Dog, Cat, Eagle by their parents alone.
		UMLDiagram diagram = Build(
			"class Animal",
			"class Mammal",
			"class Bird",
			"class Dog",
			"class Cat",
			"class Eagle",
			"Mammal --|> Animal",
			"Bird --|> Animal",
			"Dog --|> Mammal",
			"Cat --|> Mammal",
			"Eagle --|> Bird",
			"Dog --> Eagle"
		);

		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_TriangleOfAssociationsInOneRow_LeavesOneLineThroughMiddleNode()
	{
		// Three nodes in one row, each associated with both others: whichever
		// stands in the middle, the line between the outer two runs through
		// it. A known gap of keeping lines straight (task 3.4).
		UMLDiagram diagram = Build(
			"class Base",
			"class A",
			"class B",
			"class C",
			"A --|> Base",
			"B --|> Base",
			"C --|> Base",
			"A -- B",
			"B -- C",
			"A -- C"
		);

		int crossing = LinesOf(diagram)
			.Count(line =>
				diagram.Nodes.Any(node =>
					node.Name != line.From
					&& node.Name != line.To
					&& LineCrosses(diagram, line.From, line.To, node.Name)
				)
			);
		Assert.Equal(1, crossing);
	}

	[Fact]
	public void Apply_ParentWithOnlyChild_PutsItStraightAboveChild()
	{
		// Friend stands in Base's row, kept there by its subclass Pal.
		UMLDiagram diagram = Build(
			"class Friend",
			"class Base",
			"class Derived",
			"class Pal",
			"Derived --|> Base",
			"Pal --|> Friend",
			"Friend --> Base"
		);

		Assert.Equal(Row(0), diagram.FindNode("Friend").Position.Value.Y);
		Assert.Equal(CellOf(diagram, "Base").X, CellOf(diagram, "Derived").X);
	}

	/// <summary>
	/// A two-level hierarchy with associations and dependencies within rows,
	/// to the next row and across rows, and a whole-part line skipping a row.
	/// Review is not joined to the classes beside it: pulled towards its parent
	/// and along its row in different directions, a node can be left with a
	/// line running sideways through its neighbour (a known gap, task 3.4).
	/// </summary>
	private static readonly string[] Shop =
	[
		"class Shop",
		"abstract Product",
		"class Customer",
		"class Book",
		"class Film",
		"class Game",
		"class Order",
		"class Ebook",
		"class Paperback",
		"class Review",
		"Product --|> Shop",
		"Customer --|> Shop",
		"Order --|> Shop",
		"Book --|> Product",
		"Film --|> Product",
		"Game --|> Product",
		"Ebook --|> Book",
		"Paperback --|> Book",
		"Review --|> Customer",
		"Order --> Customer",
		"Order ..> Ebook",
		"Shop *-- Paperback",
		"Book -- Game",
		"Customer -- Product",
	];

	[Fact]
	public void Apply_HierarchyWithAssociations_KeepsEveryLineClear()
	{
		UMLDiagram diagram = Build(Shop);

		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void ApplyToUnpositioned_NodeOfHierarchyWithAssociationsPinned_LeavesOthersInPlace()
	{
		UMLDiagram before = Open(string.Join("\n", Shop));
		UMLDiagram after = Open(
			string.Join("\n", Shop).Replace("class Customer", "class Customer\n\tposition: [900, 900]")
		);

		Assert.All(
			before.Nodes.Where(node => node.Name != "Customer"),
			node => Assert.Equal(node.Position, PositionOf(after, node.Name))
		);
	}

	[Fact]
	public void Apply_HierarchyWithAssociations_GivesSamePositionsEveryTime()
	{
		Assert.Equal(
			Build(Shop).Nodes.Select(node => node.Position),
			Build(Shop).Nodes.Select(node => node.Position)
		);
	}

	[Fact]
	public void Apply_LinesThatCannotAllBeCleared_GivesSamePositionsEveryTime()
	{
		// The outer lines of a wide fan run through the corners of their
		// neighbours wherever the base stands, so reordering runs until its
		// budget is spent, which must not depend on how fast that is.
		string[] fan = [.. Classes(40, "Sub"), "class Base", .. Enumerable.Range(1, 40).Select(i => $"Sub{i} --|> Base")];

		Assert.Equal(Build(fan).Nodes.Select(node => node.Position), Build(fan).Nodes.Select(node => node.Position));
	}

	[Fact]
	public void Apply_CycleDeclaredInAnyOrder_GivesSamePositions()
	{
		UMLDiagram diagram = Build("class C", "class A", "class B", "A *-- B", "B *-- C", "C *-- A");

		// The same block as with A declared first, now starting from C.
		Assert.Equal(new Vector2(Column(0), Row(0)), RoomOf(diagram, "C"));
		Assert.Equal(new Vector2(Column(1), Row(0)), RoomOf(diagram, "A"));
		Assert.Equal(new Vector2(Column(1), Row(1)), RoomOf(diagram, "B"));
	}

	[Fact]
	public void Apply_AnyDiagram_NeverPutsTwoNodesInSamePlace()
	{
		UMLDiagram diagram = Build(
			"class A",
			"class B",
			"class C",
			"class D",
			"class E",
			"B --|> A",
			"C --|> A",
			"D --|> A",
			"E --> B"
		);

		List<Vector2> positions = diagram.Nodes.Select(node => node.Position.Value).ToList();
		Assert.Equal(positions.Count, positions.Distinct().Count());
	}

	/// <summary>
	/// A class <c>Hub</c> associated with <paramref name="count"/> others,
	/// <c>N1</c>, <c>N2</c>, …, declared after it.
	/// </summary>
	private static string[] Star(int count) =>
		[
			"class Hub",
			.. Classes(count, "N"),
			.. Enumerable.Range(1, count).Select(i => $"Hub -- N{i}"),
		];

	/// <summary>Where <paramref name="name"/> is relative to <c>Hub</c>, in cells.</summary>
	private static Vector2 FromHub(UMLDiagram diagram, string name) =>
		CellOf(diagram, name) - CellOf(diagram, "Hub");

	/// <summary>Positions are rounded to whole pixels, which moves them by a fraction of a cell.</summary>
	private const float CellTolerance = 0.01f;

	[Fact]
	public void Apply_HubWithThreeAssociates_PutsThemOnArcBelowHub()
	{
		UMLDiagram diagram = Build(Star(3));

		Assert.Equal(0, FromHub(diagram, "N1").X, CellTolerance);
		Assert.True(FromHub(diagram, "N1").Y > 0);
		Assert.True(FromHub(diagram, "N2").X < 0 && FromHub(diagram, "N2").Y > 0);
		Assert.True(FromHub(diagram, "N3").X > 0 && FromHub(diagram, "N3").Y > 0);
	}

	[Fact]
	public void Apply_HubWithOneAssociate_PutsItStraightBelowHub()
	{
		UMLDiagram diagram = Build(Star(1));

		Assert.Equal(new Vector2(0, 1), FromHub(diagram, "N1"));
	}

	[Fact]
	public void Apply_HubWithTwelveAssociates_PutsThemOnFullRingOneCellApart()
	{
		UMLDiagram diagram = Build(Star(12));

		List<Vector2> ring = Enumerable.Range(1, 12).Select(i => FromHub(diagram, $"N{i}")).ToList();
		Assert.All(ring, cell => Assert.Equal(ring[0].Length(), cell.Length(), 0.02f));
		Assert.Contains(ring, cell => cell.Y < 0);
		Assert.Contains(ring, cell => cell.Y > 0);
		for (int i = 0; i < ring.Count; i++)
		{
			for (int j = i + 1; j < ring.Count; j++)
			{
				Assert.True(ring[i].DistanceTo(ring[j]) >= 1 - CellTolerance, $"N{i + 1} and N{j + 1} are too close");
			}
		}
	}

	[Fact]
	public void Apply_HubWithUnevenSubtrees_PutsLargestSubtreeBottomMost()
	{
		UMLDiagram diagram = Build([.. Star(3), "class Far1", "class Far2", "N3 -- Far1", "N3 -- Far2"]);

		Assert.Equal(0, FromHub(diagram, "N3").X, CellTolerance);
		Assert.True(FromHub(diagram, "N3").Y > FromHub(diagram, "N1").Y);
		Assert.True(FromHub(diagram, "N3").Y > FromHub(diagram, "N2").Y);
	}

	[Fact]
	public void Apply_ChainOfAssociations_DoesNotStringItAlongOneRow()
	{
		UMLDiagram diagram = Build([.. Classes(10), .. Enumerable.Range(2, 9).Select(i => $"C{i} -- C{i - 1}")]);

		List<Vector2> cells = diagram.Nodes.Select(node => CellOf(diagram, node.Name)).ToList();
		Assert.True(cells.Max(cell => cell.X) - cells.Min(cell => cell.X) < 9);
		Assert.True(cells.Select(cell => cell.Y).Distinct().Count() > 1);
	}

	/// <summary>Whether any of <paramref name="lines"/> runs through a node other than its two ends.</summary>
	private static void AssertLinesClear(UMLDiagram diagram, IEnumerable<(string From, string To)> lines)
	{
		foreach ((string from, string to) in lines)
		{
			foreach (UMLNode node in diagram.Nodes.Where(node => node.Name != from && node.Name != to))
			{
				Assert.False(LineCrosses(diagram, from, to, node.Name), $"{from}–{to} runs through {node.Name}");
			}
		}
	}

	private static IEnumerable<(string From, string To)> LinesOf(UMLDiagram diagram) =>
		diagram.Relationships.Select(relationship => (relationship.From.Name, relationship.To.Name));

	[Theory]
	[InlineData(3)]
	[InlineData(7)]
	[InlineData(8)]
	[InlineData(12)]
	[InlineData(20)]
	public void Apply_StarOfEachSize_KeepsLinesClearOfNodes(int count)
	{
		UMLDiagram diagram = Build(Star(count));

		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_ChainOfAssociations_KeepsLinesClearOfNodes()
	{
		UMLDiagram diagram = Build([.. Classes(10), .. Enumerable.Range(2, 9).Select(i => $"C{i} -- C{i - 1}")]);

		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_TwoLevelTree_KeepsLinesClearOfNodes()
	{
		UMLDiagram diagram = Build(
			[
				.. Star(5),
				.. Enumerable
					.Range(1, 5)
					.SelectMany(i => Enumerable.Range(1, i).SelectMany(j => new[] { $"class L{i}x{j}", $"N{i} -- L{i}x{j}" })),
			]
		);

		AssertLinesClear(diagram, LinesOf(diagram));
	}

	[Fact]
	public void Apply_TwoHubsSharingNeighbours_KeepsSpanningTreeLinesClear()
	{
		UMLDiagram diagram = Build(
			[.. Star(4), "class Other", .. Enumerable.Range(1, 4).Select(i => $"Other -- N{i}")]
		);

		// Hub is declared first, so the tree runs from it through its four
		// neighbours to Other, which hangs off N1; Other's lines to N2–N4 close
		// cycles and are left to task 3.4.
		AssertLinesClear(diagram, [("Hub", "N1"), ("Hub", "N2"), ("Hub", "N3"), ("Hub", "N4"), ("N1", "Other")]);
	}

	[Fact]
	public void Apply_SeveralGroups_NeverOverlapsTheirNodes()
	{
		UMLDiagram diagram = Build(
			[
				.. Star(9),
				.. SeparateHierarchies(3),
				.. Classes(5, "Loose"),
				"class P",
				"class Q",
				"P -- Q",
			]
		);

		List<Rect2> boxes = diagram
			.Nodes.Select(BoxOf)
			.ToList();
		for (int i = 0; i < boxes.Count; i++)
		{
			for (int j = i + 1; j < boxes.Count; j++)
			{
				Assert.False(
					boxes[i].Intersects(boxes[j]),
					$"{diagram.Nodes[i].Name} overlaps {diagram.Nodes[j].Name}"
				);
			}
		}
	}

	private static readonly Vector2 BoxSize = new(100.0f, 50.0f);

	private static Rect2 Box(float x, float y) => new(new Vector2(x, y), BoxSize);

	private static bool AreClear(Rect2 a, Rect2 b) =>
		!a.Grow(UMLAutoLayout.ClearanceBuffer - 0.1f).Intersects(b);

	[Fact]
	public void Separate_SeparatedBoxes_LeavesThemAlone()
	{
		Vector2[] positions = UMLAutoLayout.Separate([Box(0, 0), Box(500, 0)], [Box(0, 300)]);

		Assert.Equal([new Vector2(0, 0), new Vector2(500, 0)], positions);
	}

	[Fact]
	public void Separate_MovableBoxOverlappingFixedOne_PushesItAway()
	{
		Rect2 fixedBox = Box(0, 0);

		Vector2[] positions = UMLAutoLayout.Separate([Box(60, 10)], [fixedBox]);

		Assert.True(AreClear(fixedBox, new Rect2(positions[0], BoxSize)));
		Assert.True(positions[0].X > 60, "the box should keep moving the way it was pushed");
	}

	[Fact]
	public void Separate_TwoOverlappingMovableBoxes_SplitsPushBetweenThem()
	{
		Vector2[] positions = UMLAutoLayout.Separate([Box(0, 0), Box(40, 0)], []);

		Assert.True(AreClear(new Rect2(positions[0], BoxSize), new Rect2(positions[1], BoxSize)));
		Assert.True(positions[0].X < 0);
		Assert.True(positions[1].X > 40);
	}

	[Fact]
	public void Separate_Crowd_CascadesPushesThroughIt()
	{
		Rect2 pusher = Box(0, 0);
		Rect2[] crowd = [Box(30, 0), Box(150, 0), Box(270, 0)];

		Vector2[] positions = UMLAutoLayout.Separate(crowd, [pusher]);

		List<Rect2> boxes = [pusher, .. positions.Select(position => new Rect2(position, BoxSize))];
		for (int i = 0; i < boxes.Count; i++)
		{
			for (int j = i + 1; j < boxes.Count; j++)
			{
				Assert.True(AreClear(boxes[i], boxes[j]), $"boxes {i} and {j} still overlap");
			}
		}
	}

	[Fact]
	public void Separate_BoxesSharingCentre_SeparatesThem()
	{
		Vector2[] positions = UMLAutoLayout.Separate([Box(0, 0)], [Box(0, 0)]);

		Assert.True(AreClear(Box(0, 0), new Rect2(positions[0], BoxSize)));
	}

	[Fact]
	public void Separate_PusherMoved_DependsOnlyOnWherePusherIsNow()
	{
		Rect2[] rest = [Box(0, 0), Box(150, 0), Box(0, 120)];

		Vector2[] untouched = UMLAutoLayout.Separate(rest, [Box(600, 600)]);
		UMLAutoLayout.Separate(rest, [Box(40, 20)]);
		Vector2[] pushed = UMLAutoLayout.Separate(rest, [Box(40, 20)]);
		Vector2[] returned = UMLAutoLayout.Separate(rest, [Box(600, 600)]);

		Assert.Equal(rest.Select(box => box.Position), untouched);
		Assert.NotEqual(untouched, pushed);
		Assert.Equal(untouched, returned);
	}

	[Fact]
	public void Apply_SameSource_GivesSamePositionsEveryTime()
	{
		string[] source = ["class A", "class B", "class C", "B --|> A", "C --|> A", "C --> B"];

		Assert.Equal(
			Build(source).Nodes.Select(node => node.Position),
			Build(source).Nodes.Select(node => node.Position)
		);
	}

	/// <summary>
	/// Parses <paramref name="code"/> and places its unpositioned nodes, as
	/// the class canvas does on every parse.
	/// </summary>
	private static UMLDiagram Open(string code)
	{
		UMLParseResult result = UMLParser.Parse(code);
		Assert.True(result.IsSuccess, result.ErrorMessage);
		UMLAutoLayout.ApplyToUnpositioned(result.Diagram);
		return result.Diagram;
	}

	/// <summary>Reset Position on one node: its position line is deleted.</summary>
	private static string ResetPosition(string code, string name)
	{
		return UMLCodeWriter.RemoveNodePositions(code, [Open(code).FindNode(name)]);
	}

	private const string TwoPinnedNodes = "class A\n\tposition: [520, 380]\nclass B\n\tposition: [280, 210]";

	[Fact]
	public void ResetPosition_TwoPinnedNodes_PutsThemOnSeparateGridCells()
	{
		string code = ResetPosition(ResetPosition(TwoPinnedNodes, "B"), "A");
		UMLDiagram diagram = Open(code);

		Vector2 a = diagram.FindNode("A").Position.Value;
		Vector2 b = diagram.FindNode("B").Position.Value;
		Assert.True(diagram.FindNode("A").IsAutoPositioned);
		Assert.True(diagram.FindNode("B").IsAutoPositioned);
		Assert.NotEqual(a, b);
		Assert.True(
			Mathf.Abs(a.X - b.X) >= UMLAutoLayout.ColumnSpacing || Mathf.Abs(a.Y - b.Y) >= UMLAutoLayout.RowSpacing
		);

		// Resting on separate cells, the canvas has nothing to push apart.
		Rect2[] rest = [new(a, UMLNodeSize.LayoutMinimum), new(b, UMLNodeSize.LayoutMinimum)];
		Assert.Equal([a, b], UMLAutoLayout.Separate(rest, []));
	}

	[Fact]
	public void ResetPosition_SeveralNodesInAnyOrder_GivesSamePositions()
	{
		UMLDiagram resetBFirst = Open(ResetPosition(ResetPosition(TwoPinnedNodes, "B"), "A"));
		UMLDiagram resetAFirst = Open(ResetPosition(ResetPosition(TwoPinnedNodes, "A"), "B"));

		Assert.Equal(
			resetBFirst.Nodes.Select(node => (node.Name, node.Position)),
			resetAFirst.Nodes.Select(node => (node.Name, node.Position))
		);
	}

	private static Vector2? PositionOf(UMLDiagram diagram, string name) => diagram.FindNode(name).Position;

	[Fact]
	public void ApplyToUnpositioned_NodePinned_LeavesOthersInTheirCells()
	{
		UMLDiagram before = Open("class A\nclass B\nclass C");
		UMLDiagram after = Open("class A\nclass B\n\tposition: [1000, 1000]\nclass C");

		Assert.Equal(PositionOf(before, "A"), PositionOf(after, "A"));
		Assert.Equal(PositionOf(before, "C"), PositionOf(after, "C"));
	}

	[Fact]
	public void ResetPosition_PinnedNode_PutsItBackWithoutMovingOthers()
	{
		const string code = "class A\nclass B\n\tposition: [1000, 1000]\nclass C";
		UMLDiagram pinned = Open(code);
		UMLDiagram reset = Open(ResetPosition(code, "B"));

		Assert.Equal(PositionOf(pinned, "A"), PositionOf(reset, "A"));
		Assert.Equal(PositionOf(pinned, "C"), PositionOf(reset, "C"));
		Assert.Equal(PositionOf(Open("class A\nclass B\nclass C"), "B"), PositionOf(reset, "B"));
	}

	[Fact]
	public void ApplyToUnpositioned_NodePinnedOnTopOfAnother_LeavesOverlapForCanvasToPushApart()
	{
		UMLDiagram diagram = Open("class A\nclass B\n\tposition: [60, 60]");

		Assert.Equal(new Vector2(UMLAutoLayout.Margin, UMLAutoLayout.Margin), RoomOf(diagram, "A"));
	}

	/// <summary>
	/// What the class canvas does with the auto-positioned nodes of
	/// <paramref name="diagram"/>: pushes them from where the layout put them
	/// clear of the <paramref name="fixedBoxes"/>.
	/// </summary>
	private static Vector2[] Push(UMLDiagram diagram, string[] autoPositioned, Rect2[] fixedBoxes)
	{
		Rect2[] rest = autoPositioned
			.Select(name => BoxOf(diagram.FindNode(name)))
			.ToArray();
		return UMLAutoLayout.Separate(rest, fixedBoxes);
	}

	[Fact]
	public void DragThenDrop_NodeDraggedOntoOthers_LeavesThemWhereDragPushedThem()
	{
		const string code = "class A\nclass B\nclass C\nA --> B";
		var dropAt = new Vector2(60, 60);
		Rect2[] dragged = [new(dropAt, UMLNodeSize.LayoutMinimum)];

		UMLDiagram whileDragging = Open(code);
		Vector2[] pushedWhileDragging = Push(whileDragging, ["A", "C"], dragged);

		UMLDiagram dropped = Open(UMLCodeWriter.SetNodePosition(code, whileDragging.FindNode("B"), dropAt));
		Vector2[] pushedAfterDrop = Push(dropped, ["A", "C"], dragged);

		Assert.NotEqual(PositionOf(whileDragging, "A"), pushedWhileDragging[0]);
		Assert.Equal(pushedWhileDragging, pushedAfterDrop);
	}

	[Fact]
	public void SeparateFromPositioned_AutoPositionedNodes_SeparatesThemFromPositionedOnes()
	{
		UMLDiagram diagram = Open("class A\nclass B\n\tposition: [60, 60]");

		UMLAutoLayout.SeparateFromPositioned(diagram);

		Assert.True(
			AreClear(DrawnBoxOf(diagram.FindNode("B")), DrawnBoxOf(diagram.FindNode("A")))
		);
		Assert.Equal(new Vector2(60, 60), PositionOf(diagram, "B"));
	}

	[Fact]
	public void ResetPosition_PinnedNode_GivesSamePositionsAsOpeningResultingText()
	{
		UMLDiagram reset = Open(ResetPosition(TwoPinnedNodes, "B"));
		UMLDiagram opened = Open("class A\n\tposition: [520, 380]\nclass B");

		Assert.Equal(
			opened.Nodes.Select(node => (node.Name, node.Position)),
			reset.Nodes.Select(node => (node.Name, node.Position))
		);
	}
}
