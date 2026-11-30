using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Gives every item and placeholder of a layered layout a whole grid column,
/// keeping the order the rows were sorted into, so that the straight lines
/// between them run clear of the nodes (task 3.4, ADR-0002). An item may be
/// several columns wide (<see cref="UMLLayerItems"/>); its column is that of
/// its leftmost cells.
///
/// A line that skips rows has a placeholder in each row it skips. Each
/// placeholder goes to the column where the line crosses its row, so the line
/// runs through the cell the placeholder keeps free, or, crossing halfway
/// between two columns, through the gap between their cells. A node at either
/// end of such a line leans towards lining up with it.
///
/// This is the priority method of placing a layered layout. Sweeping down and
/// up, each item of a row wants the median column of its neighbours in the
/// row just passed, and the items get their way in order of priority:
/// placeholders first, so that lines stay clear, then the items with the most
/// neighbours there. A line pulls on the node it really ends at, so an item
/// holding several nodes wants the column that lines each of those up with
/// its own neighbours. An item moving towards its wish shoves the items beside
/// it that have not yet had their turn, never one that has. Ties are settled
/// by staying put, and then by the order of the row, so the sweeps settle and
/// the result depends only on the source.
/// </summary>
public sealed class UMLColumnAssignment
{
	private const int Sweeps = 8;
	private const float Tolerance = 0.01f;

	/// <summary>
	/// How many times a line skipping rows counts, against once for a line to
	/// the next row, when a node at its end picks a column. A line to the next
	/// row stays clear even a column or two off, but a long one passes through
	/// the rows between only where its placeholders are.
	/// </summary>
	private const int LongLineWeight = 2;

	private readonly List<List<int>> rows;
	private readonly int[] layers;
	private readonly List<(int Top, int Bottom)> lineEnds;
	private readonly UMLLayerItems items;
	private readonly List<(int Other, int OwnOffset, int OtherOffset)>[] neighbours;
	private readonly int[] columns;

	/// <param name="rows">The ordered rows, of items and placeholders.</param>
	/// <param name="edges">
	/// Every edge between neighbouring rows, with the column of each end
	/// within its item.
	/// </param>
	/// <param name="layers">The row of every item and placeholder.</param>
	/// <param name="lineEnds">
	/// For each placeholder, numbered on from the items, the two nodes its
	/// line runs between, the upper one first.
	/// </param>
	/// <param name="items">The items and where their nodes sit in them.</param>
	public UMLColumnAssignment(
		List<List<int>> rows,
		List<(int From, int To, int FromOffset, int ToOffset)> edges,
		int[] layers,
		List<(int Top, int Bottom)> lineEnds,
		UMLLayerItems items
	)
	{
		this.rows = rows;
		this.layers = layers;
		this.lineEnds = lineEnds;
		this.items = items;

		neighbours = new List<(int, int, int)>[layers.Length];
		for (int i = 0; i < layers.Length; i++)
		{
			neighbours[i] = [];
		}

		foreach ((int from, int to, int fromOffset, int toOffset) in edges)
		{
			neighbours[from].Add((to, fromOffset, toOffset));
			neighbours[to].Add((from, toOffset, fromOffset));
		}

		columns = new int[layers.Length];
	}

	/// <summary>
	/// The column of every item and placeholder, the leftmost being 0.
	/// </summary>
	public int[] Assign()
	{
		foreach (List<int> row in rows)
		{
			int column = 0;
			foreach (int slot in row)
			{
				columns[slot] = column;
				column += items.WidthOf(slot);
			}
		}

		for (int sweep = 0; sweep < Sweeps; sweep++)
		{
			bool downwards = sweep % 2 == 0;
			for (int step = 1; step < rows.Count; step++)
			{
				int row = downwards ? step : rows.Count - 1 - step;
				AlignRow(rows[row], downwards ? row - 1 : row + 1);
			}
		}

		int leftmost = columns.Length == 0 ? 0 : columns.Min();
		return columns.Select(column => column - leftmost).ToArray();
	}

	private bool IsPlaceholder(int slot) => slot >= items.ItemCount;

	/// <summary>
	/// One row's turn: each of its items moves towards its wish, given the
	/// columns of the row at <paramref name="referenceLayer"/>.
	/// </summary>
	private void AlignRow(List<int> row, int referenceLayer)
	{
		int?[] wanted = new int?[row.Count];
		int[] priority = new int[row.Count];
		for (int i = 0; i < row.Count; i++)
		{
			(wanted[i], priority[i]) = Wish(row[i], referenceLayer);
		}

		bool[] placed = new bool[row.Count];
		foreach (int i in Enumerable.Range(0, row.Count).OrderByDescending(i => priority[i]))
		{
			placed[i] = true;
			if (wanted[i] is int target)
			{
				MoveTowards(row, i, target, placed);
			}
		}
	}

	/// <summary>
	/// Where <paramref name="slot"/> wants to go, and how strongly. Null if it
	/// has no neighbours in the reference row, and then it stays put.
	/// </summary>
	private (int? Wanted, int Priority) Wish(int slot, int referenceLayer)
	{
		if (IsPlaceholder(slot))
		{
			float crossing = CrossingOf(lineEnds[slot - items.ItemCount], layers[slot]);
			return (NearestColumn(crossing, crossing, columns[slot]), int.MaxValue);
		}

		List<float> reference = [];
		foreach ((int neighbour, int ownOffset, int otherOffset) in neighbours[slot])
		{
			if (layers[neighbour] != referenceLayer)
			{
				continue;
			}

			if (IsPlaceholder(neighbour))
			{
				// Where this item would line up with the long line through
				// that placeholder.
				float lined = LinedUpWith(lineEnds[neighbour - items.ItemCount], neighbour, slot);
				reference.AddRange(Enumerable.Repeat(lined, LongLineWeight));
			}
			else
			{
				// Where the node this line ends at would be right above or
				// below the one at its other end.
				reference.Add(columns[neighbour] + otherOffset - ownOffset);
			}
		}

		if (reference.Count == 0)
		{
			return (null, -1);
		}

		reference.Sort();
		int middle = reference.Count / 2;
		int wanted =
			reference.Count % 2 == 1
				? NearestColumn(reference[middle], reference[middle], columns[slot])
				: NearestColumn(reference[middle - 1], reference[middle], columns[slot]);
		return (wanted, reference.Count);
	}

	/// <summary>
	/// Where the straight line between <paramref name="ends"/> crosses the top
	/// of <paramref name="layer"/>, in columns, not rounded.
	/// </summary>
	private float CrossingOf((int Top, int Bottom) ends, int layer)
	{
		Vector2I top = items.CellOf(ends.Top, columns);
		Vector2I bottom = items.CellOf(ends.Bottom, columns);
		float along = (float)(items.RowTop(layer) - top.Y) / (bottom.Y - top.Y);
		return Mathf.Lerp(top.X, bottom.X, along);
	}

	/// <summary>
	/// The column at which the item <paramref name="end"/>, holding one end of
	/// the line between <paramref name="ends"/>, would put the line straight
	/// through its <paramref name="placeholder"/> in the next row, the other
	/// end staying where it is.
	/// </summary>
	private float LinedUpWith((int Top, int Bottom) ends, int placeholder, int end)
	{
		(int own, int other) = items.ItemOf(ends.Top) == end ? (ends.Top, ends.Bottom) : (ends.Bottom, ends.Top);
		Vector2I ownCell = items.CellOf(own, columns);
		Vector2I otherCell = items.CellOf(other, columns);
		float stretch = (float)(ownCell.Y - otherCell.Y) / (items.RowTop(layers[placeholder]) - otherCell.Y);
		float lined = otherCell.X + ((columns[placeholder] - otherCell.X) * stretch);
		return lined - items.OffsetOf(own).X;
	}

	/// <summary>
	/// The whole column within [<paramref name="low"/>, <paramref name="high"/>]
	/// nearest to <paramref name="current"/>, or, with none in it, the nearest
	/// to the range. Exactly halfway between two columns, either will do, and
	/// the one nearer to <paramref name="current"/> is taken: staying put when
	/// that is as good is what keeps the sweeps from drifting.
	/// </summary>
	private static int NearestColumn(float low, float high, int current)
	{
		int first = Mathf.CeilToInt(low - Tolerance);
		int last = Mathf.FloorToInt(high + Tolerance);
		if (first <= last)
		{
			return Mathf.Clamp(current, first, last);
		}

		// The range lies between the columns last and first = last + 1.
		float middle = (low + high) / 2.0f;
		if (Mathf.Abs(middle - last - 0.5f) < Tolerance)
		{
			return Mathf.Clamp(current, last, first);
		}

		return middle < last + 0.5f ? last : first;
	}

	/// <summary>
	/// Moves the item at <paramref name="index"/> of <paramref name="row"/> as
	/// far towards <paramref name="target"/> as the items that have had their
	/// turn allow, shoving the ones in between along.
	/// </summary>
	private void MoveTowards(List<int> row, int index, int target, bool[] placed)
	{
		if (target == columns[row[index]])
		{
			return;
		}

		bool right = target > columns[row[index]];

		// The nearest item in the way that has had its turn bounds the move,
		// with room left for the items in between.
		if (right)
		{
			int needed = items.WidthOf(row[index]);
			for (int j = index + 1; j < row.Count; j++)
			{
				if (placed[j])
				{
					target = Mathf.Min(target, columns[row[j]] - needed);
					break;
				}

				needed += items.WidthOf(row[j]);
			}

			if (target <= columns[row[index]])
			{
				return;
			}
		}
		else
		{
			int needed = 0;
			for (int j = index - 1; j >= 0; j--)
			{
				needed += items.WidthOf(row[j]);
				if (placed[j])
				{
					target = Mathf.Max(target, columns[row[j]] + needed);
					break;
				}
			}

			if (target >= columns[row[index]])
			{
				return;
			}
		}

		columns[row[index]] = target;
		if (right)
		{
			for (int j = index + 1; j < row.Count; j++)
			{
				int next = columns[row[j - 1]] + items.WidthOf(row[j - 1]);
				if (columns[row[j]] >= next)
				{
					break;
				}

				columns[row[j]] = next;
			}
		}
		else
		{
			for (int j = index - 1; j >= 0; j--)
			{
				int next = columns[row[j + 1]] - items.WidthOf(row[j]);
				if (columns[row[j]] <= next)
				{
					break;
				}

				columns[row[j]] = next;
			}
		}
	}
}
