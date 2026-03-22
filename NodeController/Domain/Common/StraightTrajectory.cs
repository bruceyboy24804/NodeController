using Colossal.Mathematics;
using NodeController.Extensions;
using Unity.Mathematics;
using UnityEngine;

namespace NodeController.Domain.Common
{
	/// <summary>
	/// A trajectory that represents a straight line between two points.
	/// Ported from NC30's ModsCommon StraightTrajectory, adapted for CS2 float3.
	/// </summary>
	public readonly struct StraightTrajectory : ITrajectory
	{
		public TrajectoryType TrajectoryType => TrajectoryType.Line;
		public Vector3 A { get; }
		public Vector3 B { get; }
		public bool StartLimited { get; }
		public bool EndLimited { get; }
		public bool IsSection => StartLimited && EndLimited;
		public float Length { get; }
		public float Magnitude => Length;
		public float DeltaAngle => 0f;
		public Vector3 Direction { get; }
		public Vector3 StartDirection => Direction;
		public Vector3 EndDirection => -Direction;
		public Vector3 StartPosition => A;
		public Vector3 EndPosition => B;
		public bool IsZero => A == B;

		private StraightTrajectory(Vector3 a, Vector3 b,
			bool startLimited, bool endLimited,
			float length, Vector3 direction)
		{
			A = a;
			B = b;
			StartLimited = startLimited;
			EndLimited = endLimited;
			Length = length;
			Direction = direction;
		}

		public StraightTrajectory(Vector3 start, Vector3 end,
			bool startLimited, bool endLimited)
		{
			A = start;
			B = end;
			StartLimited = startLimited;
			EndLimited = endLimited;
			Length = (B - A).magnitude;
			Direction = (B - A).normalized;
		}

		public StraightTrajectory(Vector3 start, Vector3 end,
			bool isSection = true)
			: this(start, end, isSection, isSection) { }

		public StraightTrajectory(ITrajectory trajectory,
			bool startLimited, bool endLimited)
			: this(trajectory.StartPosition, trajectory.EndPosition,
				startLimited, endLimited) { }

		public StraightTrajectory(ITrajectory trajectory,
			bool isSection = true)
			: this(trajectory.StartPosition, trajectory.EndPosition,
				isSection, isSection) { }

		// --- ITrajectory implementation ---

		public StraightTrajectory Cut(float t0, float t1) =>
			new StraightTrajectory(Position(t0), Position(t1));
		ITrajectory ITrajectory.Cut(float t0, float t1) => Cut(t0, t1);

		public StraightTrajectory Cut(float t0, float t1,
			bool isSection) =>
			new StraightTrajectory(Position(t0), Position(t1), isSection);

		public void Divide(
			out ITrajectory trajectory1, out ITrajectory trajectory2)
		{
			var middle = (A + B) * 0.5f;
			trajectory1 = new StraightTrajectory(A, middle);
			trajectory2 = new StraightTrajectory(middle, B);
		}

		public Vector3 Tangent(float t) => Direction;
		public Vector3 Position(float t) => A + (B - A) * t;
		public float Travel(float distance) => distance / Length;
		public float Travel(float start, float distance) =>
			start + Travel(distance);
		public float Distance(float from = 0f, float to = 1f) =>
			Length * (to - from);

		public StraightTrajectory Invert() =>
			new StraightTrajectory(B, A, EndLimited, StartLimited,
				Length, -Direction);
		ITrajectory ITrajectory.Invert() => Invert();

		public Bezier4x3 ToBezier()
		{
			float3 a = A, b = B;
			return new Bezier4x3
			{
				a = a,
				b = math.lerp(a, b, 1f / 3f),
				c = math.lerp(a, b, 2f / 3f),
				d = b
			};
		}

		public StraightTrajectory Shift(float start, float end)
		{
			var startNormal =
				StartDirection.MakeFlatNormalized().Turn90(true);
			var endNormal =
				EndDirection.MakeFlatNormalized().Turn90(false);
			return new StraightTrajectory(
				StartPosition + startNormal * start,
				EndPosition + endNormal * end);
		}

		public StraightTrajectory Elevate(float height)
		{
			return new StraightTrajectory(
				StartPosition + Vector3.up * height,
				EndPosition + Vector3.up * height);
		}
		ITrajectory ITrajectory.Shift(float start, float end) =>
			Shift(start, end);
		ITrajectory ITrajectory.Elevate(float height) =>
			Elevate(height);

		public float ClosestPoint(
			Vector3 position, out Vector3 closestPos, out Vector3 closestDir)
		{
			var line = new Line3.Segment(A, B);
			MathUtils.Distance(line, position, out float t);
			t = math.saturate(t);
			closestPos = Position(t);
			closestDir = Direction;
			return t;
		}

		public Vector3 GetClosestPosition(
			Vector3 hitPos, out float closestT)
		{
			GetClosestPositionAndDirection(
				hitPos, out var position, out _, out closestT);
			return position;
		}

		public Vector3 GetDirectionPosition(
			Vector3 hitPos, out float closestT)
		{
			GetClosestPositionAndDirection(
				hitPos, out _, out var direction, out closestT);
			return direction;
		}

		public void GetClosestPositionAndDirection(
			Vector3 hitPos, out Vector3 position,
			out Vector3 direction, out float closestT)
		{
			closestT = ClosestPoint(hitPos, out position, out direction);
		}

		public Vector3 GetHitPosition(Line3.Segment ray,
			out float rayT, out float trajectoryT, out Vector3 position)
		{
			MathUtils.Distance(ToBezier(), ray, out float2 t);
			trajectoryT = t.x;
			rayT = t.y;
			position = Position(trajectoryT);
			return MathUtils.Position(ray, rayT);
		}

		public float GetLength(float minAngleDelta, int depth) => Length;

		// --- Operators ---

		public override bool Equals(object obj) =>
			obj is StraightTrajectory trajectory && Equals(trajectory);

		public bool Equals(StraightTrajectory other) =>
			A == other.A && B == other.B;

		public bool Equals(ITrajectory other) =>
			other is StraightTrajectory straight && Equals(straight);

		public static bool operator ==(
			StraightTrajectory first, StraightTrajectory second) =>
			first.Equals(second);
		public static bool operator !=(
			StraightTrajectory first, StraightTrajectory second) =>
			!first.Equals(second);

		public override int GetHashCode() =>
			A.GetHashCode() ^ B.GetHashCode();

		public override string ToString() =>
			$"Straight: {StartPosition} - {EndPosition}";
	}
}
