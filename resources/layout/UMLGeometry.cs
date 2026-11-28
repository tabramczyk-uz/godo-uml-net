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
