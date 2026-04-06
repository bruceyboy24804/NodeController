namespace NodeController.Extensions {
	using Unity.Mathematics;

	/// <summary>
	/// Math helper extensions for float3 vectors, ported from CS1's VectorExtensions.
	/// </summary>
	public static class MathExtensions
	{
		/// <summary>
		/// Rotates a direction vector 90 degrees in the XZ plane.
		/// Clockwise: (x,y,z) -> (z,y,-x)
		/// Counter-clockwise: (x,y,z) -> (-z,y,x)
		/// </summary>
		public static float3 Turn90(this float3 dir, bool clockwise)
		{
			return clockwise
				? new float3(dir.z, dir.y, -dir.x)
				: new float3(-dir.z, dir.y, dir.x);
		}

		/// <summary>
		/// Flattens the vector (zeroes Y) and normalizes in XZ.
		/// </summary>
		public static float3 MakeFlatNormalized(this float3 dir)
		{
			var flat = new float3(dir.x, 0f, dir.z);
			return math.normalizesafe(flat);
		}

		/// <summary>
		/// Flattens the vector (zeroes Y) without normalizing.
		/// </summary>
		public static float3 MakeFlat(this float3 dir)
		{
			return new float3(dir.x, 0f, dir.z);
		}

		/// <summary>
		/// Returns the absolute angle (in radians) of the direction in the XZ plane,
		/// measured clockwise from +Z axis.
		/// </summary>
		public static float AbsoluteAngle(this float3 dir)
		{
			return math.atan2(dir.x, dir.z);
		}

		/// <summary>
		/// Normalizes a float3 in XZ, returning the normalized vector.
		/// Equivalent to CS1's VectorUtils.NormalizeXZ.
		/// </summary>
		public static float3 NormalizeXZ(float3 dir)
		{
			var len = math.length(dir.xz);
			if (len > 0.001f)
			{
				return new float3(dir.x / len, dir.y, dir.z / len);
			}
			return float3.zero;
		}

		/// <summary>
		/// Cross product in XZ plane. Equivalent to CS1's VectorUtils.CrossXZ.
		/// </summary>
		public static float CrossXZ(float3 a, float3 b)
		{
			return a.x * b.z - a.z * b.x;
		}

		/// <summary>
		/// Dot product in XZ plane. Equivalent to CS1's VectorUtils.DotXZ.
		/// </summary>
		public static float DotXZ(float3 a, float3 b)
		{
			return a.x * b.x + a.z * b.z;
		}

		/// <summary>
		/// Length in XZ plane. Equivalent to CS1's VectorUtils.LengthXZ.
		/// </summary>
		public static float LengthXZ(float3 v)
		{
			return math.length(v.xz);
		}

		/// <summary>
		/// Normalized dot product in XZ. Equivalent to CS1's
		/// VectorUtils.NormalizeDotXZ.
		/// </summary>
		public static float NormalizeDotXZ(float3 a, float3 b)
		{
			return DotXZ(NormalizeXZ(a), NormalizeXZ(b));
		}

		/// <summary>
		/// Normalized cross product in XZ. Equivalent to CS1's
		/// VectorUtilsExtensions.NormalizeCrossXZ.
		/// </summary>
		public static float NormalizeCrossXZ(float3 a, float3 b)
		{
			return CrossXZ(NormalizeXZ(a), NormalizeXZ(b));
		}

		/// <summary>
		/// Rotates a direction vector by the given angle (degrees) in XZ.
		/// clockwise: true = CW rotation.
		/// Equivalent to CS1's VectorUtilsExtensions.TurnDeg.
		/// </summary>
		public static float3 TurnDeg(this float3 dir, float angle, bool clockwise)
		{
			return TurnRad(dir, angle * math.PI / 180f, clockwise);
		}

		/// <summary>
		/// Rotates a direction vector by the given angle (radians) in XZ.
		/// clockwise: true = CW rotation.
		/// Equivalent to CS1's VectorUtilsExtensions.TurnRad.
		/// </summary>
		public static float3 TurnRad(this float3 dir, float angle, bool clockwise)
		{
			if (!clockwise) angle = -angle;
			var cos = math.cos(angle);
			var sin = math.sin(angle);
			return new float3(
				dir.x * cos - dir.z * sin,
				dir.y,
				dir.x * sin + dir.z * cos);
		}

		/// <summary>
		/// Returns a Vector3 version of NormalizeXZ.
		/// Used by CS1 code that operates on Vector3.
		/// </summary>
		public static UnityEngine.Vector3 NormalizeXZ(UnityEngine.Vector3 dir)
		{
			return NormalizeXZ((float3)dir);
		}

		/// <summary>
		/// Cross product in XZ for Vector3.
		/// </summary>
		public static float CrossXZ(UnityEngine.Vector3 a, UnityEngine.Vector3 b)
		{
			return a.x * b.z - a.z * b.x;
		}

		/// <summary>
		/// Dot product in XZ for Vector3.
		/// </summary>
		public static float DotXZ(UnityEngine.Vector3 a, UnityEngine.Vector3 b)
		{
			return a.x * b.x + a.z * b.z;
		}

		/// <summary>
		/// Length in XZ for Vector3.
		/// </summary>
		public static float LengthXZ(UnityEngine.Vector3 v)
		{
			return math.length(new float2(v.x, v.z));
		}

		/// <summary>
		/// Normalized dot product in XZ for Vector3.
		/// </summary>
		public static float NormalizeDotXZ(UnityEngine.Vector3 a, UnityEngine.Vector3 b)
		{
			return DotXZ(NormalizeXZ(a), NormalizeXZ(b));
		}

		/// <summary>
		/// Normalized cross product in XZ for Vector3.
		/// </summary>
		public static float NormalizeCrossXZ(UnityEngine.Vector3 a, UnityEngine.Vector3 b)
		{
			return CrossXZ(NormalizeXZ(a), NormalizeXZ(b));
		}

		/// <summary>
		/// Rotates a Vector3 by degrees in XZ.
		/// </summary>
		public static UnityEngine.Vector3 TurnDeg(
			this UnityEngine.Vector3 dir, float angle, bool clockwise)
		{
			return ((float3)dir).TurnDeg(angle, clockwise);
		}

		/// <summary>
		/// Rotates a Vector3 by radians in XZ.
		/// </summary>
		public static UnityEngine.Vector3 TurnRad(
			this UnityEngine.Vector3 dir, float angle, bool clockwise)
		{
			return ((float3)dir).TurnRad(angle, clockwise);
		}

		/// <summary>
		/// Rotates a Vector3 90 degrees in XZ.
		/// </summary>
		public static UnityEngine.Vector3 Turn90(
			this UnityEngine.Vector3 dir, bool clockwise)
		{
			return ((float3)dir).Turn90(clockwise);
		}

		/// <summary>
		/// Flattens Vector3 (zeroes Y) and normalizes in XZ.
		/// </summary>
		public static UnityEngine.Vector3 MakeFlatNormalized(
			this UnityEngine.Vector3 dir)
		{
			return ((float3)dir).MakeFlatNormalized();
		}

		/// <summary>
		/// Flattens Vector3 (zeroes Y) without normalizing.
		/// </summary>
		public static UnityEngine.Vector3 MakeFlat(
			this UnityEngine.Vector3 dir)
		{
			return ((float3)dir).MakeFlat();
		}

		/// <summary>
		/// Absolute angle for Vector3.
		/// </summary>
		public static float AbsoluteAngle(this UnityEngine.Vector3 dir)
		{
			return ((float3)dir).AbsoluteAngle();
		}
	}
}
