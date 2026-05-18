using Game;
using Game.Net;
using Game.Rendering;
using NodeController.Domain.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace NodeController.Main.Systems
{
	/// <summary>
	/// Runs every Rendering frame after BatchDataSystem.
	/// For track/rail sub-lanes owned by an edge with NC_Twist, BatchDataSystem
	/// builds a flat lane tile transform (no roll). This system replaces c0/c1 (right/up columns)
	/// by rebuilding them from c2 (forward, which we never touch) plus the desired roll angle.
	/// Because we derive orientation from c2 — not from the existing c0/c1 — there is no
	/// accumulation: the result is identical every frame regardless of what BatchDataSystem wrote.
	/// </summary>
	public partial class NCBankingSystem : GameSystemBase
	{
		private BatchManagerSystem m_BatchManagerSystem;
		private EntityQuery m_TwistedEdgeQuery;

		private ComponentLookup<NC_Twist> m_TwistLookup;
		private ComponentLookup<TrackLane>      m_TrackLaneLookup;
		private BufferLookup<SubLane>           m_SubLaneLookup;
		private BufferLookup<MeshBatch>         m_MeshBatchLookup;

		protected override void OnCreate()
		{
			base.OnCreate();
			m_BatchManagerSystem = World.GetOrCreateSystemManaged<BatchManagerSystem>();

			m_TwistedEdgeQuery = GetEntityQuery(
				ComponentType.ReadOnly<NC_Twist>(),
				ComponentType.ReadOnly<SubLane>()
			);

			m_TwistLookup = GetComponentLookup<NC_Twist>(isReadOnly: true);
			m_TrackLaneLookup   = GetComponentLookup<TrackLane>(isReadOnly: true);
			m_SubLaneLookup     = GetBufferLookup<SubLane>(isReadOnly: true);
			m_MeshBatchLookup   = GetBufferLookup<MeshBatch>(isReadOnly: true);
		}

		protected override void OnUpdate()
		{
			if (m_TwistedEdgeQuery.IsEmptyIgnoreFilter)
				return;

			m_TwistLookup.Update(ref CheckedStateRef);
			m_TrackLaneLookup.Update(ref CheckedStateRef);
			m_SubLaneLookup.Update(ref CheckedStateRef);
			m_MeshBatchLookup.Update(ref CheckedStateRef);

			// Acquire write access; complete any outstanding readers/writers first
			var batchInstances = m_BatchManagerSystem.GetNativeBatchInstances(readOnly: false, out var deps);
			deps.Complete();

			var writer = batchInstances.AsParallelInstanceWriter();

			using var edges = m_TwistedEdgeQuery.ToEntityArray(Allocator.Temp);
			foreach (var edge in edges)
			{
				if (!m_TwistLookup.TryGetComponent(edge, out var twist))
					continue;

				bool anyTwist = math.abs(twist.m_StartTwist) > 0.0005f
				             || math.abs(twist.m_EndTwist)   > 0.0005f;
				if (!anyTwist)
					continue;

				if (!m_SubLaneLookup.TryGetBuffer(edge, out var subLanes))
					continue;

				float twistDeg = (twist.m_StartTwist + twist.m_EndTwist) * 0.5f;
				float rollAngle = math.radians(twistDeg);
				float cosR = math.cos(rollAngle);
				float sinR = math.sin(rollAngle);

				for (int s = 0; s < subLanes.Length; s++)
				{
					var laneEntity = subLanes[s].m_SubLane;

					if (!m_TrackLaneLookup.HasComponent(laneEntity))
						continue;

					if (!m_MeshBatchLookup.TryGetBuffer(laneEntity, out var meshBatches))
						continue;

					for (int i = 0; i < meshBatches.Length; i++)
					{
						var mb = meshBatches[i];
						if (mb.m_InstanceIndex < 0)
							continue;

						if (!writer.GetTransformValue(mb.m_GroupIndex, mb.m_InstanceIndex,
							    out float3x4 primary, out float3x4 secondary))
							continue;

						ApplyRollFromForward(ref primary,   cosR, sinR);
						ApplyRollFromForward(ref secondary, cosR, sinR);

						writer.SetTransformValue(primary, secondary, mb.m_GroupIndex, mb.m_InstanceIndex);
					}
				}
			}

			m_BatchManagerSystem.AddNativeBatchInstancesWriter(base.Dependency);
		}

		/// <summary>
		/// Rebuilds c0 (right) and c1 (up) from c2 (forward) plus the desired roll angle.
		/// This means the result is always the same regardless of what was previously in c0/c1,
		/// preventing roll accumulation across frames.
		/// Scale is preserved from the original column lengths.
		/// </summary>
		private static void ApplyRollFromForward(ref float3x4 m, float cosR, float sinR)
		{
			float3 forward = m.c2;
			float fwdLen = math.length(forward);
			if (fwdLen < 1e-5f) return;
			forward /= fwdLen;

			float scaleX = math.length(m.c0);
			float scaleY = math.length(m.c1);
			if (scaleX < 1e-5f || scaleY < 1e-5f) return;

			// Build a flat (unrolled) right/up from the forward axis and world-up
			float3 worldUp = new float3(0f, 1f, 0f);
			float3 right = math.normalizesafe(math.cross(worldUp, forward));
			// If forward is nearly vertical, fall back to world-right
			if (math.lengthsq(right) < 0.01f)
				right = new float3(1f, 0f, 0f);
			float3 up = math.cross(forward, right);

			// Apply roll around the forward axis
			m.c0 = ( right * cosR + up * sinR) * scaleX;
			m.c1 = (-right * sinR + up * cosR) * scaleY;
			// c2 (forward/tangent) and c3 (position) are never modified
		}
	}
}

