using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// The last step of the layered layout: where a straight relationship line
/// still runs through a node, tries moving that node, the line's ends or the
/// line's placeholders elsewhere in their rows, and keeps whichever move
/// leaves the fewest such lines (task 3.4, ADR-0002).
///
/// The ordering and column steps before it each follow a rule of thumb, and
/// where their rules disagree (a node pulled towards its parent in the row
/// above and towards the nodes it is joined to in its own row) a line can end
/// up running through a node. This step measures the result itself: every
/// node taken to be its estimated size, placed on columns and rows sized to
/// their nodes (<see cref="UMLCellGrid"/>), a line is blocked when it touches a node other than its two ends. A move is kept
/// only if it leaves fewer blocked lines, so the step always ends, and it
/// looks only at the nodes of blocked lines, so it costs nothing on a
/// diagram that is already clear.
/// </summary>
public static class UMLLineClearance
{
	/// <summary>
	/// How much checking the step may do, counted as one unit per line and
	/// node compared and per node given a column. A diagram with lines that no
	/// move can clear, such as a wide fan of subclasses, would otherwise try
	/// every move many times over. A constant, never the time taken, so the
	/// layout still depends only on the source (ADR-0002).
	/// </summary>
	private const long WorkBudget = 1_000_000;

	/// <param name="rows">The ordered rows, which are reordered in place.</param>
	/// <param name="assignColumns">Gives every item a column for the rows as they stand.</param>
	/// <param name="layers">The row of every item and placeholder.</param>
	/// <param name="lines">Every relationship as the two real nodes it joins.</param>
	/// <param name="lineEnds">For each placeholder, the two nodes its line joins.</param>
	/// <param name="items">The items in the rows, and where their nodes sit in them.</param>
	/// <param name="sizes">The room every node needs (<see cref="UMLNodeSize.ForLayout"/>).</param>
	/// <returns>The columns for the rows as they are left.</returns>
	public static int[] Improve(
		List<List<int>> rows,
		Func<int[]> assignColumns,
		int[] layers,
		List<(int A, int B)> lines,
		List<(int Top, int Bottom)> lineEnds,
		UMLLayerItems items,
		Vector2[] sizes
	)
	{
		int[] columns = assignColumns();
		List<((int A, int B) Line, int Node)> blocked = FindBlocked(columns, lines, items, sizes);
		long evaluationCost = layers.Length + ((long)lines.Count * items.NodeCount);
		long work = evaluationCost;

		while (blocked.Count > 0 && work < WorkBudget)
		{
			(int Node, int To)? best = null;
			int[] bestColumns = columns;
			int bestCount = blocked.Count;

			foreach (int slot in Candidates(blocked, lineEnds, items))
			{
				List<int> row = rows[layers[slot]];
				int from = row.IndexOf(slot);
				for (int to = 0; to < row.Count && work < WorkBudget; to++)
				{
					if (to == from)
					{
						continue;
					}

					Move(row, from, to);
					int[] candidate = assignColumns();
					work += evaluationCost;
					int count = CountBlocked(candidate, lines, items, sizes, bestCount);
					if (count < bestCount)
					{
						best = (slot, to);
						bestColumns = candidate;
						bestCount = count;
					}

					Move(row, to, from);
				}
			}

			if (best is not (int bestNode, int bestTo))
			{
				break;
			}

			List<int> bestRow = rows[layers[bestNode]];
			Move(bestRow, bestRow.IndexOf(bestNode), bestTo);
			columns = bestColumns;
			blocked = FindBlocked(columns, lines, items, sizes);
		}

		return columns;
	}

	/// <summary>
	/// The items and placeholders worth moving: the items of the node in the
	/// way of a blocked line and of the line's two ends, and the line's
	/// placeholders, in a fixed order.
	/// </summary>
	private static List<int> Candidates(
		List<((int A, int B) Line, int Node)> blocked,
		List<(int Top, int Bottom)> lineEnds,
		UMLLayerItems items
	)
	{
		List<int> candidates = [];
		foreach (((int a, int b), int node) in blocked)
		{
			candidates.Add(items.ItemOf(node));
			candidates.Add(items.ItemOf(a));
			candidates.Add(items.ItemOf(b));
			for (int i = 0; i < lineEnds.Count; i++)
			{
				if (lineEnds[i] == (a, b) || lineEnds[i] == (b, a))
				{
					candidates.Add(items.ItemCount + i);
				}
			}
		}

		return candidates.Distinct().ToList();
	}

	private static void Move(List<int> row, int from, int to)
	{
		int node = row[from];
		row.RemoveAt(from);
		row.Insert(to, node);
	}

	/// <summary>
	/// Every pair of a line and a real node other than its ends that the line
	/// touches, in the order of <paramref name="lines"/> and then of the nodes.
	/// </summary>
	private static List<((int A, int B) Line, int Node)> FindBlocked(
		int[] columns,
		List<(int A, int B)> lines,
		UMLLayerItems items,
		Vector2[] sizes
	)
	{
		List<((int A, int B), int)> blocked = [];
		ScanBlocked(columns, lines, items, sizes, (line, node) => blocked.Add((line, node)), int.MaxValue);
		return blocked;
	}

	/// <summary>
	/// How many pairs <see cref="FindBlocked"/> would find, counting no further
	/// than <paramref name="limit"/>: a move that blocks that many is no better
	/// than the best one so far, whatever the rest.
	/// </summary>
	private static int CountBlocked(
		int[] columns,
		List<(int A, int B)> lines,
		UMLLayerItems items,
		Vector2[] sizes,
		int limit
	)
	{
		return ScanBlocked(columns, lines, items, sizes, (_, _) => { }, limit);
	}

	private static int ScanBlocked(
		int[] columns,
		List<(int A, int B)> lines,
		UMLLayerItems items,
		Vector2[] sizes,
		Action<(int A, int B), int> found,
		int limit
	)
	{
		int nodeCount = items.NodeCount;
		var cells = new Vector2I[nodeCount];
		for (int node = 0; node < nodeCount; node++)
		{
			cells[node] = items.CellOf(node, columns);
		}

		(Vector2[] positions, _) = UMLCellGrid.Place(cells, sizes, Vector2I.Zero);
		var boxes = new Rect2[nodeCount];
		for (int node = 0; node < nodeCount; node++)
		{
			boxes[node] = new Rect2(positions[node], sizes[node]);
		}

		int count = 0;
		foreach ((int a, int b) in lines)
		{
			Vector2 start = boxes[a].GetCenter();
			Vector2 end = boxes[b].GetCenter();

			// The box around the line, to pass over most nodes without the
			// exact test.
			var reach = new Rect2(start, Vector2.Zero).Expand(end);
			for (int node = 0; node < nodeCount; node++)
			{
				if (
					node != a
					&& node != b
					&& reach.Intersects(boxes[node], includeBorders: true)
					&& UMLGeometry.SegmentIntersectsRect(start, end, boxes[node])
				)
				{
					found((a, b), node);
					if (++count >= limit)
					{
						return count;
					}
				}
			}
		}

		return count;
	}
}
