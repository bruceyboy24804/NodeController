namespace NodeController.Domain.Components {
	using Colossal.Serialization.Entities;
	using Unity.Entities;
	using Unity.Mathematics;

	/// <summary>
	/// Per-edge component storing an independent offset for each of the four road corners.
	/// Offsets are relative to the road at that end, so they follow it if it is moved or rotated:
	/// x = across the road, y = up, z = along the edge curve's direction (start towards end).
	/// Applied by NcGeometrySystem: x and z in CalculateEdgeGeometryJob, y in FinishEdgeGeometryJob.
	/// </summary>
	public struct NcCornerOffset : IComponentData, ISerializable
	{
		private const int KVersion = 3;

		/// <summary>
		/// Metres each corner has slid along its own edge curve, used outside FreeForm.
		/// Positive moves away from the node. Negative extends the edge past the node end.
		/// </summary>
		public float StartLeftSlide;
		public float StartRightSlide;
		public float EndLeftSlide;
		public float EndRightSlide;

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
			math.all(EndRight   == float3.zero) &&
			StartLeftSlide == 0f && StartRightSlide == 0f &&
			EndLeftSlide == 0f && EndRightSlide == 0f;

		/// <summary>Converts a road-relative offset to a world-space offset.</summary>
		/// <param name="tangent">Edge curve tangent at this end, in the curve's direction.</param>
		public static float3 ToWorld(float3 local, float3 tangent)
		{
			var forward = math.normalizesafe(new float3(tangent.x, 0f, tangent.z), new float3(0f, 0f, 1f));
			var across = new float3(forward.z, 0f, -forward.x);
			return across * local.x + new float3(0f, local.y, 0f) + forward * local.z;
		}

		/// <summary>Converts a world-space offset to a road-relative offset.</summary>
		/// <param name="tangent">Edge curve tangent at this end, in the curve's direction.</param>
		public static float3 ToLocal(float3 world, float3 tangent)
		{
			var forward = math.normalizesafe(new float3(tangent.x, 0f, tangent.z), new float3(0f, 0f, 1f));
			var across = new float3(forward.z, 0f, -forward.x);
			return new float3(math.dot(world, across), world.y, math.dot(world, forward));
		}

		public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
		{
			writer.Write(KVersion);
			writer.Write(StartLeft);
			writer.Write(StartRight);
			writer.Write(EndLeft);
			writer.Write(EndRight);
			writer.Write(StartLeftSlide);
			writer.Write(StartRightSlide);
			writer.Write(EndLeftSlide);
			writer.Write(EndRightSlide);
		}

		public void Deserialize<TReader>(TReader reader) where TReader : IReader
		{
			reader.Read(out int version);
			reader.Read(out StartLeft);
			reader.Read(out StartRight);
			reader.Read(out EndLeft);
			reader.Read(out EndRight);
			if (version >= 3)
			{
				reader.Read(out StartLeftSlide);
				reader.Read(out StartRightSlide);
				reader.Read(out EndLeftSlide);
				reader.Read(out EndRightSlide);
			}

			// Version 1 was world-space and only ever existed in prototype builds.
			if (version < 2)
				this = default;
		}
	}
}
