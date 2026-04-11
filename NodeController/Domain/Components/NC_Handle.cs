namespace NodeController.Domain.Components {
	using System;
	using Unity.Entities;

	[Flags]
	public enum HandleTypeFlags : uint
	{
		None = 0,


		BezierStartPoint = 1 << 0,

		BezierEndPoint = 1 << 1,

		BezierControlPoint = 1 << 2,


		Position = 1 << 3,

		Parameter = 1 << 4,

		Rotation = 1 << 5,


		SegmentEnd = 1 << 6,

		Corner = 1 << 7,

		LeftSide = 1 << 8,

		RightSide = 1 << 9,

		SlopeControl = 1 << 10,


		Primary = 1 << 11,

		Secondary = 1 << 12,


		Ring = 1 << 13,
	}

	public struct NC_Handle : IComponentData
	{
		public const float PrimaryRadius = 2f;
		public const float SecondaryRadius = 1f;

		public HandleTypeFlags TypeFlags;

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
