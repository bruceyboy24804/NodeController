namespace NodeController.Domain.Components {
	using Unity.Entities;

	/// <summary>
	/// Marks a node entity as eligible for selection by the NodeController tool.
	/// Added by batch EntityQuery when the tool is active; stripped on deactivation.
	/// NT pattern: tag components for selection pipeline instead of dictionary lookups.
	/// </summary>
	public struct NC_Eligible : IComponentData { }
}
