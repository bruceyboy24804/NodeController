namespace NodeController.Domain.Common {
	using Colossal.Mathematics;
	using Unity.Mathematics;
	using UnityEngine;

	public enum TrajectoryType
	{
		Line,
		Bezier,
		Combined
	}

	/// <summary>
	/// Abstraction over different curve representations (bezier, straight line, combined).
	/// All positions/directions use CS2's float3; curves use Bezier4x3.
	/// Ported from NC30's ModsCommon TrajectoryShared, adapted for CS2 types.
	/// </summary>
	public interface ITrajectory
	{
		TrajectoryType TrajectoryType { get; }
		Vector3 StartPosition { get; }
		Vector3 EndPosition { get; }
		Vector3 StartDirection { get; }
		Vector3 EndDirection { get; }

		float Length { get; }
		float Magnitude { get; }
		bool IsZero { get; }

		Vector3 Position(float t);
		Vector3 Tangent(float t);

		/// <summary>
		/// Returns a sub-section of this trajectory between t values.
		/// </summary>
		ITrajectory Cut(float minT, float maxT);

		/// <summary>
		/// Splits the trajectory in half at t=0.5.
		/// </summary>
		void Divide(out ITrajectory trajectory1, out ITrajectory trajectory2);

		/// <summary>
		/// Returns the t parameter at which the arc-length from t=0 equals the given distance.
		/// </summary>
		float Travel(float distance);

		/// <summary>
		/// Returns the t parameter at which the arc-length from the given start t equals the given distance.
		/// </summary>
		float Travel(float start, float distance);

		/// <summary>
		/// Returns the arc-length between two t values.
		/// </summary>
		float Distance(float from = 0f, float to = 1f);

		/// <summary>
		/// Returns a reversed copy of this trajectory.
		/// </summary>
		ITrajectory Invert();

		/// <summary>
		/// Converts this trajectory to a Bezier4x3 representation.
		/// </summary>
		Bezier4x3 ToBezier();

		/// <summary>
		/// Finds the closest point on this trajectory to the given position.
		/// Returns the t parameter and outputs closest position and direction.
		/// </summary>
		float ClosestPoint(Vector3 position, out Vector3 closestPos, out Vector3 closestDir);

		/// <summary>
		/// Finds the closest point on this trajectory to a 3D ray (Line3.Segment).
		/// Returns the hit position on the ray.
		/// Ported from NC30's Bezier3.GetHitPosition(Segment3).
		/// </summary>
		Vector3 GetHitPosition(Line3.Segment ray,
			out float rayT, out float trajectoryT, out Vector3 position);

		/// <summary>
		/// Accurate length using recursive subdivision.
		/// </summary>
		float GetLength(float minAngleDelta, int depth);

		/// <summary>
		/// Shifts the trajectory laterally by the given amounts at start and end.
		/// </summary>
		ITrajectory Shift(float start, float end);

		/// <summary>
		/// Raises the trajectory by the given height.
		/// </summary>
		ITrajectory Elevate(float height);

		bool Equals(ITrajectory other);
	}
}
