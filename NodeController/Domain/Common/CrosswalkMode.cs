namespace NodeController.Domain.Common
{
	/// <summary>
	/// Controls whether a crosswalk is forced on/off at a node
	/// for a specific connected edge.
	/// Maps to CompositionFlags.Side.AddCrosswalk / RemoveCrosswalk
	/// on the edge's Upgraded component.
	/// </summary>
	public enum CrosswalkMode
	{
		/// <summary>Game default — no override.</summary>
		Default = 0,

		/// <summary>Force crosswalk via AddCrosswalk flag.</summary>
		ForceAdd = 1,

		/// <summary>Remove crosswalk via RemoveCrosswalk flag.</summary>
		ForceRemove = 2,
	}
}
