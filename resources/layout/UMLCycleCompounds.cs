using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Lays out cycles of hierarchical relationships (task 3.5, ADR-0002).
///
/// A cycle has no "above": each of its nodes would have to sit above the
/// next one round. So the nodes of every cycle, more exactly of every
/// strongly connected component (nodes that can all reach each other along
/// hierarchical relationships), are collapsed into one item of the layered
/// layout, a cycle compound. What is left has no cycles, and is layered as
/// usual; the compound takes one row, made as tall as it needs.
///
/// Inside the compound the nodes go round a ring: the border of the smallest
/// block of whole cells that holds them, in the order of the cycle, so each
/// relationship of the cycle joins two neighbouring cells and no node is
/// hidden inside. The ring is turned so that nodes with lines to rows above
/// the compound sit along its top, and those with lines to rows below along
/// its bottom.
/// </summary>
public static class UMLCycleCompounds
{
	/// <summary>
	/// Every strongly connected component of more than one node in
	/// <paramref name="edges"/>, in the order of the first node of each.
	/// Each lists its nodes in the order a depth-first walk along the edges
	/// reaches them, starting at its first node and taking neighbours in
	/// declaration order, which for a plain cycle is the cycle itself.
	/// </summary>
	public static List<List<int>> Find(int nodeCount, List<(int From, int To)> edges)
	{
		List<int>[] outgoing = new List<int>[nodeCount];
		for (int node = 0; node < nodeCount; node++)
		{
			outgoing[node] = [];
		}

		foreach ((int from, int to) in edges)
		{
			outgoing[from].Add(to);
		}

		foreach (List<int> targets in outgoing)
		{
			targets.Sort();
		}

		int[] component = FindComponents(outgoing);
		List<List<int>> cycles = [];
		var seen = new HashSet<int>();
		for (int node = 0; node < nodeCount; node++)
		{
			if (!seen.Add(component[node]))
			{
				continue;
			}

			List<int> walk = Walk(node, outgoing, component);
			if (walk.Count > 1)
			{
				cycles.Add(walk);
			}
		}

		return cycles;
	}

	/// <summary>
	/// Tarjan's algorithm: the strongly connected component of every node,
	/// as a number shared by the nodes of one component.
	/// </summary>
	private static int[] FindComponents(List<int>[] outgoing)
	{
		int nodeCount = outgoing.Length;
		int[] index = Enumerable.Repeat(-1, nodeCount).ToArray();
		int[] lowest = new int[nodeCount];
		int[] component = new int[nodeCount];
		bool[] onStack = new bool[nodeCount];
		var stack = new Stack<int>();
		int nextIndex = 0;
		int nextComponent = 0;

		// A local function: it is visible only inside FindComponents and reads
		// and writes its variables directly, so the recursion doesn't have to
		// pass them along.
		void Visit(int node)
		{
			index[node] = nextIndex;
			lowest[node] = nextIndex;
			nextIndex++;
			stack.Push(node);
			onStack[node] = true;

			foreach (int next in outgoing[node])
			{
				if (index[next] < 0)
				{
					Visit(next);
					lowest[node] = Mathf.Min(lowest[node], lowest[next]);
				}
				else if (onStack[next])
				{
					lowest[node] = Mathf.Min(lowest[node], index[next]);
				}
			}

			// The first node of its component the search reached: everything
			// above it on the stack is the rest of the component.
			if (lowest[node] == index[node])
			{
				int member;
				do
				{
					member = stack.Pop();
					onStack[member] = false;
					component[member] = nextComponent;
				} while (member != node);

				nextComponent++;
			}
		}

		for (int node = 0; node < nodeCount; node++)
		{
			if (index[node] < 0)
			{
				Visit(node);
			}
		}

		return component;
	}

	/// <summary>
	/// The nodes of <paramref name="start"/>'s component in the order a
	/// depth-first walk from it, staying inside the component, reaches them.
	/// </summary>
	private static List<int> Walk(int start, List<int>[] outgoing, int[] component)
	{
		List<int> order = [];
		var reached = new HashSet<int>();
		var pending = new Stack<int>();
		pending.Push(start);
		while (pending.Count > 0)
		{
			int node = pending.Pop();
			if (!reached.Add(node))
			{
				continue;
			}

			order.Add(node);

			// Pushed last to first, so the first neighbour is walked first.
			foreach (int next in Enumerable.Reverse(outgoing[node]))
			{
				if (component[next] == component[start] && !reached.Contains(next))
				{
					pending.Push(next);
				}
			}
		}

		return order;
	}

	/// <summary>
	/// The items of the layered layout: each of <paramref name="cycles"/> one
	/// compound, the size of its ring, and every other node an item of its
	/// own. Items are numbered in the order of their first node.
	/// </summary>
	public static UMLLayerItems Collapse(int nodeCount, List<List<int>> cycles)
	{
		int[] cycleOf = Enumerable.Repeat(-1, nodeCount).ToArray();
		for (int cycle = 0; cycle < cycles.Count; cycle++)
		{
			foreach (int node in cycles[cycle])
			{
				cycleOf[node] = cycle;
			}
		}

		int[] itemOf = new int[nodeCount];
		int[] itemOfCycle = Enumerable.Repeat(-1, cycles.Count).ToArray();
		List<Vector2I> sizes = [];
		for (int node = 0; node < nodeCount; node++)
		{
			int cycle = cycleOf[node];
			if (cycle < 0)
			{
				itemOf[node] = sizes.Count;
				sizes.Add(Vector2I.One);
			}
			else
			{
				if (itemOfCycle[cycle] < 0)
				{
					itemOfCycle[cycle] = sizes.Count;
					sizes.Add(RingSize(cycles[cycle].Count));
				}

				itemOf[node] = itemOfCycle[cycle];
			}
		}

		return new UMLLayerItems(itemOf, [.. sizes]);
	}

	/// <summary>
	/// The smallest block of cells, at least as wide as it is tall and at most
	/// one cell wider, whose border has room for <paramref name="count"/>
	/// nodes: 2 → 2×1, 3–4 → 2×2, 5–6 → 3×2, 7–8 → 3×3, …
	/// </summary>
	public static Vector2I RingSize(int count)
	{
		for (int height = 1; ; height++)
		{
			foreach (int width in new[] { height, height + 1 })
			{
				if (RingCells(new Vector2I(width, height)).Count >= count)
				{
					return new Vector2I(width, height);
				}
			}
		}
	}

	/// <summary>
	/// The border cells of a block of <paramref name="size"/>, clockwise
	/// from the top-left: along the top, down the right, back along the
	/// bottom and up the left.
	/// </summary>
	public static List<Vector2I> RingCells(Vector2I size)
	{
		List<Vector2I> cells = [];
		for (int x = 0; x < size.X; x++)
		{
			cells.Add(new Vector2I(x, 0));
		}

		for (int y = 1; y < size.Y; y++)
		{
			cells.Add(new Vector2I(size.X - 1, y));
		}

		if (size.Y > 1)
		{
			for (int x = size.X - 2; x >= 0; x--)
			{
				cells.Add(new Vector2I(x, size.Y - 1));
			}

			for (int y = size.Y - 2; y > 0; y--)
			{
				cells.Add(new Vector2I(0, y));
			}
		}

		return cells;
	}

	/// <summary>
	/// Puts the nodes of every compound on their cells, once the rows are
	/// known. Of the ways round the ring, starting at each node and going
	/// either way, with spare cells at the end, the one taken leaves the
	/// fewest of the <paramref name="lines"/> leaving the compound for a row
	/// above from a node not on its top, or for a row below from a node not on
	/// its bottom. Ties go to the fewest lines along the compound's row from a
	/// node on neither side, then to the first-declared node at the top-left,
	/// then to clockwise.
	/// </summary>
	/// <param name="cycles">The cycles as <see cref="Find"/> gave them.</param>
	/// <param name="lines">Every relationship as the two nodes it joins.</param>
	public static void Arrange(UMLLayerItems items, List<List<int>> cycles, List<(int A, int B)> lines)
	{
		foreach (List<int> cycle in cycles)
		{
			int item = items.ItemOf(cycle[0]);
			int layer = items.LayerOf(cycle[0]);
			Vector2I size = items.SizeOf(item);

			// How many lines each node has to rows above, to rows below and
			// along its own row.
			var up = new Dictionary<int, int>();
			var down = new Dictionary<int, int>();
			var along = new Dictionary<int, int>();
			foreach ((int a, int b) in lines)
			{
				foreach ((int own, int other) in new[] { (a, b), (b, a) })
				{
					if (items.ItemOf(own) != item || items.ItemOf(other) == item)
					{
						continue;
					}

					int otherLayer = items.LayerOf(other);
					Dictionary<int, int> count = otherLayer < layer ? up : otherLayer > layer ? down : along;
					count[own] = count.GetValueOrDefault(own) + 1;
				}
			}

			List<Vector2I> clockwise = RingCells(size);
			List<Vector2I> anticlockwise = [clockwise[0], .. Enumerable.Reverse(clockwise.Skip(1))];

			(int Misplaced, int Inner, int TopLeft, int Turn) bestCost = (int.MaxValue, 0, 0, 0);
			List<Vector2I> bestCells = null;
			int bestStart = 0;
			foreach ((List<Vector2I> cells, int turn) in new[] { (clockwise, 0), (anticlockwise, 1) })
			{
				for (int start = 0; start < cycle.Count; start++)
				{
					int misplaced = 0;
					int inner = 0;
					for (int i = 0; i < cycle.Count; i++)
					{
						int node = cycle[(start + i) % cycle.Count];
						Vector2I cell = cells[i];
						if (cell.Y != 0)
						{
							misplaced += up.GetValueOrDefault(node);
						}

						if (cell.Y != size.Y - 1)
						{
							misplaced += down.GetValueOrDefault(node);
						}

						if (cell.X != 0 && cell.X != size.X - 1)
						{
							inner += along.GetValueOrDefault(node);
						}
					}

					(int, int, int, int) cost = (misplaced, inner, cycle[start], turn);
					if (cost.CompareTo(bestCost) < 0)
					{
						bestCost = cost;
						bestCells = cells;
						bestStart = start;
					}
				}
			}

			for (int i = 0; i < cycle.Count; i++)
			{
				items.SetOffset(cycle[(bestStart + i) % cycle.Count], bestCells[i]);
			}
		}
	}
}
