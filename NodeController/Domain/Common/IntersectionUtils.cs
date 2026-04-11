namespace NodeController.Domain.Common {
	using Colossal.Mathematics;
	using Unity.Mathematics;

	public static class IntersectionUtils
	{
		private const float MinLength = 0.5f;
		private const int MaxParts = 10;
		private const int MaxDepth = 8;

		public static bool Intersect(
			Bezier4x3 bezier, float3 lineA, float3 lineB,
			out float bezierT, out float lineT,
			bool lineUnlimited = false)
		{
			if (!lineUnlimited)
			{
				var b2d = new Bezier4x2(
					bezier.a.xz, bezier.b.xz,
					bezier.c.xz, bezier.d.xz);
				if (MathUtils.Intersect(b2d,
					new Line2.Segment(lineA.xz, lineB.xz),
					out float2 t, MaxDepth))
				{
					bezierT = t.x;
					lineT = t.y;
					return true;
				}
				bezierT = 0f;
				lineT = 0f;
				return false;
			}
			bezierT = 0f;
			lineT = 0f;
			return IntersectRecursive(
				bezier, lineA.xz, lineB.xz, lineUnlimited,
				0f, 1f, 0,
				ref bezierT, ref lineT);
		}

		private static bool IntersectRecursive(
			Bezier4x3 bezier, float2 la, float2 lb,
			bool lineUnlimited,
			float tStart, float tEnd, int depth,
			ref float bezierT, ref float lineT)
		{
			float range = tEnd - tStart;

			var startPos = MathUtils.Position(bezier, tStart);
			var endPos = MathUtils.Position(bezier, tEnd);
			float arcLen = math.distance(startPos.xz, endPos.xz);

			int parts = math.min(
				(int)math.ceil(arcLen / MinLength), MaxParts);
			if (parts < 1) parts = 1;

			if (parts == 1 || depth >= MaxDepth)
			{
				var sa = MathUtils.Position(bezier, tStart).xz;
				var sb = MathUtils.Position(bezier, tEnd).xz;

				if (Line2Intersect(sa, sb, la, lb,
					out float segT, out float lnT))
				{
					if (segT >= 0f && segT <= 1f
						&& (lineUnlimited || (lnT >= 0f && lnT <= 1f)))
					{
						bezierT = tStart + range * segT;
						lineT = lnT;
						return true;
					}
				}
				return false;
			}

			for (int i = 0; i < parts; i++)
			{
				float subStart = tStart + range * i / parts;
				float subEnd = tStart + range * (i + 1) / parts;

				var sa = MathUtils.Position(bezier, subStart).xz;
				var sb = MathUtils.Position(bezier, subEnd).xz;

				if (Line2Intersect(sa, sb, la, lb,
					out float segT, out float lnT))
				{
					if (segT >= -0.1f && segT <= 1.1f
						&& (lineUnlimited
							|| (lnT >= -0.1f && lnT <= 1.1f)))
					{
						if (IntersectRecursive(
							bezier, la, lb, lineUnlimited,
							subStart, subEnd, depth + 1,
							ref bezierT, ref lineT))
						{
							return true;
						}
					}
				}
			}

			return false;
		}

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

		public static bool Intersect(
			BezierTrajectory bezier, StraightTrajectory line,
			out float bezierT, out float lineT)
		{
			return Intersect(bezier.Curve, (float3)line.A, (float3)line.B,
				out bezierT, out lineT);
		}

		public static bool IntersectRay(
			Bezier4x3 bezier, float3 lineA, float3 lineB,
			out float bezierT, out float lineT)
		{
			return Intersect(bezier, lineA, lineB,
				out bezierT, out lineT, lineUnlimited: true);
		}

		public static bool Intersect(
			ITrajectory trajectory, StraightTrajectory line,
			out float trajectoryT, out float lineT)
		{
			trajectoryT = 0f;
			lineT = 0f;

			if (trajectory is BezierTrajectory bezier)
				return Intersect(bezier, line, out trajectoryT, out lineT);

			if (trajectory is CombinedTrajectory combined)
			{
				float bestDist = float.MaxValue;
				bool found = false;

				float prevPart = 0f;
				for (int i = 0; i < combined.Count; i++)
				{
					var sub = combined[i];
					if (sub is BezierTrajectory subBezier)
					{
						if (Intersect(subBezier, line,
							out var subT, out var subLineT))
						{
							float partStart = prevPart;
							float partLen = combined.Parts[i] - partStart;
							float globalT = partStart + subT * partLen;

							var pos = (float3)sub.Position(subT);
							var lineMid = ((float3)line.A + (float3)line.B)
								* 0.5f;
							var dist = math.distancesq(pos.xz, lineMid.xz);
							if (dist < bestDist)
							{
								bestDist = dist;
								trajectoryT = globalT;
								lineT = subLineT;
								found = true;
							}
						}
					}
					prevPart = combined.Parts[i];
				}
				return found;
			}

			return false;
		}

		public static bool IntersectRay(
			ITrajectory trajectory, float3 lineA, float3 lineB,
			out float trajectoryT, out float lineT)
		{
			trajectoryT = 0f;
			lineT = 0f;

			if (trajectory is BezierTrajectory bezier)
				return IntersectRay(bezier.Curve, lineA, lineB,
					out trajectoryT, out lineT);

			if (trajectory is CombinedTrajectory combined)
			{
				float bestDist = float.MaxValue;
				bool found = false;

				float prevPart = 0f;
				for (int i = 0; i < combined.Count; i++)
				{
					var sub = combined[i];
					if (sub is BezierTrajectory subBezier)
					{
						if (IntersectRay(subBezier.Curve,
							lineA, lineB,
							out var subT, out var subLineT))
						{
							float partStart = prevPart;
							float partLen = combined.Parts[i] - partStart;
							float globalT = partStart + subT * partLen;

							var pos = (float3)sub.Position(subT);
							var dist = math.distancesq(
								pos.xz, lineA.xz);
							if (dist < bestDist)
							{
								bestDist = dist;
								trajectoryT = globalT;
								lineT = subLineT;
								found = true;
							}
						}
					}
					prevPart = combined.Parts[i];
				}
				return found;
			}

			return false;
		}

	}
}
