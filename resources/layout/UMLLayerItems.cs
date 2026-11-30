using System.Linq;
using Godot;

/// <summary>
/// What the layered layout puts in its rows: items, each a block of whole
/// cells holding one or more nodes, each on a cell of its own inside the
/// block. Most items are a single node of one cell.
///
/// The rows are ordered and given columns item by item, and this maps the
/// result back to the nodes: a node's cell is its item's column and row top
/// plus the node's offset inside the item. A row is as tall as its tallest
/// item, so the next row starts below it.
/// </summary>
public sealed class UMLLayerItems
{
	private readonly int[] itemOf;
	private readonly Vector2I[] offsets;
	private readonly Vector2I[] sizes;
	private int[] layers = [];
	private int[] rowTops = [];

	/// <param name="itemOf">The item of every node.</param>
	/// <param name="sizes">How many cells across and down every item covers.</param>
	public UMLLayerItems(int[] itemOf, Vector2I[] sizes)
	{
		this.itemOf = itemOf;
		this.sizes = sizes;
		offsets = new Vector2I[itemOf.Length];
	}

	/// <summary>Every node an item of its own, one cell in size.</summary>
	public static UMLLayerItems Single(int nodeCount)
	{
		return new UMLLayerItems(
			Enumerable.Range(0, nodeCount).ToArray(),
			Enumerable.Repeat(Vector2I.One, nodeCount).ToArray()
		);
	}

	public int ItemCount => sizes.Length;

	public int NodeCount => itemOf.Length;

	/// <summary>How many cell rows all the rows together cover.</summary>
	public int Height { get; private set; }

	public int ItemOf(int node) => itemOf[node];

	/// <summary>The cell of <paramref name="node"/> inside its item, (0, 0) being the top-left.</summary>
	public Vector2I OffsetOf(int node) => offsets[node];

	public void SetOffset(int node, Vector2I offset) => offsets[node] = offset;

	public Vector2I SizeOf(int item) => sizes[item];

	/// <summary>
	/// How many columns <paramref name="slot"/> takes in its row: an item's
	/// width, or one for a placeholder, numbered on from the items.
	/// </summary>
	public int WidthOf(int slot) => slot < sizes.Length ? sizes[slot].X : 1;

	/// <summary>
	/// Records the row of every item and works out where each row starts: a
	/// row is as tall as its tallest item.
	/// </summary>
	public void SetLayers(int[] itemLayers)
	{
		layers = itemLayers;
		int rowCount = itemLayers.Length == 0 ? 0 : itemLayers.Max() + 1;
		int[] heights = new int[rowCount];
		for (int item = 0; item < itemLayers.Length; item++)
		{
			heights[itemLayers[item]] = Mathf.Max(heights[itemLayers[item]], sizes[item].Y);
		}

		rowTops = new int[rowCount];
		Height = 0;
		for (int row = 0; row < rowCount; row++)
		{
			rowTops[row] = Height;
			Height += Mathf.Max(1, heights[row]);
		}
	}

	public int LayerOf(int node) => layers[itemOf[node]];

	/// <summary>The cell row that row <paramref name="layer"/> starts at.</summary>
	public int RowTop(int layer) => rowTops[layer];

	/// <summary>
	/// The cell of <paramref name="node"/> once the items have
	/// <paramref name="columns"/>.
	/// </summary>
	public Vector2I CellOf(int node, int[] columns)
	{
		return new Vector2I(columns[itemOf[node]], rowTops[LayerOf(node)]) + offsets[node];
	}
}
