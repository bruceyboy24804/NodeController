namespace NodeController.Domain.Components {
	using Unity.Entities;

	public struct NC_Highlighted : IComponentData
	{
		public NC_RenderMode RenderMode;

		public static NC_Highlighted Default =>
			new NC_Highlighted { RenderMode = NC_RenderMode.Circle };
	}
}
