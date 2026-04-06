namespace NodeController.Domain.Components {
	using System;
	using Unity.Entities;
	using Unity.Mathematics;

	/// <summary>
	/// Flags defining movement constraints for handles.
	/// NT pattern: constraint composition for axis locking, clamping, snapping.
	/// </summary>
	[Flags]
	public enum ConstraintFlags
	{
		None = 0,

		/// <summary>Lock movement on the Y axis (XZ plane only).</summary>
		LockY = 1 << 0,

		/// <summary>Snap movement to a specified axis direction.</summary>
		SnapToAxis = 1 << 1,

		/// <summary>Clamp distance along axis to min/max values.</summary>
		ClampAxisDistance = 1 << 2,
	}

	/// <summary>
	/// Optional movement constraints for handles.
	/// Add to a handle entity to restrict how it can be moved during drags.
	/// NT pattern: constraint component with factory methods.
	/// </summary>
	public struct NC_HandleConstraints : IComponentData
	{
		public ConstraintFlags Flags;

		/// <summary>Axis direction for SnapToAxis (normalized).</summary>
		public float3 SnapAxis;

		/// <summary>Origin point for axis-relative constraints.</summary>
		public float3 Origin;

		/// <summary>Minimum distance from origin along axis.</summary>
		public float MinAxisDistance;

		/// <summary>Maximum distance from origin along axis.</summary>
		public float MaxAxisDistance;

		public bool HasFlag(ConstraintFlags flag) => (Flags & flag) != 0;

		/// <summary>Lock movement to the XZ plane.</summary>
		public static NC_HandleConstraints LockYAxis() =>
			new NC_HandleConstraints { Flags = ConstraintFlags.LockY };

		/// <summary>Only allow movement along a specific axis.</summary>
		public static NC_HandleConstraints AxisOnly(float3 axis,
			float3 origin = default)
		{
			return new NC_HandleConstraints
			{
				Flags = ConstraintFlags.SnapToAxis,
				SnapAxis = math.normalizesafe(axis),
				Origin = origin,
			};
		}

		/// <summary>Allow movement along an axis with distance clamping.</summary>
		public static NC_HandleConstraints AxisWithBounds(
			float3 axis, float3 origin,
			float minDistance, float maxDistance)
		{
			return new NC_HandleConstraints
			{
				Flags = ConstraintFlags.SnapToAxis | ConstraintFlags.ClampAxisDistance,
				SnapAxis = math.normalizesafe(axis),
				Origin = origin,
				MinAxisDistance = minDistance,
				MaxAxisDistance = maxDistance,
			};
		}

		/// <summary>Vertical-only movement (for slope handles).</summary>
		public static NC_HandleConstraints VerticalOnly(float3 origin)
		{
			return new NC_HandleConstraints
			{
				Flags = ConstraintFlags.SnapToAxis,
				SnapAxis = new float3(0, 1, 0),
				Origin = origin,
			};
		}
	}
}
