using Unity.Mathematics;

namespace NodeController.Main.Tools.ToolModes {
	public static class RotationHelper
	{
		public static float NormalizeAngleDegrees(float angle)
		{
			angle %= 360f;
			if (angle > 180f) return angle - 360f;
			if (angle < -180f) return angle + 360f;
			return angle;
		}

		public static float3 RotateControlArmAroundY(float3 armOffset, float angleDegrees)
		{
			var rotation = quaternion.RotateY(math.radians(-angleDegrees));
			return math.mul(rotation, armOffset);
		}
	}
}