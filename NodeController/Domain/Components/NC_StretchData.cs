namespace NodeController.Domain.Components {
	using Colossal.Serialization.Entities;
	using Unity.Entities;

	/// <summary>
	/// Per-edge component storing the user-specified stretch (width) factor at each node end.
	/// 1f = no change. Applied by NCStretchSystem after GeometrySystem recalculates EdgeGeometry.
	/// </summary>
	public struct NcStretch : IComponentData, ISerializable
	{
		private const int KVersion = 1;

		/// <summary>Stretch multiplier at the edge's start node (Edge.m_Start).</summary>
		public float MStartStretch;

		/// <summary>Stretch multiplier at the edge's end node (Edge.m_End).</summary>
		public float MEndStretch;

		public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
		{
			writer.Write(KVersion);
			writer.Write(MStartStretch);
			writer.Write(MEndStretch);
		}

		public void Deserialize<TReader>(TReader reader) where TReader : IReader
		{
			reader.Read(out int _); // version
			reader.Read(out MStartStretch);
			reader.Read(out MEndStretch);
		}
	}
}
