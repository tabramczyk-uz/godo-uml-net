using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Gives every node and placeholder of a layered layout a whole grid column,
/// keeping the order the rows were sorted into, so that the straight lines
/// between them run clear of the nodes (task 3.4, ADR-0002).
///
/// A line that skips rows has a placeholder in each row it skips. Each
/// placeholder goes to the column where the line crosses its row, so the line
/// runs through the cell the placeholder keeps free, or, crossing halfway
/// between two columns, through the gap between their cells. A node at either
/// end of such a line leans towards lining up with it.
///
/// This is the priority method of placing a layered layout. Sweeping down and
/// up, each node of a row wants the median column of its neighbours in the row
/// just passed, and the nodes get their way in order of priority: placeholders
/// first, so that lines stay clear, then the nodes with the most neighbours
/// there. A node moving towards its wish shoves the nodes beside it that have
/// not yet had their turn, never one that has. Ties are settled by staying
/// put, and then by the order of the row, so the sweeps settle and the result
/// depends only on the source.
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
	private readonly int nodeCount;
	private readonly List<int>[] neighbours;
	private readonly int[] columns;

	/// <param name="rows">The ordered rows, of nodes and placeholders.</param>
	/// <param name="edges">Every edge between neighbouring rows or within one.</param>
	/// <param name="layers">The row of every node and placeholder.</param>
	/// <param name="lineEnds">
	/// For each placeholder, numbered on from <paramref name="nodeCount"/>, the
	/// two nodes its line runs between, the upper one first.
	/// </param>
	/// <param name="nodeCount">How many of the numbers are real nodes.</param>
	public UMLColumnAssignment(
		List<List<int>> rows,
		List<(int From, int To)> edges,
		int[] layers,
		List<(int Top, int Bottom)> lineEnds,
		int nodeCount
	)
	{
		this.rows = rows;
		this.layers = layers;
		this.lineEnds = lineEnds;
		this.nodeCount = nodeCount;

		neighbours = new List<int>[layers.Length];
		for (int i = 0; i < layers.Length; i++)
		{
			neighbours[i] = [];
		}

		foreach ((int from, int to) in edges)
		{
			neighbours[from].Add(to);
			neighbours[to].Add(from);
		}

		columns = new int[layers.Length];
	}

	/// <summary>
	/// The column of every node and placeholder, the leftmost being 0.
	/// </summary>
	public int[] Assign()
	{
		foreach (List<int> row in rows)
		{
			for (int i = 0; i < row.Count; i++)
			{
				columns[row[i]] = i;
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

	private bool IsPlaceholder(int node) => node >= nodeCount;

	/// <summary>
	/// One row's turn: each of its nodes moves towards its wish, given the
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
	/// Where <paramref name="node"/> wants to go, and how strongly. Null if it
	/// has no neighbours in the reference row, and then it stays put.
	/// </summary>
	private (int? Wanted, int Priority) Wish(int node, int referenceLayer)
	{
		if (IsPlaceholder(node))
		{
			float crossing = CrossingOf(lineEnds[node - nodeCount], layers[node]);
			return (NearestColumn(crossing, crossing, columns[node]), int.MaxValue);
		}

		List<float> reference = [];
		foreach (int neighbour in neighbours[node].Where(neighbour => layers[neighbour] == referenceLayer))
		{
			if (IsPlaceholder(neighbour))
			{
				// Where this node would line up with the long line through
				// that placeholder.
				float lined = LinedUpWith(lineEnds[neighbour - nodeCount], neighbour, node);
				reference.AddRange(Enumerable.Repeat(lined, LongLineWeight));
			}
			else
			{
				reference.Add(columns[neighbour]);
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
				? NearestColumn(reference[middle], reference[middle], columns[node])
				: NearestColumn(reference[middle - 1], reference[middle], columns[node]);
		return (wanted, reference.Count);
	}

	/// <summary>
	/// Where the straight line between <paramref name="ends"/> crosses
	/// <paramref name="layer"/>, in columns, not rounded.
	/// </summary>
	private float CrossingOf((int Top, int Bottom) ends, int layer)
	{
		float along = (float)(layer - layers[ends.Top]) / (layers[ends.Bottom] - layers[ends.Top]);
		return Mathf.Lerp(columns[ends.Top], columns[ends.Bottom], along);
	}

	/// <summary>
	/// The column at which <paramref name="end"/>, one end of the line between
	/// <paramref name="ends"/>, would put the line straight through its
	/// <paramref name="placeholder"/> in the next row, the other end staying
	/// where it is.
	/// </summary>
	private float LinedUpWith((int Top, int Bottom) ends, int placeholder, int end)
	{
		int other = end == ends.Top ? ends.Bottom : ends.Top;
		float stretch = (float)(layers[end] - layers[other]) / (layers[placeholder] - layers[other]);
		return columns[other] + ((columns[placeholder] - columns[other]) * stretch);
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
	/// Moves the node at <paramref name="index"/> of <paramref name="row"/> as
	/// far towards <paramref name="target"/> as the nodes that have had their
	/// turn allow, shoving the ones in between along.
	/// </summary>
	private void MoveTowards(List<int> row, int index, int target, bool[] placed)
	{
		int direction = target > columns[row[index]] ? 1 : -1;
		if (target == columns[row[index]])
		{
			return;
		}

		// The nearest node in the way that has had its turn bounds the move.
		for (int j = index + direction; j >= 0 && j < row.Count; j += direction)
		{
			if (placed[j])
			{
				int limit = columns[row[j]] - (j - index);
				target = direction > 0 ? Mathf.Min(target, limit) : Mathf.Max(target, limit);
				break;
			}
		}

		if ((target - columns[row[index]]) * direction <= 0)
		{
			return;
		}

		columns[row[index]] = target;
		for (int j = index + direction; j >= 0 && j < row.Count; j += direction)
		{
			int next = columns[row[j - direction]] + direction;
			if ((columns[row[j]] - next) * direction >= 0)
			{
				break;
			}

			columns[row[j]] = next;
		}
	}
}
