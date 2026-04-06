namespace NodeController.Domain.Components {
	using Unity.Entities;

	/// <summary>
	/// Marks an entity (node) as selected by the NodeController tool.
	/// The selected node is the one actively being edited.
	/// NT pattern: ECS tag instead of a field in the tool class.
	/// </summary>
	public struct NC_Selected : IComponentData
	{
		public NC_RenderMode RenderMode;

		public static NC_Selected Default =>
			new NC_Selected { RenderMode = NC_RenderMode.Circle };
	}
}
