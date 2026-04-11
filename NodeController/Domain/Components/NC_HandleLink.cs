namespace NodeController.Domain.Components {
	using Unity.Entities;

	public struct NC_HandleLink : IComponentData
	{
		public Entity LinkedNode;

		public Entity LinkedEdge;

		public int Key;
	}
}
