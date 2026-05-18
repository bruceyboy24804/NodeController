namespace NodeController.Domain.Components {
	using Colossal.Serialization.Entities;
	using Unity.Entities;

	/// <summary>
	/// Per-edge component storing the user-specified stretch (width) factor at each node end.
	/// 1f = no change. Applied by NCStretchSystem after GeometrySystem recalculates EdgeGeometry.
	/// </summary>
	public struct NC_Stretch : IComponentData, ISerializable
	{
		private const int kVersion = 1;

		/// <summary>Stretch multiplier at the edge's start node (Edge.m_Start).</summary>
		public float m_StartStretch;

		/// <summary>Stretch multiplier at the edge's end node (Edge.m_End).</summary>
		public float m_EndStretch;

		public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
		{
			writer.Write(kVersion);
			writer.Write(m_StartStretch);
			writer.Write(m_EndStretch);
		}

		public void Deserialize<TReader>(TReader reader) where TReader : IReader
		{
			reader.Read(out int _); // version
			reader.Read(out m_StartStretch);
			reader.Read(out m_EndStretch);
		}
	}
}
