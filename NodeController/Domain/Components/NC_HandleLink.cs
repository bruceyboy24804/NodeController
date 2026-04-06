namespace NodeController.Domain.Components {
	using Unity.Entities;

	/// <summary>
	/// Links a handle entity back to the node/edge it controls.
	/// NT pattern: handles are independent entities referencing their targets.
	/// </summary>
	public struct NC_HandleLink : IComponentData
	{
		/// <summary>The node entity this handle is associated with.</summary>
		public Entity LinkedNode;

		/// <summary>The edge entity whose curve this handle controls.</summary>
		public Entity LinkedEdge;

		/// <summary>
		/// Index key for identifying the handle's role:
		///   0-3 = bezier point index (a, b, c, d)
		///  -1 = general (e.g. center handle)
		/// </summary>
		public int Key;
	}
}
