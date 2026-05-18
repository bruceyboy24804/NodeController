namespace NodeController.Domain.Components {
	using Colossal.Serialization.Entities;
	using Unity.Entities;
	using Unity.Mathematics;

	/// <summary>
	/// Buffer element on the node entity — one entry per connected segment end.
	/// Persists all user-set per-segment values across save/load.
	/// Written by <c>NodeControllerManager.PersistNodeToECS</c>; read back on <c>SelectNode</c>.
	/// </summary>
	[InternalBufferCapacity(0)]
	public struct NC_SegmentEndData : IBufferElementData, ISerializable
	{
		private const int kVersion = 2;

		// ----- identity -----
		/// <summary>The segment edge entity this element belongs to.</summary>
		public Entity SegmentEntity;

		// ----- mode -----
		/// <summary><see cref="Domain.Common.Mode"/> cast to int.</summary>
		public int Mode;
		/// <summary><see cref="Domain.Common.CrosswalkMode"/> cast to int.</summary>
		public int CrosswalkMode;

		// ----- flat/slope fields -----
		public float Offset;
		public float Rotate;
		public float Slope;
		public float Twist;
		public float Shift;
		public float Stretch;
		public float DeltaHeight;

		// ----- nullable bools stored as int (-1 = null, 0 = false, 1 = true) -----
		public int NoMarkings;
		public int Collision;
		public int FollowSlope;

		// ----- bools -----
		public int ForceNodeLess; // 0/1
		public int KeepDefaults;  // 0/1
		public int FlushMedian;   // 0/1
		public int ForceStraightEnd; // 0/1

		// ----- original (unmodified) baseline endpoints -----
		/// <summary>The ECS endpoint before any NC modification. Used to reconstruct correct baselines on re-select after save/load.</summary>
		public float3 OriginalEndpoint;
		/// <summary>The ECS control point before any NC modification.</summary>
		public float3 OriginalControlPoint;

		// ----- free-form corner deltas -----
		public float3 LeftPosDelta;
		public float3 RightPosDelta;
		public float3 LeftDirDelta;
		public float3 RightDirDelta;
		public int LeftFlatEnd;  // 0/1
		public int RightFlatEnd; // 0/1

		public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
		{
			writer.Write(kVersion);
			writer.Write(SegmentEntity);
			writer.Write(Mode);
			writer.Write(CrosswalkMode);
			writer.Write(Offset);
			writer.Write(Rotate);
			writer.Write(Slope);
			writer.Write(Twist);
			writer.Write(Shift);
			writer.Write(Stretch);
			writer.Write(DeltaHeight);
			writer.Write(NoMarkings);
			writer.Write(Collision);
			writer.Write(FollowSlope);
			writer.Write(ForceNodeLess);
			writer.Write(KeepDefaults);
			writer.Write(FlushMedian);
			writer.Write(ForceStraightEnd);
			writer.Write(LeftPosDelta);
			writer.Write(RightPosDelta);
			writer.Write(LeftDirDelta);
			writer.Write(RightDirDelta);
			writer.Write(LeftFlatEnd);
			writer.Write(RightFlatEnd);
			writer.Write(OriginalEndpoint);
			writer.Write(OriginalControlPoint);
		}

		public void Deserialize<TReader>(TReader reader) where TReader : IReader
		{
			reader.Read(out int version);
			reader.Read(out SegmentEntity);
			reader.Read(out Mode);
			reader.Read(out CrosswalkMode);
			reader.Read(out Offset);
			reader.Read(out Rotate);
			reader.Read(out Slope);
			reader.Read(out Twist);
			reader.Read(out Shift);
			reader.Read(out Stretch);
			reader.Read(out DeltaHeight);
			reader.Read(out NoMarkings);
			reader.Read(out Collision);
			reader.Read(out FollowSlope);
			reader.Read(out ForceNodeLess);
			reader.Read(out KeepDefaults);
			reader.Read(out FlushMedian);
			reader.Read(out ForceStraightEnd);
			reader.Read(out LeftPosDelta);
			reader.Read(out RightPosDelta);
			reader.Read(out LeftDirDelta);
			reader.Read(out RightDirDelta);
			reader.Read(out LeftFlatEnd);
			reader.Read(out RightFlatEnd);
			if (version >= 2)
			{
				reader.Read(out OriginalEndpoint);
				reader.Read(out OriginalControlPoint);
			}
		}

		/// <summary>Encodes a nullable bool as -1/0/1.</summary>
		public static int Encode(bool? value) => value.HasValue ? (value.Value ? 1 : 0) : -1;
		/// <summary>Decodes -1/0/1 back to a nullable bool.</summary>
		public static bool? DecodeBool(int value) => value < 0 ? (bool?)null : value != 0;
	}
}
