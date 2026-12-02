# GodoUML.NET
Godot-powered UML designer that combines diagram-as-code with visual editing.

## Installing a release

Pre-built versions are published on the [Releases page](https://github.com/tabramczyk-uz/godo-uml-net/releases).

1. Open the latest release and, under **Assets**, download the `.zip` archive.
2. Extract the whole archive to a folder of your choice (for example `C:\Programs\GodoUML`).
3. Run `GodoUML.exe` from that folder.

The executable is not code-signed, so on first launch Windows SmartScreen may show "Windows protected your PC". Click **More info → Run anyway**.

To update, delete the old folder and extract the new release in its place. To uninstall, delete the folder.

## Using GodoUML

The window is split in two: a **code editor** on the left and a **diagram canvas** on the right. Both show the same diagram — edit either one and the other follows.

GodoUML edits two kinds of diagram: **class diagrams** and **sequence diagrams**. A file holds one diagram of one kind. The kind is named on the first line of the text, `diagram class` or `diagram sequence`. Without that line the diagram is a class diagram, so it is only needed for sequence diagrams. Comments and blank lines may come before it. If you change it, the matching canvas appears. The existing text is not converted, so lines that do not fit the new kind are reported as errors.

### Writing a class diagram as text

Each element is declared on its own line, with its contents indented by **one tab** underneath. Relationships go on their own lines:

```
abstract Shape
	# name: String
	+ area(): Decimal

class Circle
	position: [40, 210]
	- radius: Decimal
	+ area(): Decimal

interface Drawable
	+ draw(canvas: Canvas, layer: Integer): void

enum Palette
	RED
	GREEN

actor Designer

usecase Render

Circle --|> Shape
Circle ..|> Drawable
Shape "1" o-- "0..*" Circle : groups
Designer --> Render : starts
```

<img width="865" height="788" alt="obraz" src="https://github.com/user-attachments/assets/c043689f-1769-46fc-9ea1-629ad1d108c0" />

- **Element types:** `class`, `abstract`, `interface`, `enum`, `node`, `usecase`, `actor`.
- **Members:** attributes `name: Type` and methods `name(arg: Type): ReturnType`, prefixed with a visibility: `+` public, `-` private, `#` protected, `~` package. Enum values are written as bare names.
- **Relationships:** `-->` association, `--|>` generalization, `..|>` realization, `..>` dependency, `o--` aggregation, `*--` composition, `--` plain link. Multiplicities go in quotes next to each end, and a label after `:`.
- **`position: [x, y]`** pins an element on the canvas. Elements without one are placed automatically (see [Automatic layout](#automatic-layout)).
- `//` starts a comment that runs to the end of the line.

If the text contains an error, the faulty line is reported in the editor and the canvas is greyed out until it is fixed.

### Editing a class diagram on the canvas

| Action | How |
| --- | --- |
| Add an element | **Add** menu above the canvas |
| Connect two elements | **Connect** menu → pick a relationship type, then click the two elements; or right-click an element → **Connect from Here** |
| Remove a connection | **Connect → Delete Connection**, then click the line |
| Move an element | Drag it with the left mouse button |
| Select several elements | Drag a box over empty canvas; hold `Shift` to add to the selection |
| Rename | Double-click the name, or right-click → **Rename…** |
| Reset position, delete | Right-click an element |
| Delete the selection | `Delete` |
| Select all | `Ctrl+A` |
| Copy / paste | `Ctrl+C` / `Ctrl+V` |
| Undo / redo | `Ctrl+Z` / `Ctrl+Y` |
| Cancel the current action | `Esc` |
| Pan the view | Drag with the middle mouse button, or hold `Alt` and drag; the mouse wheel scrolls |
| Zoom | `Ctrl` + mouse wheel, or the **View** menu (which also has **Frame Diagram**) |

Every change made on the canvas is written back into the text, keeping the comments and formatting you typed.

### Automatic layout

Class diagram elements without a `position:` line are placed by the app each time the text changes. These positions are not written into the text. The placement depends only on the text, so the same text always produces the same picture, including after the file is reopened.

- **Pinning:** dropping a dragged element writes its `position:` line, and **Reset Position** removes it again. Pinning or unpinning one element never moves the others. While you drag, unpinned elements in the way move aside, and return when you drag away.
- **Groups:** elements joined by relationships form a group, and each group is laid out on its own. The groups are then packed side by side, aiming for a roughly 4:3 picture. Elements with no relationships go in a grid below everything else.
- **Hierarchies:** in a group with a generalization, realization, aggregation or composition, the elements stand in rows, with the parent or whole above the child or part. An element with no parent sits one row above its highest child. Associations and dependencies never decide the row of an element that is in such a relationship. An element joined to the group only by associations or dependencies hangs one row below the element it is joined to. A cycle of hierarchical relationships, such as a loop of compositions, is laid out as a ring of elements.
- **Associations only:** a group joined only by associations and dependencies is laid out around its most connected element. Its neighbours sit on an arc below it, or on a full ring when there are eight or more, and their own neighbours fan out further away.
- **Sizes:** each element's size is worked out from its text, and every row and column grows to fit the largest element in it, so wide or tall classes do not overlap their neighbours.
- **Lines:** relationship lines are straight. Elements are arranged so that lines pass between other elements, not through them. Some lines still cross an element, such as lines to pinned elements, or when three elements in one row are all joined to each other.

PlantUML import and pasting use the same layout to place elements that arrive without positions, and then write a `position:` line for each one.

### Writing a sequence diagram as text

A sequence diagram starts with `diagram sequence`. Every other line declares a participant or sends a message, with no indentation:

```
diagram sequence

actor User
participant Shop
participant Bank

User -> Shop : order
Shop -> Bank : charge
Bank --> Shop : ok
Shop ->> Shop : log
Shop --> User : receipt
```

<img width="425" height="423" alt="obraz" src="https://github.com/user-attachments/assets/784ee194-d482-4911-9315-d1dc7bfc0a96" />

- **Participants:** `participant Name` is drawn as a box, `actor Name` as a stick figure. They stand left to right in the order they are declared, each with a dashed lifeline below it. A participant must be declared before a message uses it.
- **Messages:** `->` synchronous (filled arrowhead), `->>` asynchronous (open arrowhead), `-->` reply (dashed, open arrowhead), each followed by an optional label after `:`. Messages run top to bottom in the order they are written. A message from a participant to itself is drawn as a loop.
- **Activation bars** are never written. They are worked out from the messages:
  - A synchronous message starts an activation on its receiver.
  - The next reply from the receiver back to the caller ends it.
  - A call made during an activation nests inside it.
  - A call that is never answered runs to the bottom of the lifeline.
  - A reply with no open call is drawn but ends nothing.
  - Asynchronous messages neither start nor end one.
- There is no `position:` line: the order of the lines is the layout. The participants are spaced so that every label fits between its lifelines.
- `//` comments work as in class diagrams.

### Editing a sequence diagram on the canvas

| Action | How |
| --- | --- |
| Add a participant | **Add → Participant** or **Add → Actor**; it is declared after the last one |
| Add a message | **Message** menu → pick a kind, click the sender's lifeline, then click the receiver's lifeline at the height where the message should go; click the same lifeline twice for a message to itself |
| Select | Click a participant's head or a message |
| Reorder participants | Drag a participant's head sideways past its neighbour |
| Reorder messages | Drag a message up or down |
| Rename a participant | Double-click its head, or right-click → **Rename…**; every message using it is renamed too |
| Delete | `Delete`, or right-click → **Delete Participant** / **Delete Message**; deleting a participant deletes its messages too |
| Undo / redo | `Ctrl+Z` / `Ctrl+Y` |
| Cancel the current action | `Esc` (or right-click while adding a message) |
| Pan and zoom | As on the class diagram canvas |

The sequence canvas selects one participant or message at a time. It has no box selection and no copy and paste.

### Files and PlantUML

The **File** menu has **New**, **Open…** (`Ctrl+O`), **Save** (`Ctrl+S`) and **Save As…** (`Ctrl+Shift+S`). **New** is a submenu: **Class Diagram** (`Ctrl+N`) starts with empty text, and **Sequence Diagram** starts with the single line `diagram sequence`. Diagrams are saved as `.guml` text files, and the app asks before discarding unsaved changes.

- **Export to PlantUML…** shows the diagram as PlantUML code, with a **Copy** button that puts it on the clipboard. Both kinds of diagram can be exported. The `diagram` line is left out, and a class diagram's `position:` lines become `'@position` comments, which a later import reads back.
- **Import from PlantUML…** takes PlantUML code pasted from `@startuml` to `@enduml` and opens it as a new diagram. A PlantUML sequence diagram opens as a sequence diagram, and participants it only mentions in messages are declared for you. Anything else opens as a class diagram. If some lines cannot be imported (for example `alt`/`loop` fragments), the dialog lists them and offers **Import Anyway**.

## Building from source

### Requirements

- **Godot Engine (.NET edition) 4.7.1 or newer** — download it from <https://godotengine.org/download>.
- **.NET SDK 8.0 or newer** — <https://dotnet.microsoft.com/download>.

### Getting the source

```bash
git clone https://github.com/tabramczyk-uz/godo-uml-net.git
cd godo-uml-net
```

### Building

```bash
dotnet build
```

This restores the NuGet packages and compiles the C# scripts to `.godot/mono/temp/bin/Debug/GodoUML.dll`. The Godot editor also builds the project automatically when you open or run it, so this step is optional, but it is a quick way to check that the code compiles.

### Running

Replace `<godot>` below with the path to your Godot .NET executable (for example `Godot_v4.7.1-stable_mono_win64.exe`).

Run the app directly:

```bash
<godot> --path . scenes/Main.tscn
```

Or open the project in the editor and press **F5** (Run Project):

```bash
<godot> --path . --editor
```

You can also start the Godot project manager, choose **Import**, and select the `project.godot` file in the repository.

### Running the tests

The unit tests are an xUnit project in `tests/GodoUML.Tests`. They exercise the class and sequence diagram models, parsers and code writers, the automatic layout, and the PlantUML import/export directly, so they do not need Godot:

```bash
dotnet test tests/GodoUML.Tests
```

### Building a standalone executable

This is how the release builds are made. The repository does not ship export presets, so the first export is done from the editor:

1. In Godot, open **Editor → Manage Export Templates** and download the templates for 4.7.1 (.NET).
2. Open **Project → Export**, click **Add…** and pick your target platform (e.g. *Windows Desktop*).
3. Click **Export Project** and choose an output folder. Keep the generated `data_GodoUML_*` folder next to the executable, and zip the two together for a release.

After the first export the preset is saved in `export_presets.cfg`, and later builds can be made from the command line:

```bash
<godot> --headless --path . --export-release "Windows Desktop" build/GodoUML.exe
```

## License

See [LICENSE](LICENSE).
