namespace NodeController.Domain.Common {
	using System.Collections.Generic;
	using System.Collections;
	using System.Linq;
	using System;
	using Colossal.Mathematics;
	using Unity.Mathematics;
	using UnityEngine;

	/// <summary>
	/// A trajectory composed of multiple sub-trajectories joined end-to-end.
	/// Parts array stores the normalized t start-positions for each
	/// sub-trajectory (CS1 convention: parts[0]=0, parts[1]=len0/total, ...).
	/// </summary>
	public struct CombinedTrajectory : ITrajectory,
		IEnumerable<ITrajectory>
	{
		public TrajectoryType TrajectoryType => TrajectoryType.Combined;
		private ITrajectory[] Trajectories { get; }

		private float? _length;
		private float[] _parts;

		public int Count => Trajectories?.Length ?? 0;
		public float Length
		{
			get
			{
				if (_length.HasValue) return _length.Value;
				var sum = 0f;
				if (Trajectories != null)
					for (int i = 0; i < Trajectories.Length; i++)
						sum += Trajectories[i].Length;
				_length = sum;
				return sum;
			}
		}

		public float[] Parts
		{
			get
			{
				if (_parts != null) return _parts;

				var totalLength = Length;
				var p = new float[Count];
				var sum = 0f;
				for (int i = 0; i < p.Length; i++)
				{
					p[i] = sum;
					sum += Trajectories[i].Length / totalLength;
				}
				_parts = p;
				return _parts;
			}
		}

		public ITrajectory this[int i] => Trajectories[i];

		public float Magnitude { get; }
		public float DeltaAngle { get; }
		public Vector3 Direction { get; }
		public Vector3 StartDirection { get; }
		public Vector3 EndDirection { get; }

		public Vector3 StartPosition => Trajectories != null
			&& Trajectories.Length > 0
			? Trajectories[0].StartPosition : Vector3.zero;

		public Vector3 EndPosition => Trajectories != null
			&& Trajectories.Length > 0
			? Trajectories[Trajectories.Length - 1].EndPosition
			: Vector3.zero;

		public bool IsZero
		{
			get
			{
				if (Trajectories == null) return true;
				for (int i = 0; i < Trajectories.Length; i++)
					if (!Trajectories[i].IsZero) return false;
				return true;
			}
		}

		private CombinedTrajectory(ITrajectory[] trajectories,
			float? length, float[] parts,
			float magnitude, float deltaAngle,
			Vector3 direction, Vector3 startDirection,
			Vector3 endDirection)
		{
			Trajectories = trajectories;
			_length = length;
			_parts = parts;
			Magnitude = magnitude;
			DeltaAngle = deltaAngle;
			Direction = direction;
			StartDirection = startDirection;
			EndDirection = endDirection;
		}

		public CombinedTrajectory(params ITrajectory[] trajectories)
		{
			Trajectories = trajectories
				?? throw new ArgumentException(
					"Trajectories are null",
					nameof(trajectories));

			if (Trajectories.Length == 0)
				throw new ArgumentException(
					"Trajectories are empty",
					nameof(trajectories));

			_length = null;
			_parts = null;

			var first = Trajectories[0];
			var last = Trajectories[Trajectories.Length - 1];
			Magnitude = (last.EndPosition - first.StartPosition).magnitude;
			DeltaAngle = 180f - Vector3.Angle(
				first.StartDirection, last.EndDirection);
			Direction = (last.EndPosition - first.StartPosition).normalized;
			StartDirection = first.StartDirection;
			EndDirection = last.EndDirection;
		}

		public CombinedTrajectory(IEnumerable<ITrajectory> trajectories)
			: this(trajectories.ToArray()) { }

		// --- IEnumerable ---

		public IEnumerator<ITrajectory> GetEnumerator() =>
			((IEnumerable<ITrajectory>)Trajectories).GetEnumerator();
		IEnumerator IEnumerable.GetEnumerator() =>
			Trajectories.GetEnumerator();

		// --- Index / Part helpers ---

		private int GetIndex(float t)
		{
			var p = Parts;
			for (int i = Count - 1; i >= 0; i--)
				if (t >= p[i]) return i;
			return 0;
		}

		public void GetBounds(int i, out float t0, out float t1)
		{
			t0 = Parts[i];
			t1 = i < Count - 1 ? Parts[i + 1] : 1f;
		}

		public float GetRelativeLength(int i) =>
			Trajectories[i].Length / Length;

		public float ToPartT(float t, out int i)
		{
			i = GetIndex(t);
			return ToPartT(i, t);
		}

		public float ToPartT(int i, float t)
		{
			return Mathf.Clamp01(t - Parts[i]) / GetRelativeLength(i);
		}

		public float FromPartT(int i, float t)
		{
			return Mathf.Clamp01(
				t * GetRelativeLength(i) + Parts[i]);
		}

		// --- ITrajectory implementation ---

		public Vector3 Position(float t)
		{
			var lt = ToPartT(t, out int i);
			return Trajectories[i].Position(lt);
		}

		public Vector3 Tangent(float t)
		{
			var lt = ToPartT(t, out int i);
			return Trajectories[i].Tangent(lt);
		}

		public ITrajectory Cut(float t0, float t1)
		{
			var minT = ToPartT(Mathf.Min(t0, t1), out var startI);
			var maxT = ToPartT(Mathf.Max(t0, t1), out var endI);

			if (startI == endI)
			{
				return t0 <= t1
					? Trajectories[startI].Cut(minT, maxT)
					: Trajectories[startI].Cut(maxT, minT);
			}

			var list = new List<ITrajectory>();
			if (t0 <= t1)
			{
				list.Add(Trajectories[startI].Cut(minT, 1f));
				for (int i = startI + 1; i < endI; i++)
					list.Add(Trajectories[i]);
				list.Add(Trajectories[endI].Cut(0f, maxT));
			}
			else
			{
				list.Add(Trajectories[endI].Cut(maxT, 0f));
				for (int i = endI - 1; i > startI; i--)
					list.Add(Trajectories[i].Invert());
				list.Add(Trajectories[startI].Cut(1f, minT));
			}

			if (list.Count == 0)
				list.Add(Trajectories[startI].Cut(minT, maxT));

			return new CombinedTrajectory(list);
		}
		ITrajectory ITrajectory.Cut(float t0, float t1) => Cut(t0, t1);

		public float Distance(float from = 0f, float to = 1f)
		{
			var fromLocal = ToPartT(from, out var startI);
			var toLocal = ToPartT(to, out var endI);

			if (startI == endI)
				return Trajectories[startI].Distance(fromLocal, toLocal);

			var dist = Trajectories[startI].Distance(fromLocal, 1f);
			for (int i = startI + 1; i < endI; i++)
				dist += Trajectories[i].Length;
			dist += Trajectories[endI].Distance(0f, toLocal);
			return dist;
		}

		public void Divide(
			out ITrajectory trajectory1, out ITrajectory trajectory2)
		{
			var firstHalf = new List<ITrajectory>();
			var secondHalf = new List<ITrajectory>();

			for (int i = 0; i < Count; i++)
			{
				GetBounds(i, out var bt0, out var bt1);
				if (bt1 <= 0.5f)
					firstHalf.Add(Trajectories[i]);
				else if (bt0 >= 0.5f)
					secondHalf.Add(Trajectories[i]);
				else
				{
					var t = (0.5f - bt0) / GetRelativeLength(i);
					firstHalf.Add(Trajectories[i].Cut(0f, t));
					secondHalf.Add(Trajectories[i].Cut(t, 1f));
				}
			}

			trajectory1 = firstHalf.Count == 1
				? firstHalf[0]
				: new CombinedTrajectory(firstHalf);
			trajectory2 = secondHalf.Count == 1
				? secondHalf[0]
				: new CombinedTrajectory(secondHalf);
		}

		public float Travel(float distance) => Travel(0f, distance);

		public float Travel(float start, float distance)
		{
			for (int i = 0; i < Count; i++)
			{
				var len = Trajectories[i].Length;
				if (len <= distance)
					distance -= len;
				else
					return FromPartT(i, Trajectories[i].Travel(distance));
			}
			return 1f;
		}

		public CombinedTrajectory Invert() =>
			new CombinedTrajectory(
				Trajectories.Select(t => t.Invert()).Reverse().ToArray(),
				_length,
				_parts?.Reverse().ToArray(),
				Magnitude, DeltaAngle,
				-Direction, EndDirection, StartDirection);
		ITrajectory ITrajectory.Invert() => Invert();

		public CombinedTrajectory Shift(float start, float end)
		{
			var list = new List<ITrajectory>();
			var p = Parts;
			for (int i = 0; i < p.Length; i++)
			{
				var startI = Mathf.Lerp(start, end, p[i]);
				var endI = Mathf.Lerp(start, end,
					i + 1 < p.Length ? p[i + 1] : 1f);
				list.Add(Trajectories[i].Shift(startI, endI));
			}
			return new CombinedTrajectory(list);
		}

		public CombinedTrajectory Elevate(float height)
		{
			return new CombinedTrajectory(
				Trajectories.Select(t => t.Elevate(height)));
		}
		ITrajectory ITrajectory.Shift(float start, float end) =>
			Shift(start, end);
		ITrajectory ITrajectory.Elevate(float height) =>
			Elevate(height);

		public Bezier4x3 ToBezier()
		{
			if (Trajectories == null || Trajectories.Length == 0)
				return default;
			if (Trajectories.Length == 1)
				return Trajectories[0].ToBezier();

			return new BezierTrajectory(
				StartPosition, StartDirection,
				EndPosition, EndDirection,
				new BezierTrajectory.Data(true, true, true)).Curve;
		}

		public float ClosestPoint(
			Vector3 position, out Vector3 closestPos,
			out Vector3 closestDir)
		{
			closestPos = Vector3.zero;
			closestDir = Vector3.forward;
			float bestDist = float.MaxValue;
			float bestT = 0f;

			if (Trajectories == null) return 0f;

			for (int i = 0; i < Trajectories.Length; i++)
			{
				var localT = Trajectories[i].ClosestPoint(
					position, out var pos, out var dir);
				var dist = (position - pos).magnitude;
				if (dist < bestDist)
				{
					bestDist = dist;
					closestPos = pos;
					closestDir = dir;
					bestT = FromPartT(i, localT);
				}
			}
			return bestT;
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
			closestT = ClosestPoint(
				hitPos, out position, out direction);
		}

		public Vector3 GetHitPosition(Line3.Segment ray,
			out float rayT, out float trajectoryT,
			out Vector3 position)
		{
			rayT = 1f;
			trajectoryT = 0f;
			position = default;
			var result = default(Vector3);
			var delta = float.MaxValue;

			for (int i = 0; i < Count; i++)
			{
				var thisResult = Trajectories[i].GetHitPosition(
					ray, out var thisRayT,
					out var thisTrajectoryT, out var thisPosition);
				var thisDelta =
					(thisResult - thisPosition).magnitude;
				if (thisDelta < delta)
				{
					delta = thisDelta;
					result = thisResult;
					rayT = thisRayT;
					trajectoryT = FromPartT(i, thisTrajectoryT);
					position = thisPosition;
				}
			}
			return result;
		}

		public float GetLength(float minAngleDelta, int depth)
		{
			if (Trajectories == null) return 0f;
			var sum = 0f;
			for (int i = 0; i < Trajectories.Length; i++)
				sum += Trajectories[i].GetLength(minAngleDelta, depth);
			return sum;
		}

		// --- Operators ---

		public override bool Equals(object obj) =>
			obj is CombinedTrajectory trajectory && Equals(trajectory);

		public bool Equals(CombinedTrajectory other)
		{
			if (Count != other.Count) return false;
			for (int i = 0; i < Count; i++)
				if (!this[i].Equals(other[i])) return false;
			return true;
		}

		public bool Equals(ITrajectory other) =>
			other is CombinedTrajectory combined && Equals(combined);

		public static bool operator ==(
			CombinedTrajectory first, CombinedTrajectory second) =>
			first.Equals(second);
		public static bool operator !=(
			CombinedTrajectory first, CombinedTrajectory second) =>
			!first.Equals(second);

		public override int GetHashCode() =>
			Trajectories?.GetHashCode() ?? 0;

		public override string ToString() =>
			string.Join("\n",
				Trajectories.Select(t => t.ToString()).ToArray());
	}
}
