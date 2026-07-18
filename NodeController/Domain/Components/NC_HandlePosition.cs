namespace NodeController.Domain.Components {
	using Unity.Entities;
	using Unity.Mathematics;

	public struct NcHandlePosition : IComponentData
	{
		public float3 Position;
		public quaternion Rotation;
	}
}
