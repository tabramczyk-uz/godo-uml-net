# Layered layout, with layers decided only by hierarchical relationships

Class diagrams are auto-laid out with the layered (Sugiyama) method. Force-directed, orthogonal and tree layouts were considered and rejected. Force-directed ignores the UML convention of putting the parent above the child, and small edits can reshuffle it. Orthogonal layout is too large to implement for this project. Tree layouts cannot handle cycles at all. The layered method is what Graphviz `dot`, yEd, ELK Layered and PlantUML use for class diagrams, and its standard first step removes cycles. So supporting cyclic dependencies does not argue against it. Only hierarchical relationships (generalization, realization, aggregation, composition) decide which layer a node goes in. Associations and dependencies only pull connected nodes together within a layer. In real designs they often form cycles, and letting them decide the layers is what made cycle removal fire on ordinary diagrams.

## Consequences

- The layout must be deterministic: it depends only on the source. Any tuning is a constant in the code, never a user setting or the window size.
- Rows wrap and separate clusters are packed towards a fixed target aspect ratio (4:3). The vertical order of hierarchical relationships is never broken to meet the ratio.
- Cycle removal (reversing DFS back edges) stays, but now only matters for unusual input such as aggregation loops or invalid inheritance cycles.

## Amendment (2026-11-25): connected groups, radial association groups, packing

Putting every node that has no hierarchical relationship in the top row made diagrams of many unrelated or only associated classes one very wide row. Wrapping long rows onto further rows was rejected: the lines from a parent to a wrapped row would run through the row above it.

Instead the diagram is split into connected groups (see `CONTEXT.md`), each laid out on its own:

- A hierarchical group keeps the layered layout above, with rows never wrapped. Nodes attached to it only by associations belong to it and sit in its rows.
- An association group has no "above", so in it, and only in it, associations and dependencies decide placement: a radial tree around the node with the most relationships. Its direct neighbours sit on one ring, an arc below it while there are fewer than eight; further levels sit on larger rings, each inside its ancestor's wedge. Lines along the tree cannot cross by construction. Breadth-first levels have no cycles, so cycle removal never fires on these groups.
- Unconnected nodes go in a grid below everything else.

The groups are packed on shelves towards the 4:3 target. Every rule is a constant in the code, so the layout still depends only on the source.

## Amendment (2026-11-28): straight lines kept clear by placement

Lines between nodes are drawn straight, and in a hierarchical group they used to run through other nodes: associations between rows that aren't next to each other, lines along a row past the nodes between their ends, and lines skipping rows past their placeholders. Bend points computed by the layout, and a router that steers lines around whatever is in their way, were considered and deferred: both turn every line into a polyline, which changes how the canvas draws and picks lines, and the router would run on every drag. Instead the layout places the nodes so that straight lines stay clear:

- Every line that skips rows gets a placeholder in each row it skips, associations and dependencies included. They still never decide which row a node is in.
- Rows are no longer centred. Each node gets a whole grid column, placeholders first, at the column where their line crosses their row, so the line runs through the cell the placeholder keeps free.
- Nodes of one row joined by a relationship are put next to each other where possible.
- Where a line still runs through a node, the rows are reordered around it, keeping only moves that leave fewer such lines, within a fixed budget of work.

Some diagrams have no arrangement that clears every straight line, such as three nodes of one row each joined to both others, or a wide fan of subclasses whose outer lines cut the corners of their neighbours. Lines to pinned nodes, lines that close a cycle in an association group, and lines lying on top of each other are not handled either.

## Amendment (2026-11-30): cycles become compounds

Reversing DFS back edges stacked a cycle one node per row, with the line that closed it running back up past the nodes between. A cycle has no "above" for any of its nodes, so instead each strongly connected component of hierarchical relationships is collapsed into one item of the layering, a cycle compound (see `CONTEXT.md`), and cycle removal is gone:

- The compound's nodes go round the border of the smallest block of whole cells that holds them, in the order of the cycle, so every relationship of a plain cycle joins two neighbouring cells. Keeping whole cells lets the column assignment and line clearance work as before; an item is now just wider and taller than one cell.
- The ring is turned so that nodes with lines to rows above sit on its top and nodes with lines to rows below on its bottom. The compound's row grows to the compound's height; the other nodes in it are top-aligned.

Cycles only come from unusual input, so some gaps are accepted. Lines between nodes of a compound that aren't next to each other on the ring cut across it and may run through a node. A node with lines both up and down has one of them run past the compound. In rings of 3×3 cells or more, the outside lines of the nodes on the left and right sides run past the corner nodes. Nodes beside a tall compound leave empty space under them. A very large cycle makes a large ring.

## Amendment (2026-11-30): roots move down, satellites hang below what they join

Rows are counted down from the top, so every node without a parent stood in the top row however far down its children were, and since only hierarchical relationships give rows, every node joined to a hierarchical group only by associations and dependencies stood there too. On `manual-checks.guml` with its positions removed, 9 of 14 nodes shared the top row, and the lines from them crossed the whole diagram.

- After the layering, a node (or cycle compound) with no hierarchical parent but some hierarchical children moves down to one row above the highest of them.
- A satellite node (see `CONTEXT.md`), a node of a hierarchical group with no hierarchical relationship of its own, goes one row below the node it is first reached from by a breadth-first walk along associations and dependencies, started from all the other nodes in declaration order. So an association decides the row of a satellite, and only of a satellite: it never moves a node that has a hierarchical relationship. Chains of satellites run down a row per node; the walk breaks rings of them.

Network simplex layering (as in Graphviz `dot`) was considered and deferred (see `docs/ideas.md`). It would also move a node that has a parent down to just above its children: with `A → X`, `X → C1`, `X → C2`, `A → B → D → C1`, `D → C2`, it puts X in row 2 instead of row 1. Such cases are rare in class diagrams, and it costs about ten times the code.

## Amendment (2026-11-30): columns and rows sized to the nodes

The layout took every node to be 160×100 on a grid of 240×170 cells, but a class is as wide as its longest member: in `manual-checks.guml` Product and Book are 347 px wide, Warehouse 337. Such nodes overlapped their neighbours, the canvas pushed them out of line, and lines were checked against boxes smaller than the ones drawn.

- A node's size is estimated from the text it shows: its name, stereotype and members, set in a monospaced font, with padding measured from the running app and rounded up. It is never read from the canvas, so the layout still depends only on the source. For the layout a node is at least 160×100.
- In a layered group the column assignment still works in whole columns. Only then does each column take the width of its widest node plus 80 px, and each row the height of its tallest node plus 70 px, never less than a cell. Nodes are centred across their column and top-aligned in their row, so nodes stacked in a column share a centre line whatever their widths, and a diagram of nodes no bigger than 160×100 keeps its rows and columns as before. Line clearance measures lines against each node's estimated box. The unconnected grid sizes its columns and rows the same way.
- An association group is spaced for its largest node, as if every cell were that big; past the point where two such nodes a cell apart diagonally could overlap, the cell grows evenly. Groups are packed in pixels, one empty cell apart as before.

Brandes–Köpf coordinate assignment was considered and deferred (see `docs/ideas.md`). It gives every node its own x-coordinate, compacted by the real widths, and comes out about 20% narrower on `manual-checks.guml`, but it would replace the column assignment of the 2026-11-28 amendment and turn the rows ragged.
