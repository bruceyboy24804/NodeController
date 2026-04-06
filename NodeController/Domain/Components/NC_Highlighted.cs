namespace NodeController.Domain.Components {
	using Unity.Entities;

	/// <summary>
	/// Marks an entity (node or edge) as highlighted (hovered) by the tool.
	/// Triggers BatchesUpdated so the rendering pipeline refreshes.
	/// NT pattern: ECS-driven highlighting instead of field tracking.
	/// </summary>
	public struct NC_Highlighted : IComponentData
	{
		public NC_RenderMode RenderMode;

		public static NC_Highlighted Default =>
			new NC_Highlighted { RenderMode = NC_RenderMode.Circle };
	}
}
