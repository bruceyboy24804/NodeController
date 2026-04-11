namespace NodeController.Extensions {
	using Unity.Mathematics;

	public static class MathExtensions
	{
		public static float3 Turn90(this float3 dir, bool clockwise)
		{
			return clockwise
				? new float3(dir.z, dir.y, -dir.x)
				: new float3(-dir.z, dir.y, dir.x);
		}

		public static float3 MakeFlatNormalized(this float3 dir)
		{
			var flat = new float3(dir.x, 0f, dir.z);
			return math.normalizesafe(flat);
		}

		public static float3 MakeFlat(this float3 dir)
		{
			return new float3(dir.x, 0f, dir.z);
		}

		public static float AbsoluteAngle(this float3 dir)
		{
			return math.atan2(dir.x, dir.z);
		}

		public static float3 NormalizeXZ(float3 dir)
		{
			var len = math.length(dir.xz);
			if (len > 0.001f)
			{
				return new float3(dir.x / len, dir.y, dir.z / len);
			}
			return float3.zero;
		}

		public static float CrossXZ(float3 a, float3 b)
		{
			return a.x * b.z - a.z * b.x;
		}

		public static float DotXZ(float3 a, float3 b)
		{
			return a.x * b.x + a.z * b.z;
		}

		public static float LengthXZ(float3 v)
		{
			return math.length(v.xz);
		}

		public static float NormalizeDotXZ(float3 a, float3 b)
		{
			return DotXZ(NormalizeXZ(a), NormalizeXZ(b));
		}

		public static float NormalizeCrossXZ(float3 a, float3 b)
		{
			return CrossXZ(NormalizeXZ(a), NormalizeXZ(b));
		}

		public static float3 TurnDeg(this float3 dir, float angle, bool clockwise)
		{
			return TurnRad(dir, angle * math.PI / 180f, clockwise);
		}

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

		public static UnityEngine.Vector3 NormalizeXZ(UnityEngine.Vector3 dir)
		{
			return NormalizeXZ((float3)dir);
		}

		public static float CrossXZ(UnityEngine.Vector3 a, UnityEngine.Vector3 b)
		{
			return a.x * b.z - a.z * b.x;
		}

		public static float DotXZ(UnityEngine.Vector3 a, UnityEngine.Vector3 b)
		{
			return a.x * b.x + a.z * b.z;
		}

		public static float LengthXZ(UnityEngine.Vector3 v)
		{
			return math.length(new float2(v.x, v.z));
		}

		public static float NormalizeDotXZ(UnityEngine.Vector3 a, UnityEngine.Vector3 b)
		{
			return DotXZ(NormalizeXZ(a), NormalizeXZ(b));
		}

		public static float NormalizeCrossXZ(UnityEngine.Vector3 a, UnityEngine.Vector3 b)
		{
			return CrossXZ(NormalizeXZ(a), NormalizeXZ(b));
		}

		public static UnityEngine.Vector3 TurnDeg(
			this UnityEngine.Vector3 dir, float angle, bool clockwise)
		{
			return ((float3)dir).TurnDeg(angle, clockwise);
		}

		public static UnityEngine.Vector3 TurnRad(
			this UnityEngine.Vector3 dir, float angle, bool clockwise)
		{
			return ((float3)dir).TurnRad(angle, clockwise);
		}

		public static UnityEngine.Vector3 Turn90(
			this UnityEngine.Vector3 dir, bool clockwise)
		{
			return ((float3)dir).Turn90(clockwise);
		}

		public static UnityEngine.Vector3 MakeFlatNormalized(
			this UnityEngine.Vector3 dir)
		{
			return ((float3)dir).MakeFlatNormalized();
		}

		public static UnityEngine.Vector3 MakeFlat(
			this UnityEngine.Vector3 dir)
		{
			return ((float3)dir).MakeFlat();
		}

		public static float AbsoluteAngle(this UnityEngine.Vector3 dir)
		{
			return ((float3)dir).AbsoluteAngle();
		}
	}
}
