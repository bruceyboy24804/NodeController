namespace NodeController.Domain.Common {
	using System.Collections.Generic;
	using System.Linq;
	using System;
	using Colossal.Mathematics;
	using Unity.Mathematics;
	using UnityEngine;

	public readonly struct Intersection
	{
		public static float DeltaAngle = 5f;
		public static float MaxLength = 1f;
		public static float MinLength = 0.5f;

		public static ComponentComparer FirstComparer { get; } =
			new ComponentComparer(true, true);
		public static ComponentComparer SecondComparer { get; } =
			new ComponentComparer(false, true);
		public static ComponentComparer FirstApproxComparer { get; } =
			new ComponentComparer(true, false);
		public static ComponentComparer SecondApproxComparer { get; } =
			new ComponentComparer(false, false);

		public static Intersection NotIntersect =>
			new Intersection(false, default, default);

		public readonly ITrajectory First;
		public readonly ITrajectory Second;
		public readonly float FirstT;
		public readonly float SecondT;
		public readonly bool IsIntersect;
		public readonly bool Inverted;

		private Intersection(
			bool isIntersect, float firstT, float secondT,
			ITrajectory first = default, ITrajectory second = default,
			bool inverted = false)
		{
			this.IsIntersect = isIntersect;
			this.FirstT = firstT;
			this.SecondT = secondT;
			this.First = first;
			this.Second = second;
			this.Inverted = inverted;
		}

		public Intersection(
			float firstT, float secondT,
			ITrajectory first = default, ITrajectory second = default)
		{
			this.IsIntersect = true;
			this.FirstT = firstT;
			this.SecondT = secondT;
			this.First = first;
			this.Second = second;
			this.Inverted = false;
		}

		public Intersection GetReverse() =>
			!IsIntersect ? this :
			new Intersection(IsIntersect, SecondT, FirstT,
				Second, First, inverted: !Inverted);


		public static Intersection CalculateSingle(
			ITrajectory firstTrajectory, ITrajectory secondTrajectory)
		{
			var result = Calculate(firstTrajectory, secondTrajectory);
			return result.Count > 0 ? result[0] : NotIntersect;
		}

		public static bool CalculateSingle(
			ITrajectory firstTrajectory, ITrajectory secondTrajectory,
			out float firstT, out float secondT)
		{
			var result = Calculate(firstTrajectory, secondTrajectory);
			if (result.Count > 0)
			{
				firstT = result[0].FirstT;
				secondT = result[0].SecondT;
				return true;
			}
			else
			{
				firstT = 0f;
				secondT = 0f;
				return false;
			}
		}

		public static bool Intersect(
			ITrajectory firstTrajectory, ITrajectory secondTrajectory) =>
			Calculate(firstTrajectory, secondTrajectory).Any();

		public static List<Intersection> Calculate(
			ITrajectory firstTrajectory, ITrajectory secondTrajectory)
		{
			var result = new List<Intersection>();

			if (firstTrajectory.TrajectoryType == TrajectoryType.Line)
			{
				var firstStraight = (StraightTrajectory)firstTrajectory;
				if (secondTrajectory.TrajectoryType == TrajectoryType.Line)
				{
					var secondStraight = (StraightTrajectory)secondTrajectory;
					IntersectStraightWithStraight(
						result, in firstStraight, in secondStraight);
				}
				else
				{
					IntersectITrajectoryWithStraight(
						result, in firstStraight, secondTrajectory,
						false, SplitData.Default);
				}
			}
			else
			{
				if (secondTrajectory.TrajectoryType == TrajectoryType.Line)
				{
					var secondStraight = (StraightTrajectory)secondTrajectory;
					IntersectITrajectoryWithStraight(
						result, in secondStraight, firstTrajectory,
						true, SplitData.Default);
				}
				else
				{
					IntersectITrajectoryWithITrajectory(
						result, firstTrajectory, secondTrajectory,
						SplitData.Default, SplitData.Default);
				}
			}

			return result;
		}

		public static List<Intersection> Calculate(
			ITrajectory trajectory,
			IEnumerable<ITrajectory> otherTrajectories,
			bool onlyIntersect = false) =>
			otherTrajectories
				.SelectMany(t => Calculate(trajectory, t))
				.Where(i => !onlyIntersect || i.IsIntersect)
				.ToList();


		public static void IntersectStraightWithStraight(
			List<Intersection> results,
			in StraightTrajectory first, in StraightTrajectory second)
		{
			if (Line2Intersect(
				XZ(first.StartPosition), XZ(first.EndPosition),
				XZ(second.StartPosition), XZ(second.EndPosition),
				out float firstT, out float secondT))
			{
				if (IsCorrectT(in first, firstT) &&
					IsCorrectT(in second, secondT))
				{
					results.Add(new Intersection(
						firstT, secondT, first, second));
				}
			}
		}

		public static Intersection GetIntersection(
			in StraightTrajectory first, in StraightTrajectory second)
		{
			if (Line2Intersect(
				XZ(first.StartPosition), XZ(first.EndPosition),
				XZ(second.StartPosition), XZ(second.EndPosition),
				out float firstT, out float secondT))
			{
				if (IsCorrectT(in first, firstT) &&
					IsCorrectT(in second, secondT))
					return new Intersection(firstT, secondT, first, second);
				else
					return NotIntersect;
			}
			else
				return NotIntersect;
		}


		private static IntersectResult IntersectITrajectoryWithITrajectory(
			List<Intersection> results,
			ITrajectory first, ITrajectory second,
			SplitData firstData, SplitData secondData)
		{
			var firstPoints = CalcTrajectoryParts(
				first, firstData, out int firstParts);
			var secondPoints = CalcTrajectoryParts(
				second, secondData, out int secondParts);
			var result = new IntersectResult();

			if (firstParts == 1 && secondParts == 1)
			{
				if (IntersectSections(
					firstPoints[0].Pos, firstPoints[1].Pos,
					secondPoints[0].Pos, secondPoints[1].Pos,
					out float firstT, out float secondT))
				{
					firstT = (1f / firstData.Total) *
						(firstData.Index + firstData.Merge * firstT);
					secondT = (1f / secondData.Total) *
						(secondData.Index + secondData.Merge * secondT);
					results.Add(new Intersection(
						firstT, secondT, first, second));
					return IntersectResult.Positive;
				}
				result.Add(firstT, secondT);
			}
			else
			{
				for (var i = 0; i < firstParts; i += 1)
				{
					for (var j = 0; j < secondParts; j += 1)
					{
						if (IntersectSections(
							firstPoints[i].Pos, firstPoints[i + 1].Pos,
							secondPoints[j].Pos, secondPoints[j + 1].Pos,
							out float firstT, out float secondT))
						{
							var nextFirstData = GetNext(
								firstData, i, firstParts, firstT);
							var nextSecondData = GetNext(
								secondData, j, secondParts, secondT);

							var nextResult =
								IntersectITrajectoryWithITrajectory(
									results, first, second,
									nextFirstData, nextSecondData);
							if (nextResult.IsIntersect)
								return IntersectResult.Positive;

							var needI = NeedCheck(
								nextResult.FirstDir, i, firstParts,
								out var nextI);
							var needJ = NeedCheck(
								nextResult.SecondDir, j, secondParts,
								out var nextJ);
							if (!needI && !needJ)
								continue;

							nextFirstData = GetNext(
								firstData, nextI, firstParts, firstT);
							nextSecondData = GetNext(
								secondData, nextJ, secondParts, secondT);

							nextResult =
								IntersectITrajectoryWithITrajectory(
									results, first, second,
									nextFirstData, nextSecondData);
							if (nextResult.IsIntersect)
								return IntersectResult.Positive;
						}
						result.Add(firstT, secondT);
					}
				}
			}

			return result;

			static SplitData GetNext(
				SplitData data, int i, int count, float t)
			{
				if (count == 1)
					return data;

				if (t < 0.1f && i > 0)
				{
					return new SplitData(
						(data.Index * count / data.Merge + i) * 2 - 1,
						(data.Total * count / data.Merge) * 2, 2);
				}
				else if (t > 0.9f && i < count - 1)
				{
					return new SplitData(
						(data.Index * count / data.Merge + i) * 2 + 1,
						(data.Total * count / data.Merge) * 2, 2);
				}
				else
				{
					return new SplitData(
						data.Index * count / data.Merge + i,
						data.Total * count / data.Merge, 1);
				}
			}

			static bool IntersectSections(
				Vector3 a, Vector3 b, Vector3 c, Vector3 d,
				out float p, out float q)
			{
				if (Line2Intersect(XZ(a), XZ(b), XZ(c), XZ(d),
					out p, out q))
				{
					if (IsCorrectT(p) && IsCorrectT(q))
					{
						var da = math.normalizesafe(XZ(b) - XZ(a));
						var db = math.normalizesafe(XZ(d) - XZ(c));
						var dot = math.dot(da, db);
						if (!Mathf.Approximately(Mathf.Abs(dot), 1f))
							return true;
					}
				}
				return false;
			}

			static bool NeedCheck(
				IntersectionDirection dir, int i, int count,
				out int nextI)
			{
				if (dir == IntersectionDirection.Before && i > 0)
				{
					nextI = i - 1;
					return true;
				}
				else if (dir == IntersectionDirection.After &&
					i < count - 1)
				{
					nextI = i + 1;
					return true;
				}
				else
				{
					nextI = i;
					return false;
				}
			}
		}


		private static void IntersectITrajectoryWithStraight(
			List<Intersection> results, in StraightTrajectory line,
			ITrajectory trajectory, bool invert, SplitData data)
		{
			var points = CalcTrajectoryParts(
				trajectory, data, out int parts);

			if (parts > 1)
			{
				for (var i = 0; i < parts; i += 1)
				{
					if (IntersectSectionAndRay(
						in line, points[i].Pos, points[i + 1].Pos,
						out _, out _))
					{
						var nextData = new SplitData(
							data.Index * parts + i,
							data.Total * parts);
						IntersectITrajectoryWithStraight(
							results, in line, trajectory,
							invert, nextData);
					}
				}
			}
			else if (parts == 1 && IntersectSectionAndRay(
				in line, points[0].Pos, points[1].Pos,
				out float firstT, out float secondT))
			{
				secondT = 1f / data.Total * (data.Index + secondT);
				if (!invert)
					results.Add(new Intersection(
						firstT, secondT, line, trajectory));
				else
					results.Add(new Intersection(
						secondT, firstT, trajectory, line));
			}

			static bool IntersectSectionAndRay(
				in StraightTrajectory line,
				Vector3 start, Vector3 end,
				out float p, out float q)
			{
				return Line2Intersect(
					XZ(line.StartPosition), XZ(line.EndPosition),
					XZ(start), XZ(end), out p, out q) &&
					IsCorrectT(in line, p) && IsCorrectT(q);
			}
		}


		private static TrajectoryPoint[] CalcTrajectoryParts(
			ITrajectory trajectory, SplitData data, out int parts)
		{
			var startT = 1f / data.Total * data.Index;
			var endT = 1f / data.Total * (data.Index + data.Merge);

			var start = trajectory.Position(startT);
			var end = trajectory.Position(endT);
			var middle = trajectory.Position((startT + endT) * 0.5f);

			var length = Mathf.Max(
				((Vector3)(middle - start)).magnitude +
				((Vector3)(end - middle)).magnitude, 0f);
			parts = Math.Min(
				Mathf.CeilToInt(length / MinLength), 10);
			if (parts > data.Merge)
				parts = parts / data.Merge * data.Merge;

			var points = new TrajectoryPoint[parts + 1];
			points[0] = new TrajectoryPoint(start, startT);
			points[parts] = new TrajectoryPoint(end, endT);

			for (var i = 1; i < parts; i += 1)
			{
				var t = startT +
					1f / (parts * data.Total / data.Merge) * i;
				points[i] = new TrajectoryPoint(
					trajectory.Position(t), t);
			}

			return points;
		}

		public static bool IsCorrectT(float t) =>
			0f <= t && t <= 1f;

		public static bool IsCorrectT(
			in StraightTrajectory line, float t) =>
			(line.StartLimited ? 0f : float.MinValue) <= t &&
			t <= (line.EndLimited ? 1f : float.MaxValue);

		private static float2 XZ(Vector3 v) => new float2(v.x, v.z);

		private static Vector3 Turn90(Vector3 v, bool clockwise) =>
			clockwise
				? new Vector3(v.z, v.y, -v.x)
				: new Vector3(-v.z, v.y, v.x);

		private static bool Line2Intersect(
			float2 a1, float2 a2, float2 b1, float2 b2,
			out float tA, out float tB)
		{
			bool result = MathUtils.Intersect(
				new Line2(a1, a2), new Line2(b1, b2), out float2 t);
			tA = t.x;
			tB = t.y;
			return result;
		}


		public static bool CanIntersect(
			Rect limits, in StraightTrajectory line, out Side side)
		{
			var dir = Turn90(line.Direction, true);
			var pos = line.StartPosition;

			side = GetSide(pos.x, pos.z, dir.x, dir.z,
				limits.xMin, limits.yMin);

			if (GetSide(pos.x, pos.z, dir.x, dir.z,
				limits.xMin, limits.yMax) != side)
				return true;
			if (GetSide(pos.x, pos.z, dir.x, dir.z,
				limits.xMax, limits.yMin) != side)
				return true;
			if (GetSide(pos.x, pos.z, dir.x, dir.z,
				limits.xMax, limits.yMax) != side)
				return true;
			return false;
		}

		public static bool CanIntersect(
			Vector3[] points, in StraightTrajectory line,
			out Side side)
		{
			var dir = Turn90(line.Direction, true);
			var pos = line.StartPosition;

			if (points.Length == 0)
			{
				side = default;
				return false;
			}

			side = GetSide(pos.x, pos.z, dir.x, dir.z,
				points[0].x, points[0].z);
			for (var i = 1; i < points.Length; i += 1)
			{
				if (GetSide(pos.x, pos.z, dir.x, dir.z,
					points[i].x, points[i].z) != side)
					return true;
			}
			return false;
		}

		public static bool CanIntersect(
			BezierTrajectory bezier, in StraightTrajectory line,
			out Side side)
		{
			var dir = Turn90(line.Direction, true);
			var pos = line.StartPosition;
			var curve = bezier.Curve;

			side = GetSide(pos.x, pos.z, dir.x, dir.z,
				curve.a.x, curve.a.z);
			if (GetSide(pos.x, pos.z, dir.x, dir.z,
				curve.b.x, curve.b.z) != side)
				return true;
			if (GetSide(pos.x, pos.z, dir.x, dir.z,
				curve.c.x, curve.c.z) != side)
				return true;
			if (GetSide(pos.x, pos.z, dir.x, dir.z,
				curve.d.x, curve.d.z) != side)
				return true;
			return false;
		}

		public static Side GetSide(
			float posX, float posZ, float dirX, float dirZ,
			float pointX, float pointZ) =>
			dirX * (pointX - posX) + dirZ * (pointZ - posZ) >= 0
				? Side.Right : Side.Left;

		public static Side GetSide(
			Vector3 direction, Vector3 toCheck) =>
			direction.z * toCheck.x - direction.x * toCheck.z >= 0
				? Side.Right : Side.Left;


		public override string ToString() =>
			IsIntersect
				? $"{FirstT:0.###} ÷ {SecondT:0.###}"
				: "Not intersect";

		public static bool operator ==(Intersection a, Intersection b) =>
			a.FirstT == b.FirstT && a.SecondT == b.SecondT;

		public static bool operator !=(Intersection a, Intersection b) =>
			a.FirstT != b.FirstT || a.SecondT != b.SecondT;

		public override bool Equals(object obj) =>
			obj is Intersection other && this == other;

		public override int GetHashCode() =>
			FirstT.GetHashCode() ^ SecondT.GetHashCode();


		public enum Side { Left, Right }

		[Flags]
		private enum IntersectionDirection
		{
			None = 0,
			Before = 1,
			Middle = 2,
			After = 4,
		}

		private readonly struct SplitData
		{
			public static SplitData Default =
				new SplitData(0, 1, 1);

			public readonly int Index;
			public readonly int Total;
			public readonly int Merge;

			public SplitData(int index, int total, int merge = 1)
			{
				this.Index = index;
				this.Total = total;
				this.Merge = merge;
			}
		}

		private struct IntersectResult
		{
			public static IntersectResult Positive =
				new IntersectResult()
				{
					FirstDir = IntersectionDirection.Middle,
					SecondDir = IntersectionDirection.Middle
				};

			public IntersectionDirection FirstDir;
			public IntersectionDirection SecondDir;

			public bool IsIntersect =>
				FirstDir == IntersectionDirection.Middle &&
				SecondDir == IntersectionDirection.Middle;

			public void Add(float firstT, float secondT)
			{
				FirstDir |= GetDirection(firstT);
				SecondDir |= GetDirection(secondT);
			}

			private IntersectionDirection GetDirection(float t)
			{
				if (t < 0f)
					return IntersectionDirection.Before;
				else if (t > 1f)
					return IntersectionDirection.After;
				else
					return IntersectionDirection.Middle;
			}
		}

		private readonly struct TrajectoryPoint
		{
			public readonly Vector3 Pos;
			public readonly float T;

			public TrajectoryPoint(Vector3 pos, float t)
			{
				this.Pos = pos;
				this.T = t;
			}
		}

		public class ComponentComparer : IComparer<Intersection>
		{
			private readonly bool _isFirst;
			private readonly bool _strict;

			public ComponentComparer(bool isFirst, bool strict)
			{
				this._isFirst = isFirst;
				this._strict = strict;
			}

			public int Compare(Intersection x, Intersection y)
			{
				if (_isFirst)
					return !_strict && Approximately(x.FirstT, y.FirstT)
						? 0 : x.FirstT.CompareTo(y.FirstT);
				else
					return !_strict && Approximately(x.SecondT, y.SecondT)
						? 0 : x.SecondT.CompareTo(y.SecondT);
			}

			private bool Approximately(float a, float b) =>
				Mathf.Abs(b - a) <
					0.001f * Mathf.Max(Mathf.Abs(a), Mathf.Abs(b));
		}
	}

	public struct IntersectionPair
	{
		public Intersection From;
		public Intersection To;

		public bool Inverted { get; private set; }

		public IntersectionPair Reverse =>
			new IntersectionPair(To, From) { Inverted = !Inverted };

		public IntersectionPair(Intersection from, Intersection to)
		{
			this.From = from;
			this.To = to;
			Inverted = false;
		}

		public bool Contain(Intersection intersection) =>
			From == intersection || To == intersection;

		public Intersection GetOther(Intersection intersection)
		{
			if (intersection == From)
				return To;
			else if (intersection == To)
				return From;
			else
				return Intersection.NotIntersect;
		}

		public override string ToString() =>
			$"{From.SecondT:0.###} ÷ " +
			$"[{From.FirstT:0.###} ÷ {To.FirstT:0.###}] ÷ " +
			$"{To.SecondT:0.###}";
	}
}
