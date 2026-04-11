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

		ITrajectory Cut(float minT, float maxT);

		void Divide(out ITrajectory trajectory1, out ITrajectory trajectory2);

		float Travel(float distance);

		float Travel(float start, float distance);

		float Distance(float from = 0f, float to = 1f);

		ITrajectory Invert();

		Bezier4x3 ToBezier();

		float ClosestPoint(Vector3 position, out Vector3 closestPos, out Vector3 closestDir);

		Vector3 GetHitPosition(Line3.Segment ray,
			out float rayT, out float trajectoryT, out Vector3 position);

		float GetLength(float minAngleDelta, int depth);

		ITrajectory Shift(float start, float end);

		ITrajectory Elevate(float height);

		bool Equals(ITrajectory other);
	}
}
