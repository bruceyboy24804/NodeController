namespace NodeController.Domain.Components {
	using Colossal.Serialization.Entities;
	using Unity.Entities;

	/// <summary>
	/// Per-edge component storing the user-specified twist (banking) angle in degrees at each
	/// node end. 0 = no twist. Applied by NCStretchSystem and NCBankingSystem.
	/// </summary>
	public struct NcTwist : IComponentData, ISerializable
	{
		private const int KVersion = 1;

		/// <summary>Twist in degrees at the edge's start node. Positive = left side rises.</summary>
		public float MStartTwist;

		/// <summary>Twist in degrees at the edge's end node. Positive = left side rises.</summary>
		public float MEndTwist;

		public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
		{
			writer.Write(KVersion);
			writer.Write(MStartTwist);
			writer.Write(MEndTwist);
		}

		public void Deserialize<TReader>(TReader reader) where TReader : IReader
		{
			reader.Read(out int _); // version
			reader.Read(out MStartTwist);
			reader.Read(out MEndTwist);
		}
	}
}
