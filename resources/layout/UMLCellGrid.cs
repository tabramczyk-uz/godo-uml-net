using System.Collections.Generic;
using Godot;

/// <summary>
/// Turns the whole cells the auto-layout hands out into pixels, once every
/// node's size is known (<see cref="UMLNodeSize"/>). Columns and rows are no
/// longer all one size: each column is as wide as its widest node plus
/// <see cref="UMLAutoLayout.ColumnGap"/>, each row as tall as its tallest node
/// plus <see cref="UMLAutoLayout.RowGap"/>, and never smaller than a cell of
/// <see cref="UMLAutoLayout.ColumnSpacing"/> by
/// <see cref="UMLAutoLayout.RowSpacing"/>. The sizes here are the room each
/// node takes (<see cref="UMLNodeSize.ForLayout"/>). A node's room is centred
/// across its column, so nodes stacked in one column share a centre line and
/// the straight line between them is vertical, and it stands at the top of
/// its row. The gap follows the room, so rooms of
/// <see cref="UMLNodeSize.LayoutMinimum"/> land exactly where a grid of equal
/// cells would put them; <see cref="UMLAutoLayout"/> then draws a narrower
/// node centred in its room.
/// </summary>
public static class UMLCellGrid
{
	/// <param name="cells">The cell of every node, (0, 0) being the top-left.</param>
	/// <param name="sizes">The room every node needs, in the same order.</param>
	/// <param name="extent">
	/// How many columns and rows the grid has at least; a column or row with
	/// no node in it is one cell wide or tall.
	/// </param>
	/// <returns>
	/// Each node's top-left corner, and the size of the whole grid, the gaps
	/// after its last column and below its last row included.
	/// </returns>
	public static (Vector2[] Positions, Vector2 Size) Place(
		IReadOnlyList<Vector2I> cells,
		IReadOnlyList<Vector2> sizes,
		Vector2I extent
	)
	{
		for (int i = 0; i < cells.Count; i++)
		{
			extent = extent.Max(cells[i] + Vector2I.One);
		}

		float[] widths = new float[extent.X];
		float[] heights = new float[extent.Y];
		System.Array.Fill(widths, UMLAutoLayout.ColumnSpacing);
		System.Array.Fill(heights, UMLAutoLayout.RowSpacing);
		for (int i = 0; i < cells.Count; i++)
		{
			widths[cells[i].X] = Mathf.Max(widths[cells[i].X], sizes[i].X + UMLAutoLayout.ColumnGap);
			heights[cells[i].Y] = Mathf.Max(heights[cells[i].Y], sizes[i].Y + UMLAutoLayout.RowGap);
		}

		(float[] lefts, float width) = StartsOf(widths);
		(float[] tops, float height) = StartsOf(heights);
		var positions = new Vector2[cells.Count];
		for (int i = 0; i < cells.Count; i++)
		{
			Vector2I cell = cells[i];
			float room = widths[cell.X] - UMLAutoLayout.ColumnGap;
			positions[i] = new Vector2(lefts[cell.X] + ((room - sizes[i].X) / 2.0f), tops[cell.Y]);
		}

		return (positions, new Vector2(width, height));
	}

	/// <summary>
	/// Where each of a run of columns or rows starts, the first at 0, and
	/// where the last one ends.
	/// </summary>
	private static (float[] Starts, float End) StartsOf(float[] lengths)
	{
		float[] starts = new float[lengths.Length];
		float end = 0.0f;
		for (int i = 0; i < lengths.Length; i++)
		{
			starts[i] = end;
			end += lengths[i];
		}

		return (starts, end);
	}
}
