namespace NodeController.Domain.Components {
	using Colossal.Serialization.Entities;
	using Unity.Entities;

	/// <summary>
	/// Persists node-level user settings on the node entity across save/load.
	/// Written by <c>NodeControllerManager.PersistNodeToECS</c> when the user
	/// deselects or the tool stops; read back on <c>SelectNode</c>.
	/// </summary>
	public struct NC_NodeData : IComponentData, ISerializable
	{
		private const int kVersion = 1;

		/// <summary><see cref="Domain.Common.NodeStyleType"/> cast to int.</summary>
		public int StyleType;
		public float Shift;
		public int HideNodeMarkings; // 0 = false, 1 = true
		/// <summary>Entity of the first main-road segment (may be Entity.Null).</summary>
		public Entity FirstMainSegment;
		/// <summary>Entity of the second main-road segment (may be Entity.Null).</summary>
		public Entity SecondMainSegment;

		public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
		{
			writer.Write(kVersion);
			writer.Write(StyleType);
			writer.Write(Shift);
			writer.Write(HideNodeMarkings);
			writer.Write(FirstMainSegment);
			writer.Write(SecondMainSegment);
		}

		public void Deserialize<TReader>(TReader reader) where TReader : IReader
		{
			reader.Read(out int _); // version — reserved for future migrations
			reader.Read(out StyleType);
			reader.Read(out Shift);
			reader.Read(out HideNodeMarkings);
			reader.Read(out FirstMainSegment);
			reader.Read(out SecondMainSegment);
		}
	}
}
