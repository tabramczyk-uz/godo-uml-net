using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// How big a node will be drawn, worked out from the text it shows. The model
/// knows nothing of the containers, but the auto-layout has to leave room for
/// them, and its result must depend only on the source (ADR-0002), so the size
/// is estimated from the source text rather than read off the canvas.
///
/// Every text on a node is set in FiraCode at 16 px, which is monospaced, so a
/// line is as wide as its characters times <see cref="CharacterWidth"/>. The
/// padding and heights below were measured from the running app (task 3.7),
/// each container kind drawn the way its scene lays it out, and rounded up,
/// so the estimate is never smaller than the real container and at most a few
/// pixels larger. A change to a container scene, the theme or the font size
/// has to be measured again.
/// </summary>
public static class UMLNodeSize
{
	/// <summary>
	/// The smallest footprint the layout gives a node, however little it
	/// shows: a node smaller than this still takes as much room, so a diagram
	/// of small nodes keeps the layout's regular spacing.
	/// </summary>
	public static readonly Vector2 LayoutMinimum = new(160.0f, 100.0f);

	/// <summary>The advance of one FiraCode character at 16 px, 0.6 em.</summary>
	public const float CharacterWidth = 9.6f;

	/// <summary>The height one line of text adds to a node.</summary>
	public const float LineHeight = 22.0f;

	/// <summary>
	/// The box of a classifier or a plain node: the panel's 2 px border and the
	/// 8 px margins on either side of the text (20.4 px measured), and the
	/// width the panel never goes below.
	/// </summary>
	private const float BoxPadding = 21.0f;
	private const float BoxMinimumWidth = 100.0f;

	/// <summary>A plain node: its name in a box.</summary>
	private const float NodeHeight = 56.0f;

	/// <summary>
	/// A classifier with a one-line name and both compartments empty. Each
	/// further line of the name and each member add <see cref="LineHeight"/>.
	/// </summary>
	private const float ClassifierBaseHeight = 78.0f;

	/// <summary>
	/// What an enumeration without operations saves by hiding its empty
	/// operation compartment and the line above it.
	/// </summary>
	private const float HiddenOperationsHeight = 18.0f;

	/// <summary>
	/// A use case: its name inside an ellipse, which the scene pads 18 px on
	/// either side beyond the box's margins (52.4 px measured).
	/// </summary>
	private const float UseCasePadding = 53.0f;
	private const float UseCaseMinimumWidth = 140.0f;
	private const float UseCaseHeight = 56.0f;

	/// <summary>
	/// An actor: a stick figure above its name, with no box (16.4 px measured).
	/// </summary>
	private const float ActorPadding = 17.0f;
	private const float ActorMinimumWidth = 100.0f;
	private const float ActorHeight = 106.0f;

	/// <summary>
	/// The size <paramref name="node"/> will be drawn at, rounded up to whole
	/// pixels, its width to an even number, so that a node centred on a column
	/// lands on a whole pixel.
	/// </summary>
	public static Vector2 Estimate(UMLNode node)
	{
		Vector2 size = node.Type switch
		{
			UMLNodeType.UseCase => new Vector2(
				Mathf.Max(UseCaseMinimumWidth, TextWidth(node.Name) + UseCasePadding),
				UseCaseHeight
			),
			UMLNodeType.Actor => new Vector2(
				Mathf.Max(ActorMinimumWidth, TextWidth(node.Name) + ActorPadding),
				ActorHeight
			),
			_ when node is UMLClass classifier => EstimateClassifier(classifier),
			_ => new Vector2(Mathf.Max(BoxMinimumWidth, TextWidth(node.Name) + BoxPadding), NodeHeight),
		};

		return new Vector2(Mathf.Ceil(size.X / 2.0f) * 2.0f, Mathf.Ceil(size.Y));
	}

	/// <summary>
	/// The room the layout gives <paramref name="node"/>: its
	/// <see cref="Estimate"/>, but never less than <see cref="LayoutMinimum"/>.
	/// </summary>
	public static Vector2 ForLayout(UMLNode node)
	{
		return Estimate(node).Max(LayoutMinimum);
	}

	/// <summary>
	/// How far a node is drawn from the top-left corner of the room
	/// <see cref="ForLayout"/> gives it: centred across it, at its top. Zero
	/// for a node at least as wide as <see cref="LayoutMinimum"/>.
	/// </summary>
	public static Vector2 Inset(UMLNode node)
	{
		return new Vector2((ForLayout(node).X - Estimate(node).X) / 2.0f, 0.0f);
	}

	/// <summary>
	/// The room the layout gives <paramref name="node"/> at its position:
	/// <see cref="ForLayout"/> in size, with the node centred across it.
	/// </summary>
	public static Rect2 LayoutBox(UMLNode node)
	{
		return new Rect2(node.Position.Value - Inset(node), ForLayout(node));
	}

	/// <summary>
	/// A classifier box: the stereotype, if its notation has one, above the
	/// name, then a line per attribute and per operation, as
	/// <c>UMLClassContainer</c> writes them.
	/// </summary>
	private static Vector2 EstimateClassifier(UMLClass classifier)
	{
		List<string> lines = [classifier.Name];
		string stereotype = UMLNotation.GetStereotype(classifier.Type);
		if (stereotype != null)
		{
			lines.Add(stereotype);
		}

		lines.AddRange(classifier.Attributes.Select(FormatAttribute));
		lines.AddRange(classifier.Methods.Select(FormatMethod));

		float height =
			ClassifierBaseHeight
			+ (stereotype == null ? 0.0f : LineHeight)
			+ ((classifier.Attributes.Count + classifier.Methods.Count) * LineHeight);
		if (classifier.Type == UMLNodeType.Enum && classifier.Methods.Count == 0)
		{
			height -= HiddenOperationsHeight;
		}

		float width = Mathf.Max(BoxMinimumWidth, lines.Max(TextWidth) + BoxPadding);
		return new Vector2(width, height);
	}

	private static float TextWidth(string text)
	{
		return text.Length * CharacterWidth;
	}

	/// <summary>
	/// An attribute as the class box shows it: the visibility symbol straight
	/// before the name, then <c>: Type</c>. Must match
	/// <c>UMLClassContainer.Format</c>, which is more compact than
	/// <see cref="UMLNotation.Format(UMLAttribute)"/>.
	/// </summary>
	private static string FormatAttribute(UMLAttribute attribute)
	{
		return UMLNotation.GetSymbol(attribute.Visibility) + attribute.Name + TypeSuffix(attribute.Type);
	}

	/// <summary>
	/// An operation as the class box shows it: <c>+name(a: A, b: B): R</c>.
	/// Must match <c>UMLClassContainer.Format</c>.
	/// </summary>
	private static string FormatMethod(UMLMethod method)
	{
		string arguments = string.Join(
			", ",
			method.Arguments.Select(argument => argument.Name + TypeSuffix(argument.Type))
		);
		return UMLNotation.GetSymbol(method.Visibility)
			+ method.Name
			+ "("
			+ arguments
			+ ")"
			+ TypeSuffix(method.ReturnType);
	}

	private static string TypeSuffix(string type)
	{
		return string.IsNullOrEmpty(type) ? string.Empty : ": " + type;
	}
}
