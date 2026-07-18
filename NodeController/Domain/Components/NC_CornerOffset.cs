namespace NodeController.Domain.Components {
	using Colossal.Serialization.Entities;
	using Unity.Entities;
	using Unity.Mathematics;

	/// <summary>
	/// Per-edge component storing independent world-space position offsets for each of the
	/// four road corners.  Applied by NcCornerOffsetSystem after GeometrySystem recalculates
	/// EdgeGeometry, so each corner can move independently of the bezier midpoint.
	/// </summary>
	public struct NcCornerOffset : IComponentData, ISerializable
	{
		private const int KVersion = 1;

		/// <summary>Offset for the left corner at the edge's start node.</summary>
		public float3 StartLeft;
		/// <summary>Offset for the right corner at the edge's start node.</summary>
		public float3 StartRight;
		/// <summary>Offset for the left corner at the edge's end node.</summary>
		public float3 EndLeft;
		/// <summary>Offset for the right corner at the edge's end node.</summary>
		public float3 EndRight;

		public bool IsZero =>
			math.all(StartLeft  == float3.zero) &&
			math.all(StartRight == float3.zero) &&
			math.all(EndLeft    == float3.zero) &&
			math.all(EndRight   == float3.zero);

		public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
		{
			writer.Write(KVersion);
			writer.Write(StartLeft);
			writer.Write(StartRight);
			writer.Write(EndLeft);
			writer.Write(EndRight);
		}

		public void Deserialize<TReader>(TReader reader) where TReader : IReader
		{
			reader.Read(out int _);
			reader.Read(out StartLeft);
			reader.Read(out StartRight);
			reader.Read(out EndLeft);
			reader.Read(out EndRight);
		}
	}
}
