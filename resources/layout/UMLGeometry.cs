using Godot;

/// <summary>
/// Plain 2D math the canvas needs, kept free of engine calls so the tests can
/// run it without Godot.
/// </summary>
public static class UMLGeometry
{
	/// <summary>
	/// How far <paramref name="point"/> is from the nearest point of the segment
	/// running from <paramref name="start"/> to <paramref name="end"/>.
	/// </summary>
	public static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
	{
		Vector2 segment = end - start;
		float lengthSquared = segment.LengthSquared();
		if (lengthSquared == 0.0f)
		{
			return point.DistanceTo(start);
		}

		float t = Mathf.Clamp((point - start).Dot(segment) / lengthSquared, 0.0f, 1.0f);
		return point.DistanceTo(start + segment * t);
	}

	/// <summary>
	/// Whether the segment from <paramref name="start"/> to <paramref name="end"/>
	/// touches <paramref name="rect"/>, its outline included. The auto-layout's
	/// tests use it to check that a relationship line stays clear of the other
	/// nodes.
	///
	/// The segment is cut down to the part inside each pair of the rect's
	/// opposite sides in turn (the Liang–Barsky method): the line's parameter t
	/// runs from 0 at the start to 1 at the end, and each side narrows the range
	/// [enter, leave] of t that lies inside. If the range empties, the segment
	/// misses.
	/// </summary>
	public static bool SegmentIntersectsRect(Vector2 start, Vector2 end, Rect2 rect)
	{
		Vector2 direction = end - start;
		float enter = 0.0f;
		float leave = 1.0f;

		// For each axis: the slab between the rect's two sides on it.
		foreach (
			(float origin, float delta, float low, float high) in new[]
			{
				(start.X, direction.X, rect.Position.X, rect.End.X),
				(start.Y, direction.Y, rect.Position.Y, rect.End.Y),
			}
		)
		{
			if (delta == 0.0f)
			{
				if (origin < low || origin > high)
				{
					return false;
				}

				continue;
			}

			float t1 = (low - origin) / delta;
			float t2 = (high - origin) / delta;
			enter = Mathf.Max(enter, Mathf.Min(t1, t2));
			leave = Mathf.Min(leave, Mathf.Max(t1, t2));
			if (enter > leave)
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// Finds the point where the segment from <paramref name="origin"/> (inside
	/// <paramref name="rect"/>) toward <paramref name="towards"/> leaves the
	/// rect, so relationship lines and their endings start at the node's edge
	/// instead of its center. It never goes past <paramref name="towards"/>.
	/// </summary>
	public static Vector2 ClipToRect(Rect2 rect, Vector2 origin, Vector2 towards)
	{
		Vector2 direction = towards - origin;
		float bestT = 1.0f;

		if (direction.X != 0.0f)
		{
			float left = (rect.Position.X - origin.X) / direction.X;
			float right = (rect.Position.X + rect.Size.X - origin.X) / direction.X;
			foreach (float t in new[] { left, right })
			{
				if (t > 0.0f && t < bestT)
				{
					float y = origin.Y + direction.Y * t;
					if (y >= rect.Position.Y && y <= rect.Position.Y + rect.Size.Y)
					{
						bestT = t;
					}
				}
			}
		}

		if (direction.Y != 0.0f)
		{
			float top = (rect.Position.Y - origin.Y) / direction.Y;
			float bottom = (rect.Position.Y + rect.Size.Y - origin.Y) / direction.Y;
			foreach (float t in new[] { top, bottom })
			{
				if (t > 0.0f && t < bestT)
				{
					float x = origin.X + direction.X * t;
					if (x >= rect.Position.X && x <= rect.Position.X + rect.Size.X)
					{
						bestT = t;
					}
				}
			}
		}

		return origin + direction * bestT;
	}

	/// <summary>
	/// Where the segment from the center of <paramref name="rect"/> toward
	/// <paramref name="towards"/> leaves the ellipse inscribed in the rect, so
	/// lines meet a use case at its outline rather than its bounding box. Like
	/// clipping to a rect, it never goes past <paramref name="towards"/>.
	/// </summary>
	public static Vector2 ClipToEllipse(Rect2 rect, Vector2 towards)
	{
		Vector2 center = rect.GetCenter();
		Vector2 radii = rect.Size / 2.0f;
		Vector2 direction = towards - center;
		if (radii.X <= 0.0f || radii.Y <= 0.0f || direction == Vector2.Zero)
		{
			return center;
		}

		float scaled = (direction / radii).Length();
		return center + direction * Mathf.Min(1.0f / scaled, 1.0f);
	}

	/// <summary>
	/// The side of a line that text set beside it goes on: a unit vector
	/// perpendicular to <paramref name="direction"/>, pointing up the screen,
	/// or right for a vertical line. It depends only on the line, not on which
	/// way it runs, so the text keeps its side when the two ends swap places.
	/// </summary>
	public static Vector2 GetTextSide(Vector2 direction)
	{
		Vector2 side = new Vector2(-direction.Y, direction.X).Normalized();
		return side.Y > 0.0f || (side.Y == 0.0f && side.X < 0.0f) ? -side : side;
	}

	/// <summary>
	/// The box of size <paramref name="size"/> centred on
	/// <paramref name="anchor"/> along a line running in
	/// <paramref name="direction"/> through it, and set off to the line's text
	/// side (<see cref="GetTextSide"/>) so that the whole box is
	/// <paramref name="margin"/> clear of the line. Used for the label in the
	/// middle of a line.
	/// </summary>
	public static Rect2 PlaceBesideLine(Vector2 size, Vector2 anchor, Vector2 direction, float margin)
	{
		Vector2 side = GetTextSide(direction);
		Vector2 center = anchor + side * (margin + GetHalfExtent(size, side));
		return new Rect2(center - size / 2.0f, size);
	}

	/// <summary>
	/// The box of size <paramref name="size"/> beside the end of a line that
	/// leaves <paramref name="node"/> at <paramref name="end"/> and runs on in
	/// <paramref name="direction"/>, for the multiplicity of that end. The box
	/// is on the line's text side, like <see cref="PlaceBesideLine"/>, and
	/// <paramref name="margin"/> clear of the line, of the
	/// <paramref name="endingLength"/> the end's arrowhead or diamond covers,
	/// and of <paramref name="node"/>. Where the node reaches out alongside the
	/// line, the box slides further along it until it is clear.
	/// </summary>
	public static Rect2 PlaceAtLineEnd(
		Vector2 size,
		Vector2 end,
		Vector2 direction,
		Rect2 node,
		float endingLength,
		float margin
	)
	{
		Vector2 along = direction.Normalized();
		Vector2 side = GetTextSide(along);
		Vector2 center =
			end
			+ along * (endingLength + margin + GetHalfExtent(size, along))
			+ side * (margin + GetHalfExtent(size, side));
		Rect2 box = new(center - size / 2.0f, size);

		return new Rect2(box.Position + along * GetDistanceToClear(box, along, node.Grow(margin)), size);
	}

	/// <summary>
	/// How far a box of <paramref name="size"/> reaches from its centre in
	/// <paramref name="direction"/> (a unit vector).
	/// </summary>
	private static float GetHalfExtent(Vector2 size, Vector2 direction)
	{
		return (Mathf.Abs(direction.X) * size.X + Mathf.Abs(direction.Y) * size.Y) / 2.0f;
	}

	/// <summary>
	/// The shortest distance, zero or more, that <paramref name="box"/> must
	/// move in <paramref name="direction"/> to no longer overlap
	/// <paramref name="obstacle"/>. Touching edges count as clear.
	///
	/// The boxes are apart once they are apart on either axis. On each axis
	/// that the move changes, they come apart once the box's trailing side has
	/// passed the obstacle's far side.
	/// </summary>
	private static float GetDistanceToClear(Rect2 box, Vector2 direction, Rect2 obstacle)
	{
		bool apartX = box.Position.X >= obstacle.End.X || box.End.X <= obstacle.Position.X;
		bool apartY = box.Position.Y >= obstacle.End.Y || box.End.Y <= obstacle.Position.Y;
		if (apartX || apartY)
		{
			return 0.0f;
		}

		float distance = float.PositiveInfinity;
		if (direction.X > 0.0f)
		{
			distance = Mathf.Min(distance, (obstacle.End.X - box.Position.X) / direction.X);
		}
		else if (direction.X < 0.0f)
		{
			distance = Mathf.Min(distance, (obstacle.Position.X - box.End.X) / direction.X);
		}

		if (direction.Y > 0.0f)
		{
			distance = Mathf.Min(distance, (obstacle.End.Y - box.Position.Y) / direction.Y);
		}
		else if (direction.Y < 0.0f)
		{
			distance = Mathf.Min(distance, (obstacle.Position.Y - box.End.Y) / direction.Y);
		}

		return float.IsPositiveInfinity(distance) ? 0.0f : distance;
	}

	/// <summary>
	/// <paramref name="count"/> points evenly spaced around the ellipse
	/// inscribed in <paramref name="rect"/>, for drawing it as a polygon.
	/// </summary>
	public static Vector2[] GetEllipsePoints(Rect2 rect, int count)
	{
		Vector2 center = rect.GetCenter();
		Vector2 radii = rect.Size / 2.0f;
		var points = new Vector2[count];
		for (int i = 0; i < count; i++)
		{
			float angle = Mathf.Tau * i / count;
			points[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radii;
		}

		return points;
	}
}
