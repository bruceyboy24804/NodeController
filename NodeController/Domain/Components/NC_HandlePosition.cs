namespace NodeController.Domain.Components {
	using Unity.Entities;
	using Unity.Mathematics;

	/// <summary>
	/// World-space position and rotation of a handle entity.
	/// Updated during drag operations; read by the overlay renderer.
	/// NT pattern: handle position as ECS component data.
	/// </summary>
	public struct NC_HandlePosition : IComponentData
	{
		public float3 Position;
		public quaternion Rotation;
	}
}
