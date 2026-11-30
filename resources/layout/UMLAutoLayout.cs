using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Places the nodes of a diagram that arrived without coordinates, which is what
/// every PlantUML file that GodoUML did not write itself looks like.
///
/// The diagram is split into connected groups, each laid out on its own and
/// then packed on shelves towards <see cref="TargetAspectRatio"/>; unconnected
/// nodes go in a grid below them all.
///
/// A hierarchical group gets a layered layout in the Sugiyama spirit:
/// hierarchical relationships are read as "this one belongs above that one",
/// a cycle of them is laid out as one block (<see cref="UMLCycleCompounds"/>),
/// nodes are pushed as far down as those relationships require, a node with
/// no parent goes just above its children, a node with no hierarchical
/// relationship at all hangs below a node it is joined to, and each row
/// is then ordered, by every relationship, to keep the lines between rows as
/// untangled as the barycentre rule can manage. Finally every node gets a
/// grid column (<see cref="UMLColumnAssignment"/>), chosen so that the
/// straight lines run clear of the nodes they pass, and where one still runs
/// through a node, <see cref="UMLLineClearance"/> reorders the rows around it.
///
/// In an association group nothing belongs above anything else, so it is laid
/// out radially around its most connected node instead
/// (<see cref="UMLRadialLayout"/>).
///
/// Everything is worked out on a grid of whole cells and only then turned
/// into pixels, with room for each node's size as estimated from the text it
/// shows (<see cref="UMLNodeSize"/>): the columns and rows of a layered
/// group and of the unconnected grid take the size of their largest node
/// (<see cref="UMLCellGrid"/>), and an association group is spaced for its
/// largest node.
/// </summary>
public static class UMLAutoLayout
{
	/// <summary>
	/// The size of one cell of the layout's grid: a node of
	/// <see cref="UMLNodeSize.LayoutMinimum"/> with <see cref="ColumnGap"/> to
	/// its right and <see cref="RowGap"/> below. A column or row holding a
	/// bigger node grows to fit it (<see cref="UMLCellGrid"/>).
	/// </summary>
	public const float ColumnSpacing = 240.0f;
	public const float RowSpacing = 170.0f;

	/// <summary>The least room left between two columns, and between two rows, of nodes.</summary>
	public const float ColumnGap = 80.0f;
	public const float RowGap = 70.0f;

	public const float Margin = 40.0f;

	/// <summary>How far apart <see cref="Separate"/> pushes two boxes by default.</summary>
	public const float ClearanceBuffer = 20.0f;

	/// <summary>
	/// The width-to-height ratio the layout aims for where it has a choice: the
	/// width of the shelves the groups are packed on, and of the grid of
	/// unconnected nodes when nothing else is in the diagram. A constant, never
	/// a setting or the window size, so the layout depends only on the source
	/// (ADR-0002).
	/// </summary>
	public const float TargetAspectRatio = 4.0f / 3.0f;

	/// <summary>
	/// The narrowest the grid of unconnected nodes gets, so that a handful of
	/// them still stand in one row.
	/// </summary>
	public const int MinimumGridColumns = 4;

	private const int OrderingSweeps = 4;
	private const int SeparationPasses = 32;
	private const float OverlapTolerance = 0.01f;
	private const float RadialTolerance = 0.001f;
	private const float Tolerance = 0.01f;

	public static void Apply(UMLDiagram diagram)
	{
		Assign(Layout(diagram.Nodes, diagram.Relationships));
	}

	/// <summary>
	/// Places the nodes that have no position. The layout is worked out for every
	/// node, positioned or not, and the positioned ones just don't take their
	/// cells. So pinning a node, or resetting its position, leaves the cells of
	/// all the others where they were. A node may land on top of a positioned
	/// one; the class canvas pushes it aside, the same way it does while a node
	/// is dragged over it, and <see cref="SeparateFromPositioned"/> does the same
	/// for callers whose positions end up in the source.
	/// </summary>
	public static void ApplyToUnpositioned(UMLDiagram diagram)
	{
		if (diagram.Nodes.All(node => node.Position != null))
		{
			return;
		}

		Dictionary<UMLNode, Vector2> positions = Layout(diagram.Nodes, diagram.Relationships);
		Assign(positions.Where(entry => entry.Key.Position == null).ToDictionary());
	}

	/// <summary>
	/// Pushes the auto-positioned nodes off the positioned ones and off each
	/// other, as the class canvas would, taking every node to be the size
	/// the layout gives it (<see cref="UMLNodeSize.ForLayout"/>). For positions that will be written into
	/// the source, such as an import or a paste, where no canvas push follows.
	/// </summary>
	public static void SeparateFromPositioned(UMLDiagram diagram)
	{
		List<UMLNode> movable = [];
		List<Rect2> restBoxes = [];
		List<Rect2> fixedBoxes = [];
		foreach (UMLNode node in diagram.Nodes)
		{
			var box = new Rect2(node.Position.Value, UMLNodeSize.Estimate(node));
			if (node.IsAutoPositioned)
			{
				movable.Add(node);
				restBoxes.Add(box);
			}
			else
			{
				fixedBoxes.Add(box);
			}
		}

		Vector2[] separated = Separate(restBoxes, fixedBoxes);
		for (int i = 0; i < movable.Count; i++)
		{
			movable[i].Position = separated[i];
		}
	}

	/// <summary>
	/// Computes where <paramref name="nodes"/> would go on the layout's grid.
	/// Nothing is mutated.
	/// </summary>
	public static Dictionary<UMLNode, Vector2> Layout(List<UMLNode> nodes, List<UMLRelationship> relationships)
	{
		(List<List<UMLNode>> groups, List<UMLNode> unconnected) = FindConnectedGroups(nodes, relationships);
		List<Block> blocks = groups
			.Select(group =>
				IsHierarchical(group, relationships)
					? LayOutLayered(group, relationships)
					: LayOutRadial(group, relationships)
			)
			.ToList();

		Dictionary<UMLNode, Vector2> positions = [];
		float gridTop = 0.0f;
		int gridColumns = ColumnsForArea(unconnected.Count);

		if (blocks.Count > 0)
		{
			(Vector2[] origins, Vector2 size) = PackOnShelves(blocks);
			for (int i = 0; i < blocks.Count; i++)
			{
				Place(blocks[i], origins[i], positions);
			}

			gridTop = size.Y + RowSpacing;
			gridColumns = Mathf.FloorToInt((size.X / ColumnSpacing) + Tolerance);
		}

		PlaceGrid(unconnected, gridTop, Mathf.Max(MinimumGridColumns, gridColumns), positions);

		// Everything above places the room each node takes, at least
		// LayoutMinimum wide; a narrower node is drawn in the middle of it, so
		// nodes stacked in a column share a centre line whatever their widths.
		foreach (UMLNode node in nodes)
		{
			positions[node] += UMLNodeSize.Inset(node);
		}

		return positions;
	}

	/// <summary>
	/// A part of the diagram laid out on its own, to be put somewhere as a
	/// whole: each node's offset in pixels from the block's top-left corner,
	/// and the block's size in pixels. The size takes in the gap after the
	/// last column and below the last row, so blocks are as big as the cells
	/// they cover.
	/// </summary>
	private sealed record Block(Dictionary<UMLNode, Vector2> Offsets, Vector2 Size);

	/// <summary>
	/// Splits the nodes into connected groups, the nodes joined through
	/// relationships of any type, each laid out on its own; groups and their
	/// nodes keep declaration order. Nodes with no relationship to another node
	/// come back separately as unconnected: they say nothing about where they
	/// belong, so they go in a grid below everything else rather than taking
	/// cells among the groups.
	/// </summary>
	private static (List<List<UMLNode>> Groups, List<UMLNode> Unconnected) FindConnectedGroups(
		List<UMLNode> nodes,
		List<UMLRelationship> relationships
	)
	{
		Dictionary<UMLNode, int> indices = IndexNodes(nodes);

		// Union-find: each node points towards a representative of its group.
		int[] parent = Enumerable.Range(0, nodes.Count).ToArray();
		bool[] related = new bool[nodes.Count];
		foreach (UMLRelationship relationship in relationships)
		{
			if (
				indices.TryGetValue(relationship.From, out int from)
				&& indices.TryGetValue(relationship.To, out int to)
				&& from != to
			)
			{
				related[from] = true;
				related[to] = true;
				parent[FindRepresentative(parent, from)] = FindRepresentative(parent, to);
			}
		}

		var groupsByRoot = new Dictionary<int, List<UMLNode>>();
		List<List<UMLNode>> groups = [];
		List<UMLNode> unconnected = [];
		for (int node = 0; node < nodes.Count; node++)
		{
			if (!related[node])
			{
				unconnected.Add(nodes[node]);
				continue;
			}

			int representative = FindRepresentative(parent, node);
			if (!groupsByRoot.TryGetValue(representative, out List<UMLNode> group))
			{
				group = [];
				groupsByRoot[representative] = group;
				groups.Add(group);
			}

			group.Add(nodes[node]);
		}

		return (groups, unconnected);
	}

	private static int FindRepresentative(int[] parent, int node)
	{
		while (parent[node] != node)
		{
			parent[node] = parent[parent[node]];
			node = parent[node];
		}

		return node;
	}

	/// <summary>
	/// Shelf packing, in pixels: the blocks go left to right in order,
	/// top-aligned, with the width of an empty cell between neighbours, and a
	/// block that would overrun the width starts a new shelf the height of an
	/// empty row below the tallest block of the last. The width is the larger
	/// of the widest block and what <see cref="TargetAspectRatio"/> asks for
	/// the blocks' total area, gaps included, rounded up to whole cells.
	/// Returns each block's top-left corner and the size of the shelves that
	/// were filled.
	/// </summary>
	private static (Vector2[] Origins, Vector2 Size) PackOnShelves(List<Block> blocks)
	{
		float area = blocks.Sum(block => (block.Size.X + ColumnSpacing) * (block.Size.Y + RowSpacing));
		float width = Mathf.Max(
			blocks.Max(block => block.Size.X),
			ColumnsForArea(area / (ColumnSpacing * RowSpacing)) * ColumnSpacing
		);

		var origins = new Vector2[blocks.Count];
		float x = 0.0f;
		float shelfTop = 0.0f;
		float shelfHeight = 0.0f;
		float widest = 0.0f;

		for (int i = 0; i < blocks.Count; i++)
		{
			if (x > 0.0f && x + blocks[i].Size.X > width + Tolerance)
			{
				shelfTop += shelfHeight + RowSpacing;
				shelfHeight = 0.0f;
				x = 0.0f;
			}

			origins[i] = new Vector2(x, shelfTop);
			x += blocks[i].Size.X;
			widest = Mathf.Max(widest, x);
			shelfHeight = Mathf.Max(shelfHeight, blocks[i].Size.Y);
			x += ColumnSpacing;
		}

		return (origins, new Vector2(widest, shelfTop + shelfHeight));
	}

	/// <summary>
	/// How many columns a grid of <paramref name="area"/> cells needs to come
	/// out closest to <see cref="TargetAspectRatio"/> in pixels, rounded up so
	/// that it leans wide. Cells are wider than they are tall, which the
	/// spacing ratio corrects for.
	/// </summary>
	private static int ColumnsForArea(float area)
	{
		return Mathf.CeilToInt(Mathf.Sqrt(area * TargetAspectRatio * RowSpacing / ColumnSpacing));
	}

	/// <summary>
	/// Lays <paramref name="nodes"/> out row by row in declaration order,
	/// <paramref name="columns"/> to a row, starting <paramref name="top"/>
	/// pixels down, the columns and rows sized to their nodes
	/// (<see cref="UMLCellGrid"/>).
	/// </summary>
	private static void PlaceGrid(
		List<UMLNode> nodes,
		float top,
		int columns,
		Dictionary<UMLNode, Vector2> positions
	)
	{
		Vector2I[] cells = Enumerable.Range(0, nodes.Count).Select(i => new Vector2I(i % columns, i / columns)).ToArray();
		Vector2[] sizes = nodes.Select(UMLNodeSize.ForLayout).ToArray();
		(Vector2[] placed, _) = UMLCellGrid.Place(cells, sizes, Vector2I.Zero);
		for (int i = 0; i < nodes.Count; i++)
		{
			positions[nodes[i]] = new Vector2(Margin, Margin + top) + placed[i];
		}
	}

	private static void Place(Block block, Vector2 origin, Dictionary<UMLNode, Vector2> positions)
	{
		foreach ((UMLNode node, Vector2 offset) in block.Offsets)
		{
			positions[node] = new Vector2(Margin, Margin) + origin + offset;
		}
	}

	/// <summary>
	/// Whether <paramref name="group"/> is a hierarchical group, one with a
	/// hierarchical relationship between two of its nodes, which gets rows.
	/// Otherwise it is an association group, which is laid out radially.
	/// </summary>
	private static bool IsHierarchical(List<UMLNode> group, List<UMLRelationship> relationships)
	{
		HashSet<UMLNode> members = [.. group];
		return relationships.Any(relationship =>
			relationship.Type.IsHierarchical()
			&& relationship.From != relationship.To
			&& members.Contains(relationship.From)
			&& members.Contains(relationship.To)
		);
	}

	/// <summary>
	/// The radial layout of an association group, moved so that its leftmost
	/// and topmost nodes touch the block's edges. Its nodes are off the grid,
	/// so the block covers every cell they reach into, and the offsets are
	/// rounded to whole pixels for the positions written into the source.
	///
	/// The rings are spaced for the group's largest node, as if every cell were
	/// that big (<see cref="RadialCell"/>), and each node keeps its exact
	/// radial position, centred across its cell like a node in a column.
	/// </summary>
	private static Block LayOutRadial(List<UMLNode> group, List<UMLRelationship> relationships)
	{
		Dictionary<UMLNode, Vector2> cells = UMLRadialLayout.Layout(group, relationships);
		var topLeft = new Vector2(cells.Values.Min(cell => cell.X), cells.Values.Min(cell => cell.Y));
		var bottomRight = new Vector2(cells.Values.Max(cell => cell.X), cells.Values.Max(cell => cell.Y));
		Vector2 largest = group.Select(UMLNodeSize.ForLayout).Aggregate((a, b) => a.Max(b));
		Vector2 spacing = RadialCell(largest);
		float room = largest.X;

		Dictionary<UMLNode, Vector2> offsets = cells.ToDictionary(
			entry => entry.Key,
			entry =>
				((entry.Value - topLeft) * spacing).Round()
				+ new Vector2((room - UMLNodeSize.ForLayout(entry.Key).X) / 2.0f, 0.0f)
		);

		// A span of exactly two cells covers three; the tolerance keeps a
		// rounding error from turning it into four.
		Vector2 span = bottomRight - topLeft;
		int columns = Mathf.CeilToInt(span.X - RadialTolerance) + 1;
		int rows = Mathf.CeilToInt(span.Y - RadialTolerance) + 1;
		return new Block(offsets, new Vector2(columns, rows) * spacing);
	}

	/// <summary>
	/// The cell a radial group is laid out on, given its
	/// <paramref name="largest"/> node: as wide and tall as that node plus the
	/// gaps, and never smaller than a cell of the grid. The radial layout only
	/// keeps nodes a cell apart, in any direction, not a cell apart across or
	/// down, so two nodes may also sit diagonally a cell apart; boxes that
	/// fill most of a cell both ways could then overlap. They can't while
	/// <c>(w / cellW)² + (h / cellH)² ≤ 1</c>, which a cell of the grid with
	/// nodes of <see cref="UMLNodeSize.LayoutMinimum"/> meets easily; past it
	/// the cell grows evenly until it holds again.
	/// </summary>
	private static Vector2 RadialCell(Vector2 largest)
	{
		var cell = new Vector2(
			Mathf.Max(ColumnSpacing, largest.X + ColumnGap),
			Mathf.Max(RowSpacing, largest.Y + RowGap)
		);
		float filled = (largest / cell).LengthSquared();
		return filled > 1.0f ? (cell * Mathf.Sqrt(filled)).Ceil() : cell;
	}

	/// <summary>
	/// The layered layout of <paramref name="nodes"/>: rows decided by the
	/// hierarchical relationships, each row ordered by all of them. The rows
	/// hold items (<see cref="UMLLayerItems"/>), and every step up to the
	/// columns works on those; the nodes get their cells from them at the end.
	/// </summary>
	private static Block LayOutLayered(List<UMLNode> nodes, List<UMLRelationship> relationships)
	{
		Dictionary<UMLNode, int> indices = IndexNodes(nodes);
		(List<(int From, int To)> hierarchy, List<(int From, int To)> pulls) = BuildEdges(relationships, indices);

		// Each cycle of hierarchical relationships becomes one item, so the
		// edges between items have none, and the layering can't loop.
		List<List<int>> cycles = UMLCycleCompounds.Find(nodes.Count, hierarchy);
		UMLLayerItems items = UMLCycleCompounds.Collapse(nodes.Count, cycles);
		List<(int From, int To)> itemHierarchy = BetweenItems(hierarchy, items);
		int[] layers = AssignLayers(items.ItemCount, itemHierarchy);
		MoveRootsDown(layers, itemHierarchy);
		HangSatellites(layers, items, hierarchy, pulls);
		items.SetLayers(layers);
		UMLCycleCompounds.Arrange(items, cycles, [.. hierarchy, .. pulls]);

		// Once the rows are known, every relationship between items of
		// different rows runs down like a hierarchical one, and needs
		// placeholders if it skips rows, associations and dependencies
		// included, though they never decided the rows. One within a row is a
		// join, whose two ends the ordering tries to make neighbours.
		List<(int Top, int Bottom)> downwards = [];
		List<(int A, int B)> alongRows = [];
		foreach ((int a, int b) in hierarchy.Concat(pulls))
		{
			if (items.ItemOf(a) == items.ItemOf(b))
			{
				continue;
			}

			if (items.LayerOf(a) == items.LayerOf(b))
			{
				alongRows.Add((a, b));
			}
			else
			{
				downwards.Add(items.LayerOf(a) < items.LayerOf(b) ? (a, b) : (b, a));
			}
		}

		List<(int From, int To)> sameRow = BetweenItems(alongRows, items);
		List<(int A, int B)> lines = [.. downwards, .. alongRows, .. WithinItems(hierarchy.Concat(pulls), items)];
		(
			List<(int From, int To, int FromOffset, int ToOffset)> edges,
			int[] slotLayers,
			List<(int Top, int Bottom)> lineEnds
		) = SplitLongEdges(downwards, items, layers);
		List<(int From, int To)> slotEdges = edges.Select(edge => (edge.From, edge.To)).ToList();
		List<List<int>> rows = GroupIntoRows(slotLayers.Length, slotLayers);

		OrderRows(rows, [.. slotEdges, .. sameRow], slotLayers);
		GatherSameRowNeighbours(rows, sameRow, slotEdges, slotLayers, items.ItemCount);
		var assignment = new UMLColumnAssignment(rows, edges, slotLayers, lineEnds, items);
		Vector2[] sizes = nodes.Select(UMLNodeSize.ForLayout).ToArray();
		int[] columns = UMLLineClearance.Improve(rows, assignment.Assign, slotLayers, lines, lineEnds, items, sizes);
		return PlaceRows(nodes, sizes, columns, items);
	}

	/// <summary>
	/// <paramref name="edges"/> between nodes as edges between their items,
	/// leaving out those within one item.
	/// </summary>
	private static List<(int From, int To)> BetweenItems(IEnumerable<(int From, int To)> edges, UMLLayerItems items)
	{
		return edges
			.Where(edge => items.ItemOf(edge.From) != items.ItemOf(edge.To))
			.Select(edge => (items.ItemOf(edge.From), items.ItemOf(edge.To)))
			.ToList();
	}

	/// <summary>
	/// The relationships between two nodes of one item. The item places those
	/// nodes itself, but their lines must still run clear of the others.
	/// </summary>
	private static List<(int A, int B)> WithinItems(IEnumerable<(int From, int To)> edges, UMLLayerItems items)
	{
		return edges
			.Where(edge => items.ItemOf(edge.From) == items.ItemOf(edge.To))
			.Select(edge => (edge.From, edge.To))
			.ToList();
	}

	/// <summary>
	/// Pushes the <paramref name="movable"/> boxes out of each other and out of the
	/// <paramref name="fixedBoxes"/>, like a force field around every box: an
	/// overlapping box is shoved along the line between the two centres until
	/// <paramref name="clearance"/> separates them. Fixed boxes never move and push
	/// with full force; two movable boxes split the push between them. Pushes can
	/// cascade, so the pass repeats until nothing overlaps or the pass budget runs
	/// out. Returns the new top-left corners of <paramref name="movable"/>, in order.
	/// </summary>
	public static Vector2[] Separate(
		IReadOnlyList<Rect2> movable,
		IReadOnlyList<Rect2> fixedBoxes,
		float clearance = ClearanceBuffer
	)
	{
		Rect2[] boxes = [.. movable];

		for (int pass = 0; pass < SeparationPasses; pass++)
		{
			bool moved = false;

			for (int i = 0; i < boxes.Length; i++)
			{
				for (int j = i + 1; j < boxes.Length; j++)
				{
					Vector2 push = Repulsion(boxes[i], boxes[j], clearance, Vector2.Right);
					if (push != Vector2.Zero)
					{
						boxes[i].Position -= push / 2.0f;
						boxes[j].Position += push / 2.0f;
						moved = true;
					}
				}
			}

			// Fixed boxes go last so that, if the budget runs out, the leftover
			// overlaps are between movable boxes rather than over a fixed one.
			for (int i = 0; i < boxes.Length; i++)
			{
				foreach (Rect2 fixedBox in fixedBoxes)
				{
					Vector2 push = Repulsion(fixedBox, boxes[i], clearance, Vector2.Down);
					if (push != Vector2.Zero)
					{
						boxes[i].Position += push;
						moved = true;
					}
				}
			}

			if (!moved)
			{
				break;
			}
		}

		return boxes.Select(box => box.Position).ToArray();
	}

	/// <summary>
	/// How far <paramref name="target"/> has to move, directly away from the centre
	/// of <paramref name="source"/>, for the two to be <paramref name="clearance"/>
	/// apart; zero when they already are. Boxes sharing a centre are pushed along
	/// <paramref name="fallback"/>.
	/// </summary>
	private static Vector2 Repulsion(Rect2 source, Rect2 target, float clearance, Vector2 fallback)
	{
		Vector2 between = target.GetCenter() - source.GetCenter();
		Vector2 overlap = ((source.Size + target.Size) / 2.0f) + (Vector2.One * clearance) - between.Abs();
		if (overlap.X <= OverlapTolerance || overlap.Y <= OverlapTolerance)
		{
			return Vector2.Zero;
		}

		Vector2 direction = between.LengthSquared() > OverlapTolerance ? between.Normalized() : fallback;

		// Travelling along the direction, the boxes separate as soon as either
		// axis clears, so the push is the shorter of the two distances.
		float distance = float.PositiveInfinity;
		if (Mathf.Abs(direction.X) > Mathf.Epsilon)
		{
			distance = overlap.X / Mathf.Abs(direction.X);
		}

		if (Mathf.Abs(direction.Y) > Mathf.Epsilon)
		{
			distance = Mathf.Min(distance, overlap.Y / Mathf.Abs(direction.Y));
		}

		return direction * distance;
	}

	private static void Assign(Dictionary<UMLNode, Vector2> positions)
	{
		foreach ((UMLNode node, Vector2 position) in positions)
		{
			node.Position = position;
			node.IsAutoPositioned = true;
		}
	}

	private static Dictionary<UMLNode, int> IndexNodes(List<UMLNode> nodes)
	{
		var indices = new Dictionary<UMLNode, int>(nodes.Count);
		for (int i = 0; i < nodes.Count; i++)
		{
			indices[nodes[i]] = i;
		}

		return indices;
	}

	/// <summary>
	/// Sorts the relationships between the laid-out nodes into two kinds of edge.
	/// A hierarchical relationship becomes an "above/below" edge that decides the
	/// layers: a generalization points from the general classifier to the
	/// specific one, so superclasses end up on top, and an aggregation points from
	/// the whole to its parts. Associations and dependencies only become
	/// <c>Pulls</c>, which draw their two nodes together when a row is ordered
	/// but never move a node to another row, except to hang a satellite node
	/// below its neighbour: in real designs they often form cycles, and letting
	/// them decide the layers made cycle removal fire on ordinary diagrams (see
	/// ADR-0002).
	/// </summary>
	private static (List<(int From, int To)> Hierarchy, List<(int From, int To)> Pulls) BuildEdges(
		List<UMLRelationship> relationships,
		Dictionary<UMLNode, int> indices
	)
	{
		List<(int From, int To)> hierarchy = [];
		List<(int From, int To)> pulls = [];

		foreach (UMLRelationship relationship in relationships)
		{
			if (
				!indices.TryGetValue(relationship.From, out int from)
				|| !indices.TryGetValue(relationship.To, out int to)
				|| from == to
			)
			{
				continue;
			}

			if (Orient(relationship) is (UMLNode above, UMLNode below))
			{
				hierarchy.Add((indices[above], indices[below]));
			}
			else
			{
				pulls.Add((from, to));
			}
		}

		return (hierarchy, pulls);
	}

	/// <summary>
	/// The relationship as the layout reads it: which of its two nodes belongs
	/// above the other. Null for an association or dependency, which leaves the
	/// rows alone.
	/// </summary>
	public static (UMLNode Above, UMLNode Below)? Orient(UMLRelationship relationship)
	{
		if (!relationship.Type.IsHierarchical())
		{
			return null;
		}

		return relationship.Direction.DecoratesTo()
			? (relationship.To, relationship.From)
			: (relationship.From, relationship.To);
	}

	/// <summary>
	/// Longest-path layering. The edges arrive without cycles, but the passes
	/// are still capped at one per node as a guard against looping forever.
	/// </summary>
	private static int[] AssignLayers(int nodeCount, List<(int From, int To)> edges)
	{
		int[] layers = new int[nodeCount];

		for (int pass = 0; pass < nodeCount; pass++)
		{
			bool changed = false;
			foreach ((int from, int to) in edges)
			{
				if (layers[to] < layers[from] + 1)
				{
					layers[to] = layers[from] + 1;
					changed = true;
				}
			}

			if (!changed)
			{
				break;
			}
		}

		return layers;
	}

	/// <summary>
	/// Longest-path layering counts rows down from the top, so every item
	/// without a parent starts in row 0, however far down its children are,
	/// and its lines to them skip every row between. This moves each item
	/// with no parent but some children down to one row above the highest of
	/// its children. One pass is enough: such an item is nobody's child, so
	/// moving it moves no other item's children.
	/// </summary>
	private static void MoveRootsDown(int[] layers, List<(int From, int To)> edges)
	{
		bool[] hasParent = new bool[layers.Length];
		int[] highestChild = Enumerable.Repeat(int.MaxValue, layers.Length).ToArray();
		foreach ((int from, int to) in edges)
		{
			hasParent[to] = true;
			highestChild[from] = Mathf.Min(highestChild[from], layers[to]);
		}

		for (int item = 0; item < layers.Length; item++)
		{
			if (!hasParent[item] && highestChild[item] != int.MaxValue)
			{
				layers[item] = highestChild[item] - 1;
			}
		}
	}

	/// <summary>
	/// Gives each satellite node, a node of the group with no hierarchical
	/// relationship of its own, the row just below the node it hangs from.
	/// Nothing above or below says where it belongs, and left to the layering
	/// it would sit in the top row, however far away the nodes it is joined
	/// to. A breadth-first walk starts from all the other nodes at once, in
	/// declaration order, and follows associations and dependencies, either
	/// way round; each satellite hangs one row below the node it is first
	/// reached from. So a chain of satellites runs down one row per node, and
	/// the walk breaks a ring of them where it meets itself. The rows of the
	/// other nodes never change. Satellites are never part of a cycle
	/// compound, so each is an item of its own.
	/// </summary>
	private static void HangSatellites(
		int[] layers,
		UMLLayerItems items,
		List<(int From, int To)> hierarchy,
		List<(int From, int To)> pulls
	)
	{
		bool[] reached = new bool[items.NodeCount];
		foreach ((int from, int to) in hierarchy)
		{
			reached[from] = true;
			reached[to] = true;
		}

		List<int>[] neighbours = BuildNeighbours(items.NodeCount, pulls);
		var queue = new Queue<int>(Enumerable.Range(0, items.NodeCount).Where(node => reached[node]));
		while (queue.Count > 0)
		{
			int node = queue.Dequeue();
			foreach (int neighbour in neighbours[node].Order())
			{
				if (reached[neighbour])
				{
					continue;
				}

				reached[neighbour] = true;
				layers[items.ItemOf(neighbour)] = layers[items.ItemOf(node)] + 1;
				queue.Enqueue(neighbour);
			}
		}
	}

	/// <summary>
	/// Turns the <paramref name="lines"/> between nodes, each running down from
	/// its first node to its second, into edges between the items in the rows,
	/// breaking every line that skips rows into a chain through a placeholder
	/// in each row it crosses. Lines are drawn straight, so a line from row 0
	/// to row 2 would otherwise run through whatever sits below its upper end
	/// in row 1; the placeholder takes a cell there, and
	/// <see cref="UMLColumnAssignment"/> puts that cell where the line crosses
	/// the row. Placeholders are numbered on from the items, and the returned
	/// layers cover them too. They are ordered like items but never placed.
	/// Each edge carries the columns of its two ends within their items, the
	/// offsets of the nodes the line really ends at; a placeholder's is 0.
	/// <c>LineEnds</c> holds, for each placeholder in the same order, the two
	/// nodes its line runs between, the upper one first.
	/// </summary>
	private static (
		List<(int From, int To, int FromOffset, int ToOffset)> Edges,
		int[] Layers,
		List<(int Top, int Bottom)> LineEnds
	) SplitLongEdges(List<(int Top, int Bottom)> lines, UMLLayerItems items, int[] layers)
	{
		List<int> allLayers = [.. layers];
		List<(int From, int To, int FromOffset, int ToOffset)> split = [];
		List<(int Top, int Bottom)> lineEnds = [];

		foreach ((int top, int bottom) in lines)
		{
			int previous = items.ItemOf(top);
			int previousOffset = items.OffsetOf(top).X;
			for (int layer = items.LayerOf(top) + 1; layer < items.LayerOf(bottom); layer++)
			{
				int placeholder = allLayers.Count;
				allLayers.Add(layer);
				lineEnds.Add((top, bottom));
				split.Add((previous, placeholder, previousOffset, 0));
				previous = placeholder;
				previousOffset = 0;
			}

			split.Add((previous, items.ItemOf(bottom), previousOffset, items.OffsetOf(bottom).X));
		}

		return (split, allLayers.ToArray(), lineEnds);
	}

	private static List<List<int>> GroupIntoRows(int nodeCount, int[] layers)
	{
		int rowCount = 0;
		foreach (int layer in layers)
		{
			rowCount = layer + 1 > rowCount ? layer + 1 : rowCount;
		}

		List<List<int>> rows = new(rowCount);
		for (int i = 0; i < rowCount; i++)
		{
			rows.Add([]);
		}

		for (int node = 0; node < nodeCount; node++)
		{
			rows[layers[node]].Add(node);
		}

		return rows;
	}

	/// <summary>
	/// Barycentre sweeps: a node drifts towards the average position of the nodes
	/// it is connected to in the row above, then in the row below, until the rows
	/// settle. Ties keep declaration order, so the result never depends on
	/// dictionary iteration order.
	/// </summary>
	private static void OrderRows(List<List<int>> rows, List<(int From, int To)> edges, int[] layers)
	{
		List<int>[] neighbours = BuildNeighbours(layers.Length, edges);
		int[] positions = new int[layers.Length];
		UpdatePositions(rows, positions);

		for (int sweep = 0; sweep < OrderingSweeps; sweep++)
		{
			bool downwards = sweep % 2 == 0;
			for (int row = 0; row < rows.Count; row++)
			{
				int index = downwards ? row : rows.Count - 1 - row;
				SortRow(rows[index], neighbours, positions, layers, downwards ? index - 1 : index + 1);
				UpdatePositions(rows, positions);
			}
		}
	}

	/// <summary>
	/// Two nodes of one row joined by a relationship have a straight line
	/// along the row, which runs through every node standing between them. The
	/// barycentre sweeps only look at the rows above and below, so this pass
	/// moves one of the two next to the other wherever that leaves fewer such
	/// lines, preferring the move that crosses the fewest lines to the
	/// neighbouring rows. Some rows can't be fixed, such as three nodes each
	/// joined to both others; those keep a line through a node.
	/// </summary>
	private static void GatherSameRowNeighbours(
		List<List<int>> rows,
		List<(int From, int To)> sameRow,
		List<(int From, int To)> betweenRows,
		int[] layers,
		int nodeCount
	)
	{
		int[] positions = new int[layers.Length];
		UpdatePositions(rows, positions);

		foreach (List<int> row in rows)
		{
			if (row.Count < 3)
			{
				continue;
			}

			int layer = layers[row[0]];
			List<(int From, int To)> joins = sameRow.Where(join => layers[join.From] == layer).ToList();
			List<(int From, int To)> outgoing = betweenRows
				.Where(edge => layers[edge.From] == layer || layers[edge.To] == layer)
				.Select(edge => layers[edge.From] == layer ? edge : (edge.To, edge.From))
				.ToList();
			if (joins.Count == 0)
			{
				continue;
			}

			(int Apart, int Crossings) Cost(List<int> order)
			{
				for (int i = 0; i < order.Count; i++)
				{
					positions[order[i]] = i;
				}

				return (
					CountApart(order, joins, positions, nodeCount),
					CountCrossings(outgoing, positions, layers)
				);
			}

			// Every move taken leaves fewer joins apart, so this ends.
			(int Apart, int Crossings) cost = Cost(row);
			bool improved = true;
			while (improved)
			{
				improved = false;
				foreach ((int from, int to) in joins)
				{
					List<int> best = null;
					(int Apart, int Crossings) bestCost = cost;
					foreach ((int stay, int move) in new[] { (from, to), (to, from) })
					{
						List<int> candidate = MoveBeside(row, stay, move);
						(int Apart, int Crossings) candidateCost = Cost(candidate);
						if (
							candidateCost.Apart < cost.Apart
							&& (best == null || candidateCost.CompareTo(bestCost) < 0)
						)
						{
							best = candidate;
							bestCost = candidateCost;
						}
					}

					if (best != null)
					{
						row.Clear();
						row.AddRange(best);
						cost = bestCost;
						improved = true;
					}
				}
			}

			// Leave the positions of this row as it now stands.
			Cost(row);
		}
	}

	/// <summary>
	/// <paramref name="row"/> with <paramref name="move"/> taken out and put
	/// back right beside <paramref name="stay"/>, on the side it came from.
	/// </summary>
	private static List<int> MoveBeside(List<int> row, int stay, int move)
	{
		bool fromRight = row.IndexOf(move) > row.IndexOf(stay);
		List<int> moved = row.Where(node => node != move).ToList();
		moved.Insert(moved.IndexOf(stay) + (fromRight ? 1 : 0), move);
		return moved;
	}

	/// <summary>
	/// How many of <paramref name="joins"/> have a real node, not just
	/// placeholders, between their two ends.
	/// </summary>
	private static int CountApart(
		List<int> order,
		List<(int From, int To)> joins,
		int[] positions,
		int nodeCount
	)
	{
		return joins.Count(join =>
		{
			int left = Mathf.Min(positions[join.From], positions[join.To]);
			int right = Mathf.Max(positions[join.From], positions[join.To]);
			return order.Skip(left + 1).Take(right - left - 1).Any(node => node < nodeCount);
		});
	}

	/// <summary>
	/// How many pairs of <paramref name="edges"/>, each leaving the same row
	/// for a neighbouring one, cross each other on the way.
	/// </summary>
	private static int CountCrossings(List<(int From, int To)> edges, int[] positions, int[] layers)
	{
		int crossings = 0;
		for (int i = 0; i < edges.Count; i++)
		{
			for (int j = i + 1; j < edges.Count; j++)
			{
				if (
					layers[edges[i].To] == layers[edges[j].To]
					&& (positions[edges[i].From] - positions[edges[j].From])
						* (positions[edges[i].To] - positions[edges[j].To])
						< 0
				)
				{
					crossings++;
				}
			}
		}

		return crossings;
	}

	private static List<int>[] BuildNeighbours(int nodeCount, List<(int From, int To)> edges)
	{
		List<int>[] neighbours = new List<int>[nodeCount];
		for (int i = 0; i < nodeCount; i++)
		{
			neighbours[i] = [];
		}

		foreach ((int from, int to) in edges)
		{
			neighbours[from].Add(to);
			neighbours[to].Add(from);
		}

		return neighbours;
	}

	private static void SortRow(
		List<int> row,
		List<int>[] neighbours,
		int[] positions,
		int[] layers,
		int referenceLayer
	)
	{
		if (row.Count < 2 || referenceLayer < 0)
		{
			return;
		}

		var barycentres = new Dictionary<int, float>(row.Count);
		foreach (int node in row)
		{
			int count = 0;
			float sum = 0.0f;
			foreach (int neighbour in neighbours[node])
			{
				if (layers[neighbour] == referenceLayer)
				{
					sum += positions[neighbour];
					count += 1;
				}
			}

			barycentres[node] = count == 0 ? positions[node] : sum / count;
		}

		row.Sort(
			(left, right) =>
			{
				int comparison = barycentres[left].CompareTo(barycentres[right]);
				return comparison != 0 ? comparison : positions[left].CompareTo(positions[right]);
			}
		);
	}

	private static void UpdatePositions(List<List<int>> rows, int[] positions)
	{
		foreach (List<int> row in rows)
		{
			for (int i = 0; i < row.Count; i++)
			{
				positions[row[i]] = i;
			}
		}
	}

	/// <summary>
	/// Turns the columns from <see cref="UMLColumnAssignment"/> into a block,
	/// each node on its cell within its item, the columns and rows sized to
	/// their nodes (<see cref="UMLCellGrid"/>). Placeholders count towards the
	/// block's width, since the cells they keep free belong to it, but are not
	/// placed.
	/// </summary>
	private static Block PlaceRows(List<UMLNode> nodes, Vector2[] sizes, int[] columns, UMLLayerItems items)
	{
		int width = 0;
		for (int slot = 0; slot < columns.Length; slot++)
		{
			width = Mathf.Max(width, columns[slot] + items.WidthOf(slot));
		}

		Vector2I[] cells = Enumerable.Range(0, nodes.Count).Select(node => items.CellOf(node, columns)).ToArray();
		(Vector2[] positions, Vector2 size) = UMLCellGrid.Place(cells, sizes, new Vector2I(width, items.Height));
		var offsets = new Dictionary<UMLNode, Vector2>(nodes.Count);
		for (int node = 0; node < nodes.Count; node++)
		{
			offsets[nodes[node]] = positions[node];
		}

		return new Block(offsets, size);
	}
}
