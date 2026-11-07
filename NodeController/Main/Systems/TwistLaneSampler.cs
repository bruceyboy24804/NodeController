using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using NodeController.Domain.Common;
using NodeController.Domain.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace NodeController.Main.Systems
{
	/// <summary>
	/// Works out the roll of anything sitting on a track lane. Used by both the rail and
	/// train banking systems so they cannot disagree. Main-thread only.
	/// </summary>
	internal static class TwistLaneSampler
	{
		/// <summary>The twist where an edge lane meets a node lane.</summary>
		public struct LaneEnd
		{
			public float Twist;
			public float3 EdgeTangent;
		}

		/// <summary>Maps the path node at each end of every twisted edge's track lanes to its twist.</summary>
		public static NativeParallelHashMap<PathNode, LaneEnd> BuildLaneEnds(
			EntityManager em, NativeArray<Entity> edges, Allocator allocator)
		{
			var ends = new NativeParallelHashMap<PathNode, LaneEnd>(64, allocator);
			foreach (var edge in edges)
			{
				if (!em.HasComponent<NcTwist>(edge) || !em.HasComponent<Curve>(edge) || !em.HasBuffer<SubLane>(edge))
					continue;

				var twist = em.GetComponentData<NcTwist>(edge);
				if (math.abs(twist.MStartTwist) <= 0.0005f && math.abs(twist.MEndTwist) <= 0.0005f)
					continue;

				var bezier = em.GetComponentData<Curve>(edge).m_Bezier;
				var subLanes = em.GetBuffer<SubLane>(edge, isReadOnly: true);
				for (int i = 0; i < subLanes.Length; i++)
				{
					var lane = subLanes[i].m_SubLane;
					if (!em.HasComponent<TrackLane>(lane) || !em.HasComponent<Lane>(lane) || !em.HasComponent<Curve>(lane))
						continue;

					var laneData = em.GetComponentData<Lane>(lane);
					var laneBezier = em.GetComponentData<Curve>(lane).m_Bezier;
					Record(ends, laneData.m_StartNode, laneBezier.a, bezier, twist);
					Record(ends, laneData.m_EndNode, laneBezier.d, bezier, twist);
				}
			}
			return ends;
		}

		private static void Record(NativeParallelHashMap<PathNode, LaneEnd> ends, PathNode pathNode,
			float3 position, Bezier4x3 edgeBezier, NcTwist twist)
		{
			MathUtils.Distance(edgeBezier, position, out float t);
			ends.TryAdd(pathNode, new LaneEnd
			{
				Twist = TwistMath.Sample(twist, t),
				EdgeTangent = MathUtils.Tangent(edgeBezier, t),
			});
		}

		/// <summary>
		/// Roll in degrees for something at <paramref name="position"/> on a lane, facing
		/// <paramref name="forward"/>. Positive raises its right side. Returns 0 for lanes
		/// that no longer exist or have no twist nearby.
		/// </summary>
		public static float RollAt(EntityManager em, Entity lane, float3 position, float3 forward,
			NativeParallelHashMap<PathNode, LaneEnd> ends)
		{
			if (!em.Exists(lane) || !em.HasComponent<Owner>(lane))
				return 0f;

			var owner = em.GetComponentData<Owner>(lane).m_Owner;
			if (em.HasComponent<NcTwist>(owner) && em.HasComponent<Curve>(owner))
			{
				var bezier = em.GetComponentData<Curve>(owner).m_Bezier;
				MathUtils.Distance(bezier, position, out float t);
				return TwistMath.RollDegrees(
					TwistMath.Sample(em.GetComponentData<NcTwist>(owner), t),
					forward, MathUtils.Tangent(bezier, t));
			}

			// Node lanes blend between whatever their two ends meet.
			if (!em.HasComponent<Node>(owner) || !em.HasComponent<Lane>(lane) || !em.HasComponent<Curve>(lane))
				return 0f;

			var laneData = em.GetComponentData<Lane>(lane);
			MathUtils.Distance(em.GetComponentData<Curve>(lane).m_Bezier, position, out float laneT);
			return math.lerp(
				EndRoll(ends, laneData.m_StartNode, forward),
				EndRoll(ends, laneData.m_EndNode, forward),
				laneT);
		}

		private static float EndRoll(NativeParallelHashMap<PathNode, LaneEnd> ends, PathNode pathNode, float3 forward)
			=> ends.TryGetValue(pathNode, out var end)
				? TwistMath.RollDegrees(end.Twist, forward, end.EdgeTangent)
				: 0f;
	}
}
