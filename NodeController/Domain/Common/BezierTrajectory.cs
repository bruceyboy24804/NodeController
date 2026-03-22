using Colossal.Mathematics;
using NodeController.Extensions;
using Unity.Mathematics;
using UnityEngine;

namespace NodeController.Domain.Common
{
	/// <summary>
	/// A trajectory backed by a Bezier4x3 curve.
	/// Ported from NC30's ModsCommon BezierTrajectory, adapted for CS2 Bezier4x3.
	/// </summary>
	public struct BezierTrajectory : ITrajectory
	{
		public const float curveT = 0.3f;
		public const float straightT = 0.15f;

		public TrajectoryType TrajectoryType => TrajectoryType.Bezier;
		public Bezier4x3 Curve;
		public float? StartT { get; }
		public float? EndT { get; }

		private float? _length;
		public float Length => _length ??= (Magnitude <= 0.01f
			? 0.01f : MathUtils.Length(Curve));
		public float Magnitude { get; }
		public float DeltaAngle { get; }
		public Vector3 Direction { get; }
		public Vector3 StartDirection { get; }
		public Vector3 EndDirection { get; }
		public Vector3 StartPosition => Curve.a;
		public Vector3 EndPosition => Curve.d;
		public bool IsZero =>
			math.all(Curve.a == Curve.d) && math.all(Curve.b == Curve.c);

		private BezierTrajectory(Bezier4x3 curve, float? length,
			float magnitude, float deltaAngle, Vector3 direction,
			Vector3 startDirection, Vector3 endDirection,
			float? startT, float? endT)
		{
			Curve = curve;
			_length = length;
			Magnitude = magnitude;
			DeltaAngle = deltaAngle;
			Direction = direction;
			StartDirection = startDirection;
			EndDirection = endDirection;
			StartT = startT;
			EndT = endT;
		}

		public BezierTrajectory(Bezier4x3 curve,
			float? startT = null, float? endT = null)
		{
			Curve = curve;
			_length = null;
			float3 a = curve.a, b = curve.b, d = curve.d;
			Magnitude = math.distance(d, a);
			Direction = math.normalizesafe(d - a);
			StartDirection = math.normalizesafe(b - a);
			EndDirection = math.normalizesafe(curve.c - d);
			var sTan = math.normalizesafe(b - a);
			var eTan = math.normalizesafe(d - curve.c);
			DeltaAngle = math.degrees(math.acos(
				math.clamp(math.dot(sTan, eTan), -1f, 1f)));
			StartT = startT;
			EndT = endT;
		}

		public BezierTrajectory(Vector3 startPos, Vector3 startDir,
			Vector3 endPos, Vector3 endDir, Data data)
		{
			var curve = GetBezier(startPos, startDir, endPos, endDir,
				data, out var sT, out var eT);
			this = new BezierTrajectory(curve, sT, eT);
		}

		public BezierTrajectory(Vector3 startPos, Vector3 startDir,
			Vector3 endPos, Data data)
		{
			var curve = GetBezier(startPos, startDir, endPos,
				data, out var sT, out var eT);
			this = new BezierTrajectory(curve, sT, eT);
		}

		public BezierTrajectory(BezierTrajectory trajectory)
		{
			this = new BezierTrajectory(
				trajectory.Curve, trajectory.StartT, trajectory.EndT);
		}

		public BezierTrajectory(ITrajectory trajectory)
		{
			this = new BezierTrajectory(
				trajectory.StartPosition, trajectory.StartDirection,
				trajectory.EndPosition, trajectory.EndDirection,
				new Data(true, true, true));
		}

		// --- Static construction helpers ---

		public static Bezier4x3 GetBezier(
			Vector3 startPos, Vector3 startDir,
			Vector3 endPos, Vector3 endDir,
			Data data, out float startT, out float endT)
		{
			float3 a = startPos;
			float3 d = endPos;
			float3 sDir = data.normalize
				? math.normalizesafe((float3)startDir) : (float3)startDir;
			float3 eDir = data.normalize
				? math.normalizesafe((float3)endDir) : (float3)endDir;

			GetMiddlePoints(a, sDir, d, eDir, data,
				out float3 b, out float3 c, out startT, out endT);

			return new Bezier4x3 { a = a, b = b, c = c, d = d };
		}

		public static Bezier4x3 GetBezier(
			Vector3 startPos, Vector3 startDir,
			Vector3 endPos,
			Data data, out float startT, out float endT)
		{
			float3 sPos = startPos;
			float3 sDir = (float3)startDir;
			float3 ePos = endPos;

			var startAngle = sDir.AbsoluteAngle();
			var dir = ePos - sPos;
			var strangeAngle = dir.AbsoluteAngle();
			var endAngle = strangeAngle + math.PI + (strangeAngle - startAngle);
			var endDir = new float3(
				math.sin(endAngle), 0f, math.cos(endAngle));

			float3 a = sPos;
			float3 d = ePos;

			if (Vector3.Dot(startDir, (Vector3)dir) < 0)
			{
				GetMiddlePoints(a, dir, d, -dir, data,
					out float3 b, out float3 c, out startT, out endT);
				return new Bezier4x3 { a = a, b = b, c = c, d = d };
			}
			else
			{
				float3 nDir = data.normalize
					? math.normalizesafe(sDir) : sDir;
				GetMiddlePoints(a, nDir, d, endDir, data,
					out float3 b, out float3 c, out startT, out endT);
				return new Bezier4x3 { a = a, b = b, c = c, d = d };
			}
		}

		public static void GetMiddlePoints(
			float3 startPos, float3 startDir,
			float3 endPos, float3 endDir, Data data,
			out float3 middlePos1, out float3 middlePos2,
			out float startT, out float endT)
		{
			GetMiddleDistance(startPos, startDir, endPos, endDir, data,
				out var startDis, out var endDis, out startT, out endT);
			middlePos1 = startPos + startDir * startDis;
			middlePos2 = endPos + endDir * endDis;
		}

		public static void GetMiddleDistance(
			float3 startPos, float3 startDir,
			float3 endPos, float3 endDir, Data data,
			out float startDis, out float endDis,
			out float startT, out float endT)
		{
			var distance = math.distance(endPos, startPos);

			if (IsStraight(startDir, endDir, distance) || data.forceStraight)
			{
				startT = data.startStraightT;
				endT = data.endStraightT;
				startDis = distance * startT;
				endDis = distance * endT;
			}
			else
			{
				startT = data.startCurveT;
				endT = data.endCurveT;
				var dot = startDir.x * endDir.x + startDir.z * endDir.z;
				if (dot >= -0.999f && Line2Intersect(
					startPos.xz, (startPos + startDir).xz,
					endPos.xz, (endPos + endDir).xz,
					out var u, out var v))
				{
					u = Mathf.Clamp(u, distance * 0.1f, distance);
					v = Mathf.Clamp(v, distance * 0.1f, distance);
					distance = u + v;
					startDis = Mathf.Min(u, distance * startT);
					endDis = Mathf.Min(v, distance * endT);
				}
				else
				{
					startDis = distance * startT;
					endDis = distance * endT;
				}
			}
		}

		private static bool IsStraight(
			float3 startDir, float3 endDir, float distance)
		{
			if (distance < 0.001f) return true;
			var dot = startDir.x * endDir.x + startDir.z * endDir.z;
			return dot < -0.999f;
		}

		private static bool Line2Intersect(
			float2 a1, float2 a2, float2 b1, float2 b2,
			out float tA, out float tB)
		{
			float2 da = a2 - a1;
			float2 db = b2 - b1;
			float det = da.x * db.y - da.y * db.x;
			if (math.abs(det) < 1E-06f)
			{
				tA = 0f;
				tB = 0f;
				return false;
			}
			float2 dc = b1 - a1;
			tA = (dc.x * db.y - dc.y * db.x) / det;
			tB = (dc.x * da.y - dc.y * da.x) / det;
			return true;
		}

		// --- ITrajectory implementation ---

		public Vector3 Position(float t)
		{
			return MathUtils.Position(Curve, t);
		}

		public Vector3 Tangent(float t)
		{
			return MathUtils.Tangent(Curve, t);
		}

		public BezierTrajectory Cut(float t0, float t1) =>
			new BezierTrajectory(
				MathUtils.Cut(Curve, new float2(t0, t1)), StartT, EndT);
		ITrajectory ITrajectory.Cut(float t0, float t1) => Cut(t0, t1);

		public void Divide(
			out ITrajectory trajectory1, out ITrajectory trajectory2)
		{
			MathUtils.Divide(Curve, out var left, out var right, 0.5f);
			trajectory1 = new BezierTrajectory(left, StartT, EndT);
			trajectory2 = new BezierTrajectory(right, StartT, EndT);
		}

		public float Travel(float distance)
		{
			if (distance <= 0f) return 0f;
			var t = new Bounds1(0f, 1f);
			return MathUtils.ClampLength(Curve, ref t, ref distance)
				? t.max : 1f;
		}

		public float Travel(float start, float distance)
		{
			if (start >= 1f) return 1f;
			var cut = MathUtils.Cut(Curve, new float2(start, 1f));
			if (distance <= 0f) return start;
			var t = new Bounds1(0f, 1f);
			if (MathUtils.ClampLength(cut, ref t, ref distance))
				return start + t.max * (1f - start);
			return 1f;
		}

		public float Distance(float from = 0f, float to = 1f)
		{
			return MathUtils.Length(Curve, new Bounds1(from, to));
		}

		public BezierTrajectory Invert() =>
			new BezierTrajectory(
				MathUtils.Invert(Curve), _length,
				Magnitude, DeltaAngle, -Direction,
				EndDirection, StartDirection, EndT, StartT);
		ITrajectory ITrajectory.Invert() => Invert();

		public Bezier4x3 ToBezier() => Curve;

		public float ClosestPoint(
			Vector3 position, out Vector3 closestPos, out Vector3 closestDir)
		{
			MathUtils.Distance(Curve, position, out float t);
			closestPos = Position(t);
			closestDir = math.normalizesafe(Tangent(t));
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
			MathUtils.Distance(Curve, ray, out float2 t);
			trajectoryT = t.x;
			rayT = t.y;
			position = Position(trajectoryT);
			return MathUtils.Position(ray, rayT);
		}

		public float GetLength(float minAngleDelta, int depth)
		{
			return GetLengthRecursive(Curve, minAngleDelta, depth);
		}

		private static float GetLengthRecursive(
			Bezier4x3 curve, float minAngleDelta, int depth)
		{
			var startDir = math.normalizesafe(
				MathUtils.StartTangent(curve));
			var endDir = math.normalizesafe(
				MathUtils.EndTangent(curve));
			var angle = math.degrees(math.acos(
				math.clamp(math.dot(startDir, endDir), -1f, 1f)));

			if (depth <= 0 || angle < minAngleDelta)
				return math.distance(curve.a, curve.d);

			MathUtils.Divide(curve, out var left, out var right, 0.5f);
			return GetLengthRecursive(left, minAngleDelta, depth - 1)
				+ GetLengthRecursive(right, minAngleDelta, depth - 1);
		}

		// --- Transform methods ---

		public BezierTrajectory Shift(float start, float end)
		{
			var startNormal =
				((float3)StartDirection).MakeFlatNormalized().Turn90(true);
			var endNormal =
				((float3)EndDirection).MakeFlatNormalized().Turn90(false);
			return new BezierTrajectory(
				(Vector3)((float3)StartPosition + startNormal * start),
				StartDirection,
				(Vector3)((float3)EndPosition + endNormal * end),
				EndDirection,
				new Data(StartT, EndT));
		}

		public BezierTrajectory Elevate(float height)
		{
			var up = new float3(0f, height, 0f);
			var curve = Curve;
			curve.a += up;
			curve.b += up;
			curve.c += up;
			curve.d += up;
			return new BezierTrajectory(curve, StartT, EndT);
		}
		ITrajectory ITrajectory.Shift(float start, float end) =>
			Shift(start, end);
		ITrajectory ITrajectory.Elevate(float height) =>
			Elevate(height);

		// --- Operators ---

		public static implicit operator Bezier4x3(
			BezierTrajectory trajectory) => trajectory.Curve;
		public static explicit operator BezierTrajectory(
			Bezier4x3 curve) => new BezierTrajectory(curve, null, null);

		public override bool Equals(object obj) =>
			obj is BezierTrajectory trajectory && Equals(trajectory);

		public bool Equals(BezierTrajectory other) =>
			math.all(Curve.a == other.Curve.a) &&
			math.all(Curve.b == other.Curve.b) &&
			math.all(Curve.c == other.Curve.c) &&
			math.all(Curve.d == other.Curve.d);

		public bool Equals(ITrajectory other) =>
			other is BezierTrajectory bezier && Equals(bezier);

		public static bool operator ==(
			BezierTrajectory first, BezierTrajectory second) =>
			first.Equals(second);
		public static bool operator !=(
			BezierTrajectory first, BezierTrajectory second) =>
			!first.Equals(second);

		public override int GetHashCode() => Curve.GetHashCode();

		public override string ToString() =>
			$"Bezier: {StartPosition} - {EndPosition}";

		// --- Data struct ---

		public struct Data
		{
			public static Data Default =>
				new Data(null, null, true, false);

			public float startStraightT;
			public float endStraightT;

			public float startCurveT;
			public float endCurveT;

			public bool normalize;
			public bool forceStraight;

			public Data(bool normalize, bool smoothStart,
				bool smoothEnd, bool forceStraight = false)
			{
				startStraightT = smoothStart ? curveT : straightT;
				endStraightT = smoothEnd ? curveT : straightT;
				startCurveT = curveT;
				endCurveT = curveT;
				this.normalize = normalize;
				this.forceStraight = forceStraight;
			}

			public Data(float? startT = curveT, float? endT = curveT,
				bool normalize = true, bool forceStraight = false)
			{
				startStraightT = startT ?? straightT;
				endStraightT = endT ?? straightT;
				startCurveT = startT ?? curveT;
				endCurveT = endT ?? curveT;
				this.normalize = normalize;
				this.forceStraight = forceStraight;
			}

			public Data(float? startStraightT, float? endStraightT,
				float? startCurveT, float? endCurveT,
				bool normalize = true, bool forceStraight = false)
			{
				this.startStraightT = startStraightT ?? straightT;
				this.endStraightT = endStraightT ?? straightT;
				this.startCurveT = startCurveT ?? curveT;
				this.endCurveT = endCurveT ?? curveT;
				this.normalize = normalize;
				this.forceStraight = forceStraight;
			}
		}
	}
}
