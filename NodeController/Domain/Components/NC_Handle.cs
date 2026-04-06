namespace NodeController.Domain.Components {
	using System;
	using Unity.Entities;

	/// <summary>
	/// Flags defining the type and purpose of a handle entity.
	/// Combined to describe what a handle controls and how it renders.
	/// NT pattern: flag-based handle typing for polymorphic behavior.
	/// </summary>
	[Flags]
	public enum HandleTypeFlags : uint
	{
		None = 0,

		// === Bezier point types ===

		/// <summary>Start point of a bezier curve (a).</summary>
		BezierStartPoint = 1 << 0,

		/// <summary>End point of a bezier curve (d).</summary>
		BezierEndPoint = 1 << 1,

		/// <summary>Control point of a bezier curve (b or c).</summary>
		BezierControlPoint = 1 << 2,

		// === Transform types ===

		/// <summary>Controls a world position (drag handle).</summary>
		Position = 1 << 3,

		/// <summary>Controls a scalar parameter value (slider handle).</summary>
		Parameter = 1 << 4,

		/// <summary>Controls rotation via ring/arc interaction.</summary>
		Rotation = 1 << 5,

		// === Purpose categories ===

		/// <summary>Segment end center (offset handle).</summary>
		SegmentEnd = 1 << 6,

		/// <summary>Corner point (FreeForm corner drag).</summary>
		Corner = 1 << 7,

		/// <summary>Left side of a segment end.</summary>
		LeftSide = 1 << 8,

		/// <summary>Right side of a segment end.</summary>
		RightSide = 1 << 9,

		/// <summary>Vertical/slope handle.</summary>
		SlopeControl = 1 << 10,

		// === Visual hints ===

		/// <summary>Larger/prominent display.</summary>
		Primary = 1 << 11,

		/// <summary>Smaller/subdued display.</summary>
		Secondary = 1 << 12,

		// === Geometric shapes ===

		/// <summary>Ring/circle for rotation interaction.</summary>
		Ring = 1 << 13,
	}

	/// <summary>
	/// Tag component identifying an entity as a handle.
	/// Combined with NC_HandlePosition and NC_HandleLink to define behavior.
	/// NT pattern: handle entities as first-class ECS citizens.
	/// </summary>
	public struct NC_Handle : IComponentData
	{
		public const float PrimaryRadius = 2f;
		public const float SecondaryRadius = 1f;

		/// <summary>Type flags defining the handle's purpose and behavior.</summary>
		public HandleTypeFlags TypeFlags;

		/// <summary>Radius for hit detection and visual rendering.</summary>
		public float Radius;

		public bool HasAllFlags(HandleTypeFlags flags) =>
			(TypeFlags & flags) == flags;

		public bool HasAnyFlag(HandleTypeFlags flags) =>
			(TypeFlags & flags) != HandleTypeFlags.None;

		public static NC_Handle Create(HandleTypeFlags typeFlags,
			float radius = PrimaryRadius)
		{
			return new NC_Handle { TypeFlags = typeFlags, Radius = radius };
		}
	}
}
