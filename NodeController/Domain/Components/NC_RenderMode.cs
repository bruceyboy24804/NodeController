namespace NodeController.Domain.Components {
	using System;

	/// <summary>
	/// Render mode flags for NC highlighted/selected entities.
	/// NT pattern: flag enum controlling overlay appearance.
	/// </summary>
	[Flags]
	public enum NC_RenderMode : byte
	{
		None = 0,

		/// <summary>Draw a circle at the node position.</summary>
		Circle = 1 << 0,

		/// <summary>Draw the node's intersection boundary.</summary>
		Boundary = 1 << 1,

		/// <summary>Draw edge outlines for connected segments.</summary>
		EdgeOutlines = 1 << 2,
	}
}
