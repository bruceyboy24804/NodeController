namespace NodeController.Domain.Common {
	using NodeController.Domain.Components;
	using Unity.Mathematics;

	/// <summary>
	/// Sign convention for track twist: positive degrees raise the left side,
	/// looking along the edge's own direction, at both ends of the edge.
	/// </summary>
	public static class TwistMath
	{
		public static float Sample(NcTwist twist, float t)
			=> math.lerp(twist.MStartTwist, twist.MEndTwist, t);

		/// <param name="lateral">Distance from the centreline, positive to the left.</param>
		public static float LateralHeight(float lateral, float degrees)
			=> lateral * math.tan(math.radians(degrees));

		public static float ToEdgeDirection(float degrees, bool sameDirection)
			=> sameDirection ? degrees : -degrees;

		/// <summary>
		/// Roll around <paramref name="forward"/> in degrees, where positive raises the
		/// right side of that forward. A twist raising the edge's left side therefore
		/// rolls negatively for something facing along the edge.
		/// </summary>
		public static float RollDegrees(float twistDegrees, float3 forward, float3 edgeTangent)
			=> math.dot(forward.xz, edgeTangent.xz) >= 0f ? -twistDegrees : twistDegrees;
	}
}
