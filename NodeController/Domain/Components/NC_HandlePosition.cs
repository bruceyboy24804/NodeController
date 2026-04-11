namespace NodeController.Domain.Components {
	using Unity.Entities;
	using Unity.Mathematics;

	public struct NC_HandlePosition : IComponentData
	{
		public float3 Position;
		public quaternion Rotation;
	}
}
