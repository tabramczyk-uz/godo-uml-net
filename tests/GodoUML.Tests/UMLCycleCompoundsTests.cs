using System.Collections.Generic;
using System.Linq;
using Godot;
using Xunit;

namespace GodoUML.Tests;

public class UMLCycleCompoundsTests
{
	private static List<List<int>> Cycles(params int[][] cycles) => cycles.Select(cycle => cycle.ToList()).ToList();

	[Fact]
	public void Find_TwoNodesPointingAtEachOther_ReturnsCycle()
	{
		Assert.Equal(Cycles([0, 1]), UMLCycleCompounds.Find(2, [(0, 1), (1, 0)]));
	}

	[Fact]
	public void Find_Cycle_ListsNodesInCycleOrder()
	{
		Assert.Equal(Cycles([0, 1, 2]), UMLCycleCompounds.Find(3, [(0, 1), (1, 2), (2, 0)]));
		Assert.Equal(Cycles([0, 2, 1]), UMLCycleCompounds.Find(3, [(0, 2), (2, 1), (1, 0)]));
	}

	[Fact]
	public void Find_TwoCyclesSharingNode_ReturnsOneCompound()
	{
		Assert.Equal(Cycles([0, 1, 2]), UMLCycleCompounds.Find(3, [(0, 1), (1, 0), (1, 2), (2, 1)]));
	}

	[Fact]
	public void Find_SeparateCycles_ReturnsThemInOrderOfFirstNodes()
	{
		List<List<int>> cycles = UMLCycleCompounds.Find(5, [(3, 4), (4, 3), (1, 2), (2, 1)]);

		Assert.Equal(Cycles([1, 2], [3, 4]), cycles);
	}

	[Fact]
	public void Find_ChainOrLoneSelfLoop_ReturnsNoCycle()
	{
		Assert.Empty(UMLCycleCompounds.Find(3, [(0, 1), (1, 2)]));
		Assert.Empty(UMLCycleCompounds.Find(1, [(0, 0)]));
	}

	[Fact]
	public void Find_NodesOutsideCycle_LeavesThemOut()
	{
		Assert.Equal(Cycles([1, 2]), UMLCycleCompounds.Find(4, [(0, 1), (1, 2), (2, 1), (2, 3)]));
	}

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
	[InlineData(9, 4, 3)]
	[InlineData(12, 4, 4)]
	public void RingSize_NodeCount_ReturnsSmallestBlockHoldingCycle(int count, int width, int height)
	{
		Assert.Equal(new Vector2I(width, height), UMLCycleCompounds.RingSize(count));
	}

	[Fact]
	public void RingCells_Block_WalksRingClockwiseFromTopLeft()
	{
		Assert.Equal(
			new Vector2I[] { new(0, 0), new(1, 0), new(1, 1), new(0, 1) },
			UMLCycleCompounds.RingCells(new Vector2I(2, 2))
		);
		Assert.Equal(new Vector2I[] { new(0, 0), new(1, 0) }, UMLCycleCompounds.RingCells(new Vector2I(2, 1)));
	}

	[Fact]
	public void RingCells_Block_PutsEveryBorderCellOnRingOnce()
	{
		List<Vector2I> cells = UMLCycleCompounds.RingCells(new Vector2I(4, 3));

		Assert.Equal(10, cells.Count);
		Assert.Equal(10, cells.Distinct().Count());
		Assert.DoesNotContain(new Vector2I(1, 1), cells);
		Assert.DoesNotContain(new Vector2I(2, 1), cells);

		// Each cell is next to the one before it.
		for (int i = 1; i < cells.Count; i++)
		{
			Assert.Equal(1, Mathf.Abs(cells[i].X - cells[i - 1].X) + Mathf.Abs(cells[i].Y - cells[i - 1].Y));
		}
	}

	[Fact]
	public void Collapse_Cycles_CollapsesEachIntoOneItemSizeOfItsRing()
	{
		UMLLayerItems items = UMLCycleCompounds.Collapse(5, [[1, 2, 3]]);

		Assert.Equal(3, items.ItemCount);
		Assert.Equal(new[] { 0, 1, 1, 1, 2 }, Enumerable.Range(0, 5).Select(items.ItemOf));
		Assert.Equal(new Vector2I(2, 2), items.SizeOf(1));
		Assert.Equal(Vector2I.One, items.SizeOf(0));
	}
}
