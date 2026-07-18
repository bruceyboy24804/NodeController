namespace NodeController.Domain.Components {
	using Unity.Entities;

	public struct NcHandleLink : IComponentData
	{
		public Entity LinkedNode;

		public Entity LinkedEdge;

		public int Key;
	}
}
