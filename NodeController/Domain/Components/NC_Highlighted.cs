namespace NodeController.Domain.Components {
	using Unity.Entities;

	public struct NcHighlighted : IComponentData
	{
		public NcRenderMode RenderMode;

		public static NcHighlighted Default =>
			new NcHighlighted { RenderMode = NcRenderMode.Circle };
	}
}
