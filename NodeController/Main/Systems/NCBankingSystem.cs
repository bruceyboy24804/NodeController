using Colossal.Rendering;
using Game;
using Game.Net;
using Game.Rendering;
using Game.Pathfind;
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
	public partial class NcBankingSystem : GameSystemBase
	{
		private BatchManagerSystem _mBatchManagerSystem;
		private EntityQuery _mTwistedEdgeQuery;

		private ComponentLookup<NcTwist> _mTwistLookup;
		private ComponentLookup<TrackLane>      _mTrackLaneLookup;
		private BufferLookup<SubLane>           _mSubLaneLookup;
		private BufferLookup<MeshBatch>         _mMeshBatchLookup;

		protected override void OnCreate()
		{
			base.OnCreate();
			_mBatchManagerSystem = World.GetOrCreateSystemManaged<BatchManagerSystem>();

			_mTwistedEdgeQuery = GetEntityQuery(
				ComponentType.ReadOnly<NcTwist>(),
				ComponentType.ReadOnly<SubLane>()
			);

			_mTwistLookup = GetComponentLookup<NcTwist>(isReadOnly: true);
			_mTrackLaneLookup   = GetComponentLookup<TrackLane>(isReadOnly: true);
			_mSubLaneLookup     = GetBufferLookup<SubLane>(isReadOnly: true);
			_mMeshBatchLookup   = GetBufferLookup<MeshBatch>(isReadOnly: true);
		}

		protected override void OnUpdate()
		{
			if (_mTwistedEdgeQuery.IsEmptyIgnoreFilter)
				return;

			_mTwistLookup.Update(ref CheckedStateRef);
			_mTrackLaneLookup.Update(ref CheckedStateRef);
			_mSubLaneLookup.Update(ref CheckedStateRef);
			_mMeshBatchLookup.Update(ref CheckedStateRef);

			// Acquire write access; complete any outstanding readers/writers first
			var batchInstances = _mBatchManagerSystem.GetNativeBatchInstances(readOnly: false, out var deps);
			deps.Complete();

			var writer = batchInstances.AsParallelInstanceWriter();

			using var edges = _mTwistedEdgeQuery.ToEntityArray(Allocator.Temp);
			using var ends = TwistLaneSampler.BuildLaneEnds(EntityManager, edges, Allocator.Temp);
			using var nodes = new NativeParallelHashSet<Entity>(16, Allocator.Temp);

			foreach (var edge in edges)
			{
				if (!_mTwistLookup.TryGetComponent(edge, out var twist))
					continue;

				bool startTwisted = math.abs(twist.MStartTwist) > 0.0005f;
				bool endTwisted = math.abs(twist.MEndTwist) > 0.0005f;
				if (!startTwisted && !endTwisted)
					continue;

				RollTrackLanes(edge, ends, ref writer);

				if (EntityManager.HasComponent<Game.Net.Edge>(edge))
				{
					var edgeData = EntityManager.GetComponentData<Game.Net.Edge>(edge);
					if (startTwisted) nodes.Add(edgeData.m_Start);
					if (endTwisted) nodes.Add(edgeData.m_End);
				}
			}

			foreach (var node in nodes)
				RollTrackLanes(node, ends, ref writer);

			_mBatchManagerSystem.AddNativeBatchInstancesWriter(base.Dependency);
		}

		private void RollTrackLanes(
			Entity owner,
			NativeParallelHashMap<PathNode, TwistLaneSampler.LaneEnd> ends,
			ref NativeBatchInstances<CullingData, GroupData, BatchData, InstanceData>.ParallelInstanceWriter writer)
		{
			if (!_mSubLaneLookup.TryGetBuffer(owner, out var subLanes))
				return;

			for (int s = 0; s < subLanes.Length; s++)
			{
				var laneEntity = subLanes[s].m_SubLane;
				if (!_mTrackLaneLookup.HasComponent(laneEntity)
				    || !_mMeshBatchLookup.TryGetBuffer(laneEntity, out var meshBatches))
					continue;

				for (int i = 0; i < meshBatches.Length; i++)
				{
					var mb = meshBatches[i];
					if (mb.m_InstanceIndex < 0)
						continue;

					if (!writer.GetTransformValue(mb.m_GroupIndex, mb.m_InstanceIndex,
						    out float3x4 primary, out float3x4 secondary))
						continue;

					// One roll per drawn instance, taken from where that instance sits.
					float3 forward = math.normalizesafe(primary.c2);
					float rad = math.radians(TwistLaneSampler.RollAt(
						EntityManager, laneEntity, primary.c3, forward, ends));
					float cosR = math.cos(rad);
					float sinR = math.sin(rad);

					ApplyRollFromForward(ref primary, cosR, sinR);
					ApplyRollFromForward(ref secondary, cosR, sinR);

					writer.SetTransformValue(primary, secondary, mb.m_GroupIndex, mb.m_InstanceIndex);
				}
			}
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

