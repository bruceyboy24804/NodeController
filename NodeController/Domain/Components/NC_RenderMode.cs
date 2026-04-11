namespace NodeController.Domain.Components {
	using System;

	[Flags]
	public enum NC_RenderMode : byte
	{
		None = 0,

		Circle = 1 << 0,

		Boundary = 1 << 1,

		EdgeOutlines = 1 << 2,
	}
}
