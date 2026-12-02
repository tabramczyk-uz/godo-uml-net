# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

GodoUML is a Godot 4 / C# desktop app: a UML designer where a text DSL and a visual canvas edit the same diagram side by side. Godot engine 4.7.1 (mono), `Godot.NET.Sdk/4.7.1`, `net8.0`. `README.md` is the user-facing manual (DSL syntax, canvas controls, files, building, releases).

## Thesis scope

This repo is an engineer's thesis implementation — *"Implementacja hybrydowego edytora diagramów UML łączącego edycję wizualną z reprezentacją tekstową"*. The brief requires the visual and textual representations to be **equivalent**, every diagram editable either way; that is what the round trip below delivers, and no change should weaken it.

The brief's code deliverables now all exist:

- **PlantUML import and export** — `resources/plantuml/`, reachable from the File menu. The brief does not demand full coverage of PlantUML.
- **Tests** — an xUnit project in `tests/GodoUML.Tests` (see Commands).
- **Documentation** — `README.md` covers usage and building.

What remains of the brief is write-up work: a survey of existing UML tools, and the GUI and architecture design. Prefer supporting those (and keeping tests and docs in step with the code) over further feature polish.

## Design records and task list

- `CONTEXT.md` is the glossary. Use its terms in code, docs and commit messages, and add to it when a new domain term settles.
- `docs/adr/` records the decisions that are hard to reverse: one pipeline per diagram kind behind a shared shell (0001), and the layered layout driven by hierarchical relationships (0002). ADR-0002 has dated amendments (connected groups and radial association groups, straight lines kept clear by placement, cycle compounds, roots and satellites, node sizes), each added when a later task changed the decision.
- `docs/ideas.md` lists improvements that were weighed and deferred (e.g. network simplex layering, Brandes–Köpf coordinates). They are not tasks; one becomes work only when written into `docs/tasks.md`.
- `docs/tasks.md` is the agreed work queue, untracked and edited only in the main checkout. Its "How to work on a task" section governs branches, commits, merging and manual checks for agents working from it. `/next-task` claims and does one task in a worktree under `.claude/worktrees/`; `/task-done <id>` does the bookkeeping after the user merges it. Outside that workflow, changes stay uncommitted in the main checkout. **Nobody pushes.**
- `manual-checks.guml` and `manual-checks-sequence.guml` in the main checkout (untracked) are diagrams with every element kind, for working through tasks' manual checks in the running app.

## Commands

```bash
dotnet build                       # compiles to .godot/mono/temp/bin/Debug/GodoUML.dll
dotnet test tests/GodoUML.Tests    # xUnit; runs without Godot
```

The test project references `GodoUML.csproj` directly and exercises the plain-C# parts of both diagram kinds — models, diagram header, parsers, code writers, generators, clipboard, document/file format, auto-layout and node sizes, geometry, relationship lines, sequence layout, both selections, PlantUML import/export and round trips. Anything that is a Godot `Node` (the code editor, canvases, containers, `Main`), and the controllers that drive them, is not covered; verifying those means running the app. `tests/.gdignore` keeps Godot from importing the test folder.

Test names follow Roy Osherove's `UnitOfWork_StateUnderTest_ExpectedBehavior`:

- **Unit of work:** the public member the test calls, without its class (`ApplyToUnpositioned`, `Press`, `Parse`). A test about a chain of calls takes a joined use-case name (`ExportThenImport`, `GenerateThenParse`). When no single unit owns the requirement, name the use case that sets it.
- **State under test:** a noun phrase or state (`SubclassWithoutPosition`, `ShiftHeld`, `EmptyCode`). Leave it out when there is no meaningful condition (`Unit_ExpectedBehavior`); never pad it with `Always` or `AnyInput`.
- **Expected behavior:** a present-tense statement, starting with a verb when the unit acts (`ReturnsFalse`, `PlacesSuperclassAbove`) or with `Is`/`Has` for a state (`IsEmptyDiagram`).
- Each part is PascalCase with no articles (`a`, `an`, `the`), and acronyms are spelled as in the code (`PlantUML`, `UML`).
- A `[Theory]` follows the same scheme; its state names the whole set of inputs its rows cover (`FromEndings_EveryRelationshipType_RoundTrips`). No `DisplayName`.
- One test class per file, named `<UnitUnderTest>Tests` like its file.

Running the app requires the Godot editor binary (there is no `godot` on PATH). On this machine:

```bash
GODOT="/c/Users/Nikodem/Desktop/Godot/Godot_v4.7.1-stable_mono_win64/Godot_v4.7.1-stable_mono_win64.exe"
"$GODOT" --path .                  # open the editor
"$GODOT" --path . scenes/Main.tscn # run the app directly
```

## The DSL

The class diagram language is defined by the parser (`resources/dsl/UMLParser.cs`) and every regex/keyword table (`resources/dsl/UMLSyntax.cs`), line by line:

```
abstract Shape             // level 0: <type> <Name>
	position: [10, 20]     // level 1: property (`position` is the only one)
	# name: String         // level 1: attribute
	+ area(): Decimal      // level 1: method
enum Palette
	RED                    // bare name: enum literal (an attribute)
Circle "1" o-- "0..*" Shape : groups   // level 0: relationship
```

- Node types: `node`, `class`, `abstract`, `interface`, `enum`, `usecase`, `actor`. Only classifiers (`class`/`abstract`/`interface`/`enum`, see `UMLNodeType.IsClassifier`) may have members.
- Indentation is **tabs only**. `UMLSyntax.GetIndentation` counts leading tabs, and that count doubles as the offset of the line's content.
- Identifiers are `[a-zA-Z_][a-zA-Z0-9_]*`. Visibility symbols are `+ - # ~` (`UMLNotation`).
- A body line with parentheses is a method; otherwise `name: Type` is ambiguous with a property, and `UMLParser.IsAttributeLine` settles it (visibility symbol or bare name → attribute; a property keyword wins).
- Relationship operators are head decoration + body (`-`/`--` solid, `.`/`..` dashed) + tail decoration, decorations being `<|`/`|>` (triangle), `<`/`>` (arrow), `o` (hollow diamond), `*` (filled diamond). `UMLSyntax.TryGetRelationship` maps them to a `UMLRelationshipType` (association, dependency, aggregation, composition, generalization, realization) plus a `UMLRelationshipDirection`; `GetOperator` is its inverse. Optional quoted multiplicities sit beside each end and `: label` follows.
- `//` runs to end of line. Comments are stripped before parsing and preserved across rewrites.
- Parsing stops at the **first** error and returns `UMLParseResult.Failure(message, lineNumber)`. Duplicate node names, duplicate properties on one node, members on a non-classifier, and relationships naming an undeclared node are all errors.

**Diagram header.** The first line that isn't blank or only a comment may be `diagram class` or `diagram sequence` (`UMLDiagramHeader`, one keyword per `UMLDiagramKind`). No header means a class diagram, so the language above is unchanged; an unknown kind is an error on that line. Each kind's parser gets the code with the header line blanked (`RemoveFrom`), so line numbers stay the editor's.

**Sequence diagrams** (`resources/sequence/`: `SequenceParser`, `SequenceSyntax`) have their own grammar, sharing only the lexical rules above (comments, tabs, identifiers):

```
diagram sequence
actor User                 // participant declarations: `participant` or `actor`
participant Shop
User -> Shop : order       // synchronous; `->>` asynchronous; `-->` reply
Shop --> User : receipt    // `: label` optional; `Shop -> Shop` is a self-message
```

- An indented line is an error. A participant must be declared before a message uses it; message order is source order, and the order of the lines is the whole layout (no `position:`).
- Activations are derived from the messages (`SequenceActivations`), never written: a synchronous call opens one on the receiver, the next reply from it to the caller closes it, they nest, an unanswered call runs to the end, and a reply with no open call changes nothing. None of these is an error.

## Architecture: the code ⇄ visual round trip

Each diagram kind has its own pipeline (model, parser, code writer, generator, canvas) behind one shared shell (ADR-0001). The pieces, and who may talk to whom:

- **Shell** (`scenes/Main.cs`): the menus, files, the unsaved-changes flow, the title and dialogs. It knows the diagram kinds only to pick a controller; it never parses a diagram or writes code for one.
- **Code editor** (`scenes/code_editor/CodeEditor.cs`): a plain text editor shared by every kind — `Code`, the debounce, undo/redo, `ShowError`/`DismissError`, and one `ApplyEdit(newText)`. It knows nothing of diagrams.
- **Controllers** (`scenes/ClassDiagramController.cs`, `scenes/SequenceDiagramController.cs`): plain C# classes implementing `IDiagramController`, one per kind. Each parses the code, shows the result on its canvas, and turns every canvas event into a code edit through its kind's writer. A refused edit (e.g. a rename to a taken name) is raised as `ErrorReported` for the shell to show.
- **Canvases** (`ClassDiagramCanvas` in `scenes/visual_editor/`, `SequenceDiagramCanvas` in `scenes/sequence_editor/`): both sit in `Main.tscn`, one visible at a time. They raise plain C# `event Action<...>`s that only their controller subscribes to, and never reference the code editor, the shell or each other.

**The source text is the single source of truth.** No canvas mutates the model in place; a canvas edit is only real once its controller has written it into the code and the code has been re-parsed. Consequences worth knowing:

- Every re-parse builds new model objects and redraws the canvas from them (the class canvas rebuilds **all** its node containers), so canvas state that must survive an edit is keyed by what identifies an element in the text, never by object or container reference: class nodes by **name** (`NodeSelection`), a sequence participant by name and a message by sender, kind, receiver, label and which of its identical twins it is (`SequenceSelection`).
- Multi-element edits go through writer methods that change everything at once (`SetNodePositions`, `RemoveNodes`, `RemoveNodePositions`; `RemoveParticipant` takes the participant's messages with it), so the code is rewritten and parsed once and the edit is one undo step.
- Undo/redo on a canvas just calls `CodeEditor.Undo/Redo`: each canvas edit is an assignment to `TextEdit.Text`, which Godot 4 records in the editor's undo history.

**Text → diagram.** `CodeEditor` debounces `TextEdit.TextChanged` through a 0.3s one-shot `%UpdateTimer`, then raises `CodeChanged`. `Main.OnCodeChanged` reads the diagram header (`UMLDiagramHeader.Read`). On a header error it marks the line and calls the showing controller's `ShowInvalid`. Otherwise it takes the controller for that kind from `diagramControllers`, switches canvases if the kind changed (`SetActive`, which also sets a hidden canvas's `ProcessMode` to `Disabled` so it sees no input, then frames the canvas that appeared), and calls `ShowCode` with the code's header blanked out (`RemoveFrom`), so line numbers still match the editor's. The controller parses, shows or dismisses the inline error, and calls its canvas's `RenderDiagram` — passing `null` on a parse failure, which grays the canvas out and disables its input and edit menus while leaving the last good render on screen. Only the class controller has a layout step (`UMLAutoLayout.ApplyToUnpositioned`); a sequence diagram's layout is the order of its lines (`SequenceLayout`). Editing the header switches the canvas on the next parse, and nothing converts the content to the new kind.

**Diagram → text.** The class canvas raises `NodesMoved`, `NodeNameChanged`, `NodeAdded`, `RelationshipAdded`, `RelationshipRemoved`, `NodesRemoved`, `NodePositionsReset`, `NodesPasted`; the sequence canvas raises `ParticipantAdded`, `ParticipantNameChanged`, `ParticipantRemoved`, `ParticipantMoved`, `MessageAdded`, `MessageRemoved`, `MessageMoved`; both raise `UndoRequested`/`RedoRequested`. The controller validates where needed (`UMLDiagram.DescribeRenameProblem`, `SequenceDiagram.DescribeRenameProblem`), calls the matching writer method on `CodeEditor.Code`, and passes the result to `CodeEditor.ApplyEdit`, which re-submits it immediately.

**Code writers edit text surgically, never regenerate it.** `UMLCodeWriter` locates the declaration, property or relationship line (first trying the `SourceLine` the parser recorded, then searching by name), splices in the new substring, and leaves comments, blank lines, indentation and spacing alone. New nodes, relationships and pasted blocks are appended at the end so they are always declared before use. `SequenceCodeWriter` follows the same rule: it inserts, removes or moves whole lines (a new participant goes below the last declaration, a new message at the index it was dropped at). Both work on the whole editor text, header included. Any new canvas-edit feature needs a matching writer method that upholds the same minimal-diff rule. The generators (`UMLCodeGenerator`, `SequenceCodeGenerator`) are the opposite — they write a whole diagram from scratch — and are used only where there is no existing text: PlantUML import and the clipboard. A new diagram's starting text comes from `UMLDiagramHeader.NewDiagramCode`.

### Auto-layout

`UMLNode.Position` is `Vector2?`; `null` means the source has no `position:` line. `UMLAutoLayout.ApplyToUnpositioned` places those nodes and sets `IsAutoPositioned`; these positions never reach the source. The layout is worked out for **every** node, pinned or not, and the pinned ones just don't take their cells, so pinning or resetting one node never moves the others. ADR-0002 and its amendments give the reasons; `CONTEXT.md` defines the group terms. The layout depends only on the source: every tuning value is a constant in `UMLAutoLayout`, never a setting or the window size, and nothing is remembered between parses. `UMLAutoLayout.Layout` runs, in `resources/layout/`:

1. **Connected groups.** The nodes are split into connected groups (joined by relationships of any type) and unconnected nodes.
2. **Hierarchical group** (has a generalization, realization, aggregation or composition; `UMLRelationshipType.IsHierarchical`): a layered, Sugiyama-style layout. Only hierarchical relationships decide rows, parent above child (`Orient`). Cycles of them become one cycle compound laid out as a ring (`UMLCycleCompounds`). Longest-path layering, then roots move down to just above their highest child (`MoveRootsDown`) and satellite nodes hang one row below what they join (`HangSatellites`). Every relationship that skips rows gets a placeholder in each row it skips, associations included; rows are ordered by barycentre with joined same-row nodes kept together. `UMLColumnAssignment` then gives every item a whole grid column so straight lines run through the cells placeholders keep free, and `UMLLineClearance` reorders rows where a line still runs through a node. Rows are never wrapped. `UMLLayerItems` is the row/item bookkeeping.
3. **Association group** (associations and dependencies only): a radial tree around its most connected node (`UMLRadialLayout`).
4. **Packing.** Groups are packed on shelves, in declaration order, towards `TargetAspectRatio` (4:3); unconnected nodes go in a grid below everything, at least `MinimumGridColumns` wide.
5. **Sizes.** Every node's size is estimated from its text (`UMLNodeSize`, monospaced font, padding measured from the running app — re-measure if a container scene, the theme or the font changes), never read from the canvas. Layered columns and rows, and the unconnected grid, take the size of their largest node (`UMLCellGrid`, at least a 240×170 cell); an association group is spaced for its largest node.

Lines are always straight: the layout keeps them clear by where it puts nodes, not by routing them. Some diagrams have no arrangement that clears every line; ADR-0002 lists the known gaps. Deferred alternatives (network simplex layering, Brandes–Köpf coordinates) are in `docs/ideas.md`.

On the class canvas, auto-positioned nodes are pushed out of the way of other nodes (`UMLAutoLayout.Separate`, called from `ClassDiagramCanvas.PushAutoPositioned` on every render and during drags). Every push starts from the position this parse's layout gave the node, so where a node is shown depends only on the source and on where the other nodes are now; dragging a node away lets the others fall back. Callers whose positions are written into the source, where no canvas push follows (PlantUML import, paste), call `SeparateFromPositioned` instead. Dropping a dragged node writes its `position:`, pinning it; Reset Position deletes the line, un-pinning it.

### Canvas camera

Both canvases pan and zoom through a `CanvasCamera` (`scenes/visual_editor/CanvasCamera.cs`), the `%World` node of each canvas scene. Everything in diagram coordinates hangs from it: pan moves it, zoom scales it through the discrete `ZoomLevels` (index 8 = 100%) around a pivot, `Frame` fits a diagram's bounds in the view at no more than 100%, and `HandleNavigationInput` handles the wheel, Ctrl+wheel and middle- or Alt-drag panning for whichever canvas calls it. Each canvas's `_Draw` applies the camera's transform with `DrawSetTransform`, so lines, frames and sequence shapes are drawn in diagram coordinates.

The geometry and state that don't need the engine live in plain classes beside the canvases, so the tests reach them: `RelationshipLines` (where a class relationship line runs between its nodes' outlines, which line a point picks, where its label and multiplicities go), `NodeSelection`, `SequenceLayout` (where every head, lifeline, message, label and activation bar sits, and what a point picks) and `SequenceSelection`. The math they share is in `UMLGeometry`.

### Class canvas

`ClassDiagramCanvas.cs` draws each node as a `UMLNodeContainer` child of the camera, built by `UMLNodeContainerFactory`, and draws the relationship lines itself. Its main parts:

- **Modes:** `CanvasMode` — `Normal`, `Connecting` (click source then target; a preview line follows the mouse), `DeletingConnection` (hover highlights the nearest line within `LinePickDistance` screen pixels). Picking modes disable container input and are handled in `HandleModeInput`; Esc or right-click cancels. Drawing and picking share `RelationshipLines.TryGetEdges`.
- **Selection:** click, Shift+click, box select on empty canvas; dragging a selected node moves the whole selection (`GetSelectionGroup`). The right-click node menu is built per click (`OpenNodeMenu`) and acts on the selection.
- **Keys:** Delete, Ctrl+A, Ctrl+C/V, Ctrl+Z/Y act only while the canvas has focus, so they don't steal from the code editor or the rename popup.
- **Clipboard:** `UMLClipboard` copies selected nodes plus the relationships among them as DSL text; paste parses it, renames clashes (`Order2` → `Order3`), lays out any unpositioned nodes, offsets by whole `NewNodeOffset` steps until clear, and appends it via `UMLCodeWriter.AppendBlock`.

### Sequence canvas

`SequenceDiagramCanvas.cs` has no child per element: it draws the whole diagram in `_Draw` (shapes in `SequenceDiagramDrawing`) where `SequenceLayout` puts it. Participants stand left to right in declaration order, spaced so each message label fits between its lifelines; messages run top to bottom in source order; activation bars are derived by the parser (`SequenceActivations`), never written. There are no `position:` lines.

- **Edits:** Add → Participant/Actor; Message → a kind, then click the sender's lifeline and the receiver's at a height, which inserts the message at that point; drag a head sideways past a neighbour to reorder participants, or a message up or down to reorder messages; double-click a head to rename it (the shared `EditPopup`); Delete or the right-click menu deletes the selection.
- **Selection** is a single participant or message: no multi-select, box select or clipboard.
- **Keys** are scoped to the canvas's focus, as on the class canvas.

### Files and PlantUML (`Main.cs`)

- A `.guml` file is the editor text verbatim (`UMLFileFormat`; line endings normalized to `\n` on open). `UMLDocument` tracks the path and the last-saved text; "modified" means the text differs from it.
- File → New is a submenu with one item per `UMLDiagramKind` (Ctrl+N is a class diagram). New, Open and Import all go through `ReplaceDiagram`/`LoadCode`, which loads the text and frames the canvas once the next parse has picked it.
- `ConfirmDiscardingChanges(reason, action)` gates New/Open/Import/window close behind a Save / Don't Save / Cancel dialog, with `pendingAction` and `afterSaveAs` carrying what to do afterwards. Closing is intercepted via `AutoAcceptQuit = false` and `NotificationWMCloseRequest`.
- `PlantUMLDiagrams` (`resources/plantuml/`) is the only place that picks a PlantUML module by diagram kind; `Main` just calls it.
- **Export** (`PlantUMLDiagrams.Export`) reads the header, re-parses the current code with that kind's parser (refusing on an error, shown as "Cannot Export") and runs `PlantUMLExporter` or `PlantUMLSequenceExporter`. The class exporter emits positions as `'@position Name [x, y]` comments so a re-import keeps the layout. The diagram header is never exported.
- **Import** (`PlantUMLDiagrams.Import`) tries `PlantUMLSequenceImporter` first; if its result `IsSequenceDiagram`, that wins and `SequenceCodeGenerator` writes the code, otherwise `PlantUMLImporter` reads it as a class diagram and `UMLCodeGenerator` writes it. The importers are independent front ends with their own grammars (`PlantUMLSyntax`, `PlantUMLSequenceSyntax`). They never fail outright: unsupported lines become warnings, which the dialog lists before an "Import Anyway". The result opens as a new Untitled diagram. `UMLSyntax`'s and `SequenceSyntax`'s tables describe the in-app languages only and should not be stretched to cover PlantUML.

## Extending the model

Adding a **diagram kind** (ADR-0001: a pipeline of its own, never a widened class or sequence model) touches:

- `UMLDiagramKind` and its keyword in `UMLDiagramHeader` (`KindKeywords`). File → New gets an item from the enum automatically; check `UMLDiagramHeader.NewDiagramCode` gives the right starting text.
- A new folder under `resources/` (as `resources/sequence/`), engine-free: the model, a `…Syntax` with its regexes, a parser returning a parse result with an error line, a code writer that follows the minimal-diff rule, and a generator. Tests for each.
- A canvas scene and script under `scenes/` that reuses `CanvasCamera` as its `%World`, raises one event per edit, takes `null` in `RenderDiagram` to gray out, and keeps its engine-free geometry in a plain class.
- A controller implementing `IDiagramController`, added to `Main.diagramControllers`, and the canvas added to `Main.tscn`.
- One branch each in `PlantUMLDiagrams.Export` and `Import`, with that kind's own PlantUML importer, exporter and syntax.
- A glossary entry in `CONTEXT.md` and a README section.

Adding a **node type** touches: the `UMLNodeType` enum (and `IsClassifier` if it has members), `NodeTypeKeywords` in `UMLSyntax`, a `UMLNode` subclass and its case in `UMLNode.Create` (a plain `node` uses `UMLNode` itself, every classifier `UMLClass`), a container scene + script under `scenes/visual_editor/container/` and its case in `UMLNodeContainerFactory` (the model never loads a scene), its size estimate in `UMLNodeSize` (measured from the running app), and the PlantUML importer/exporter (`PlantUMLSyntax`). Stereotype text lives in `UMLNotation.GetStereotype`. The Add menu is filled from the enum automatically.

Adding a **node property** touches: `UMLNodeProperty` + `NodePropertyKeywords`, a case in `UMLParser.ParseProperty`, a writer method in `UMLCodeWriter`, and `UMLCodeGenerator`.

Adding a **relationship type** touches: `UMLRelationshipType` and its extensions (`GetEnding`, `IsDashed`, `IsHierarchical`, which decides whether the layout puts one end above the other, and `FromEndings`, which both the DSL and PlantUML use to read arrows), the operator symbols in `UMLSyntax` (`TryGetRelationship`/`GetOperator` must stay inverses), `DrawEnding` and `GetEndingLength` in `RelationshipLines`, and the PlantUML modules. The Connect menus are filled from the enum automatically.

Add tests for anything in the plain-C# layer.

## Godot conventions used here

- Scripts fetch children by unique-name path in `_Ready`: `GetNode<T>("%Name")`, backed by `unique_name_in_owner = true` in the `.tscn`. Renaming a node in a scene silently breaks the C# lookup at runtime. When loading `.tscn` files, prioritize UIDs over file paths — UIDs are stable across refactors and renames, while file paths can break silently.
- Communication between scripts uses C# `event Action<...>` rather than Godot `[Signal]`s. All `Node`/`Resource` subclasses must be `partial` for the Godot source generators.
- Keep the model, DSL, layout and PlantUML code (`resources/`) free of engine calls beyond Godot value types like `Vector2`/`Rect2`, so the tests can run it without Godot (`UMLGeometry` exists for this reason).
- Regexes use `[GeneratedRegex]` on `static partial` methods in `UMLSyntax` (or `PlantUMLImporter`/`PlantUMLSyntax` for PlantUML) — add new patterns there rather than inline.
- Input action names (`Drag`, `AltDrag`, `ZoomMode`, `ZoomIn`/`Out`, `Scroll*`, `Submit`, `Cancel`, `Delete`) are defined in `project.godot`; the canvas also uses Godot's built-in `ui_undo`, `ui_redo`, `ui_copy`, `ui_paste`, `ui_text_select_all`.
- Indentation is tabs (CSharpier, `.csharpierrc.yaml`), except `UMLAttribute.cs`, which still uses spaces — match the file you are editing.

## Migration state

The repo was migrated from Godot 3.6 to 4.x and still carries leftovers; do not assume something is intentional just because it is committed:

- All scenes are `format=3`, but `resources/font/*.tres` are still `format=2` (Godot 3).
- `project.godot` keeps Godot 3 sections that 4.x ignores: `[mono]` (duplicating `[dotnet]`), `quality/driver/driver_name="GLES2"`, `vram_compression/import_etc`, `physics/common/enable_pause_aware_picking`.
- `GodoUML.csproj.old` is the retained Godot 3 project file; `.vscode/settings.json` still points at the 3.6.2 editor; `.import/` and `.mono/` are stale Godot 3 artifacts (gitignored).
