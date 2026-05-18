namespace NodeController.Domain.Components {
	using Colossal.Serialization.Entities;
	using Unity.Entities;

	/// <summary>
	/// Per-edge component storing the user-specified twist (banking) angle in degrees at each
	/// node end. 0 = no twist. Applied by NCStretchSystem and NCBankingSystem.
	/// </summary>
	public struct NC_Twist : IComponentData, ISerializable
	{
		private const int kVersion = 1;

		/// <summary>Twist in degrees at the edge's start node. Positive = left side rises.</summary>
		public float m_StartTwist;

		/// <summary>Twist in degrees at the edge's end node. Positive = left side rises.</summary>
		public float m_EndTwist;

		public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
		{
			writer.Write(kVersion);
			writer.Write(m_StartTwist);
			writer.Write(m_EndTwist);
		}

		public void Deserialize<TReader>(TReader reader) where TReader : IReader
		{
			reader.Read(out int _); // version
			reader.Read(out m_StartTwist);
			reader.Read(out m_EndTwist);
		}
	}
}
