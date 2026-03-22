using Colossal.Mathematics;
using Unity.Mathematics;

namespace NodeController.Domain.Common
{
	/// <summary>
	/// Slope utility methods adapted from NetworkTools' SlopeUtils.
	/// Provides accurate height sampling from 2D reference beziers
	/// using Newton-Raphson iteration for x→t parameter solving.
	/// </summary>
	public static class SlopeUtils
	{
		/// <summary>
		/// Gets the height at a given bezier parameter t.
		/// Use for uniformly-parameterized curves (linear slopes).
		/// </summary>
		public static float GetHeightAtCurvePosition(
			Bezier4x3 curve, float t)
		{
			return MathUtils.Position(curve, t).y;
		}

		/// <summary>
		/// Gets the height from a 2D height curve where
		/// x = path ratio (0-1) and y = height.
		/// Solves for the bezier parameter t where x(t) = pathRatio,
		/// then returns y(t). Use for non-uniformly parameterized
		/// curves (ease-in-out).
		/// </summary>
		public static float GetHeightAtPathRatio(
			Bezier4x3 curve, float pathRatio)
		{
			var t = FindParameterForPathRatio(curve, pathRatio);
			return MathUtils.Position(curve, t).y;
		}

		/// <summary>
		/// Gets the slope (dy/dx) from a 2D height curve at a
		/// given path ratio. Use to ensure tangent continuity
		/// at shared nodes between edges.
		/// </summary>
		public static float GetSlopeAtPathRatio(
			Bezier4x3 curve, float pathRatio)
		{
			var t = FindParameterForPathRatio(curve, pathRatio);
			var tangent = MathUtils.Tangent(curve, t);

			if (math.abs(tangent.x) < 0.0001f)
				return 0f;

			return tangent.y / tangent.x;
		}

		/// <summary>
		/// Finds the bezier parameter t where x(t) = pathRatio
		/// using Newton-Raphson iteration. Converges in ~3-4 steps.
		/// </summary>
		private static float FindParameterForPathRatio(
			Bezier4x3 curve, float pathRatio)
		{
			var t = pathRatio; // Initial guess

			// Newton-Raphson: t_new = t - f(t)/f'(t)
			// where f(t) = x(t) - pathRatio
			for (var i = 0; i < 8; i++)
			{
				var pos = MathUtils.Position(curve, t);
				var tangent = MathUtils.Tangent(curve, t);

				var error = pos.x - pathRatio;
				if (math.abs(error) < 0.0001f)
					break;

				if (math.abs(tangent.x) < 0.0001f)
					break;

				t -= error / tangent.x;
				t = math.clamp(t, 0f, 1f);
			}

			return t;
		}

		/// <summary>
		/// Applies calculated heights to a bezier curve, accounting
		/// for edge direction. Preserves XZ positions.
		/// </summary>
		/// <param name="bezier">Source bezier to modify</param>
		/// <param name="startHeight">Height at near node</param>
		/// <param name="ctrlStartHeight">Height at near control point</param>
		/// <param name="ctrlEndHeight">Height at far control point</param>
		/// <param name="endHeight">Height at far node</param>
		/// <param name="isStart">True if near node is the edge's
		/// start node (a/b side)</param>
		public static Bezier4x3 ApplyHeightsToBezier(
			in Bezier4x3 bezier,
			float startHeight,
			float ctrlStartHeight,
			float ctrlEndHeight,
			float endHeight,
			bool isStart)
		{
			var result = bezier;

			if (isStart)
			{
				result.a.y = startHeight;
				result.b.y = ctrlStartHeight;
				result.c.y = ctrlEndHeight;
				result.d.y = endHeight;
			}
			else
			{
				result.d.y = startHeight;
				result.c.y = ctrlStartHeight;
				result.b.y = ctrlEndHeight;
				result.a.y = endHeight;
			}

			return result;
		}

		/// <summary>
		/// Builds a 2D reference bezier for linear slope.
		/// x = path ratio (0-1), y = height.
		/// Control points at 1/3 and 2/3 for uniform sampling.
		/// </summary>
		public static Bezier4x3 BuildLinearReferenceBezier(
			float startHeight, float endHeight)
		{
			var a = new float3(0f, startHeight, 0f);
			var b = new float3(1f / 3f, 
				math.lerp(startHeight, endHeight, 1f / 3f), 0f);
			var c = new float3(2f / 3f, 
				math.lerp(startHeight, endHeight, 2f / 3f), 0f);
			var d = new float3(1f, endHeight, 0f);
			return new Bezier4x3(a, b, c, d);
		}

		/// <summary>
		/// Builds a 2D reference bezier for ease-in-out slope.
		/// x = path ratio (0-1), y = height.
		/// b at (easeIn, startH) creates flat tangent at start.
		/// c at (1-easeOut, endH) creates flat tangent at end.
		/// </summary>
		public static Bezier4x3 BuildEaseInOutReferenceBezier(
			float startHeight, float endHeight,
			float easeInLength, float easeOutLength)
		{
			var a = new float3(0f, startHeight, 0f);
			var b = new float3(easeInLength, startHeight, 0f);
			var c = new float3(1f - easeOutLength, endHeight, 0f);
			var d = new float3(1f, endHeight, 0f);
			return new Bezier4x3(a, b, c, d);
		}

		/// <summary>
		/// Builds a 2D reference bezier that continuously blends
		/// between linear and ease-in-out based on a smoothness
		/// parameter. At smoothness=0 the curve is linear (constant
		/// grade). At smoothness=1 the curve has maximum easing
		/// (flat tangents at both ends, S-curve transition).
		/// Intermediate values give partial easing.
		/// </summary>
		/// <param name="startHeight">Height at path start</param>
		/// <param name="endHeight">Height at path end</param>
		/// <param name="smoothness">0 = linear, 1 = full ease</param>
		/// <param name="easeMax">Maximum ease length (e.g. 0.4)
		/// </param>
		public static Bezier4x3 BuildSmoothedReferenceBezier(
			float startHeight, float endHeight,
			float smoothness, float easeMax = 0.4f)
		{
			smoothness = math.saturate(smoothness);

			var a = new float3(0f, startHeight, 0f);
			var d = new float3(1f, endHeight, 0f);

			// Linear control points (constant grade)
			var linB = new float3(1f / 3f,
				math.lerp(startHeight, endHeight, 1f / 3f), 0f);
			var linC = new float3(2f / 3f,
				math.lerp(startHeight, endHeight, 2f / 3f), 0f);

			// Ease control points (flat tangents at ends)
			var easeB = new float3(easeMax, startHeight, 0f);
			var easeC = new float3(1f - easeMax, endHeight, 0f);

			// Blend between linear and ease
			var b = math.lerp(linB, easeB, smoothness);
			var c = math.lerp(linC, easeC, smoothness);

			return new Bezier4x3(a, b, c, d);
		}
	}
}
