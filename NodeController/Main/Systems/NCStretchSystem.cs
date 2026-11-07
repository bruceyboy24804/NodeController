using Colossal.Mathematics;
using Game;

namespace NodeController.Main.Systems {
	using Game;
	using Game.Common;
	using Game.Net;
	using Colossal.Mathematics;
	using Unity.Collections;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Domain.Components;

	/// <summary>
	/// Runs after LaneSystem (Modification4B) to post-process EdgeGeometry and sub-lane
	/// curves for any edges that have a user-specified stretch or twist factor.
	///
	/// Twist applies a banked height gradient to the road surface (EdgeGeometry corners) AND
	/// to each sub-lane Curve proportionally to the lane's lateral distance from the centreline,
	/// so rail/track lanes tilt together with the ballast mesh.
	/// </summary>
	public partial class NcStretchSystem : GameSystemBase
	{
		private EntityQuery _mQuery;

		protected override void OnCreate()
		{
			base.OnCreate();

			// Only process edges where geometry was just recalculated (Updated)
			// AND we have at least one stretch/twist override stored.
			_mQuery = new EntityQueryBuilder(Unity.Collections.Allocator.Temp)
				.WithAll<EdgeGeometry, StartNodeGeometry, EndNodeGeometry, Updated>()
				.WithAny<NcStretch, NcTwist>()
				.Build(this);

			RequireForUpdate(_mQuery);
		}

		protected override void OnUpdate()
		{
			var entities = _mQuery.ToEntityArray(Allocator.Temp);
			try
			{
				foreach (var entity in entities)
				{
					var stretchComp = EntityManager.HasComponent<NcStretch>(entity)
						? EntityManager.GetComponentData<NcStretch>(entity)
						: new NcStretch { MStartStretch = 1f, MEndStretch = 1f };
					var twistComp = EntityManager.HasComponent<NcTwist>(entity)
						? EntityManager.GetComponentData<NcTwist>(entity)
						: new NcTwist();
					var geo = EntityManager.GetComponentData<EdgeGeometry>(entity);

					bool startChanged = math.abs(stretchComp.MStartStretch - 1f) > 0.0005f
					                 || math.abs(twistComp.MStartTwist) > 0.0005f;
					bool endChanged   = math.abs(stretchComp.MEndStretch   - 1f) > 0.0005f
					                 || math.abs(twistComp.MEndTwist)   > 0.0005f;

					if (!startChanged && !endChanged)
						continue;

					if (startChanged)
						ApplyStartStretch(ref geo, stretchComp.MStartStretch);
					if (endChanged)
						ApplyEndStretch(ref geo, stretchComp.MEndStretch);

					float startHeight = HalfWidthHeight(geo.m_Start.m_Left.a, geo.m_Start.m_Right.a, twistComp.MStartTwist);
					float endHeight = HalfWidthHeight(geo.m_End.m_Left.d, geo.m_End.m_Right.d, twistComp.MEndTwist);
					ApplyEdgeTwist(ref geo, startHeight, endHeight);

					if (math.abs(twistComp.MStartTwist) > 0.0005f)
					{
						var ng = EntityManager.GetComponentData<StartNodeGeometry>(entity);
						ApplyNodeTwistStart(ref ng, startHeight);
						EntityManager.SetComponentData(entity, ng);
					}
					if (math.abs(twistComp.MEndTwist) > 0.0005f)
					{
						var ng = EntityManager.GetComponentData<EndNodeGeometry>(entity);
						ApplyNodeTwistEnd(ref ng, endHeight);
						EntityManager.SetComponentData(entity, ng);
					}

					EntityManager.SetComponentData(entity, geo);

					// Apply twist to each sub-lane curve so track/rail lanes tilt with the surface
					if (EntityManager.HasBuffer<SubLane>(entity))
					{
						var edgeCurve = EntityManager.GetComponentData<Curve>(entity).m_Bezier;
						var subLanes  = EntityManager.GetBuffer<SubLane>(entity, isReadOnly: true);
						for (int i = 0; i < subLanes.Length; i++)
						{
							var laneEntity = subLanes[i].m_SubLane;
							if (!EntityManager.HasComponent<Curve>(laneEntity)) continue;

							var laneCurve = EntityManager.GetComponentData<Curve>(laneEntity);
							var delta = EntityManager.HasComponent<EdgeLane>(laneEntity)
								? EntityManager.GetComponentData<EdgeLane>(laneEntity).m_EdgeDelta
								: new float2(0f, 1f);

							float startDy = LaneHeight(edgeCurve, delta.x, laneCurve.m_Bezier.a, twistComp);
							float endDy = LaneHeight(edgeCurve, delta.y, laneCurve.m_Bezier.d, twistComp);
							laneCurve.m_Bezier.a.y += startDy;
							laneCurve.m_Bezier.b.y += math.lerp(startDy, endDy, 1f / 3f);
							laneCurve.m_Bezier.c.y += math.lerp(startDy, endDy, 2f / 3f);
							laneCurve.m_Bezier.d.y += endDy;
							EntityManager.SetComponentData(laneEntity, laneCurve);
						}
					}

					// Node lanes are built separately, so make them meet the adjusted edge lanes.
					AlignNodeLanes(entity, twistComp);
				}
			}
			finally
			{
				entities.Dispose();
			}
		}

		/// <summary>
		/// Moves each track lane of the edge's nodes to the height of the edge lane it joins.
		/// Heights are set absolutely, so running again on unchanged lanes does nothing.
		/// Only twisted ends are visited, and only joining lane ends move.
		/// </summary>
		private void AlignNodeLanes(Entity edge, NcTwist twist)
		{
			if (!EntityManager.HasBuffer<SubLane>(edge) || !EntityManager.HasComponent<Edge>(edge)) return;
			var ends = EntityManager.GetComponentData<Edge>(edge);

			var changed = new NativeList<Entity>(Allocator.Temp);
			var edgeLanes = EntityManager.GetBuffer<SubLane>(edge, isReadOnly: true);
			if (math.abs(twist.MStartTwist) > 0.0005f) AlignLanesAtNode(edgeLanes, ends.m_Start, changed);
			if (math.abs(twist.MEndTwist) > 0.0005f) AlignLanesAtNode(edgeLanes, ends.m_End, changed);

			foreach (var lane in changed)
				EntityManager.AddComponent<BatchesUpdated>(lane);
			changed.Dispose();
		}

		private void AlignLanesAtNode(DynamicBuffer<SubLane> edgeLanes, Entity node, NativeList<Entity> changed)
		{
			if (!EntityManager.HasBuffer<SubLane>(node)) return;
			var nodeLanes = EntityManager.GetBuffer<SubLane>(node, isReadOnly: true);

			for (int n = 0; n < nodeLanes.Length; n++)
			{
				var nodeLaneEntity = nodeLanes[n].m_SubLane;
				if (!EntityManager.HasComponent<TrackLane>(nodeLaneEntity)
				    || !EntityManager.HasComponent<Lane>(nodeLaneEntity)
				    || !EntityManager.HasComponent<Curve>(nodeLaneEntity))
					continue;

				var nodeLane = EntityManager.GetComponentData<Lane>(nodeLaneEntity);
				var curve = EntityManager.GetComponentData<Curve>(nodeLaneEntity);
				bool moved = false;

				for (int e = 0; e < edgeLanes.Length; e++)
				{
					var edgeLaneEntity = edgeLanes[e].m_SubLane;
					if (!EntityManager.HasComponent<Lane>(edgeLaneEntity)
					    || !EntityManager.HasComponent<Curve>(edgeLaneEntity))
						continue;

					var edgeLane = EntityManager.GetComponentData<Lane>(edgeLaneEntity);
					var edgeBezier = EntityManager.GetComponentData<Curve>(edgeLaneEntity).m_Bezier;

					if (nodeLane.m_StartNode.Equals(edgeLane.m_EndNode))
						moved |= SetStartHeight(ref curve.m_Bezier, edgeBezier.d.y);
					else if (nodeLane.m_StartNode.Equals(edgeLane.m_StartNode))
						moved |= SetStartHeight(ref curve.m_Bezier, edgeBezier.a.y);

					if (nodeLane.m_EndNode.Equals(edgeLane.m_StartNode))
						moved |= SetEndHeight(ref curve.m_Bezier, edgeBezier.a.y);
					else if (nodeLane.m_EndNode.Equals(edgeLane.m_EndNode))
						moved |= SetEndHeight(ref curve.m_Bezier, edgeBezier.d.y);
				}

				if (moved)
				{
					EntityManager.SetComponentData(nodeLaneEntity, curve);
					changed.Add(nodeLaneEntity);
				}
			}
		}

		private static float HalfWidthHeight(float3 left, float3 right, float degrees)
			=> TwistMath.LateralHeight(math.length((left - right).xz) * 0.5f, degrees);

		private static float LaneHeight(Bezier4x3 edgeCurve, float t, float3 lanePoint, NcTwist twist)
		{
			var tangent = math.normalizesafe(MathUtils.Tangent(edgeCurve, t).xz);
			var left = new float2(-tangent.y, tangent.x);
			float lateral = math.dot((lanePoint - MathUtils.Position(edgeCurve, t)).xz, left);
			return TwistMath.LateralHeight(lateral, TwistMath.Sample(twist, t));
		}

		private static bool SetStartHeight(ref Bezier4x3 bezier, float y)
		{
			float dy = y - bezier.a.y;
			if (math.abs(dy) < 0.0005f) return false;
			bezier.a.y += dy;
			bezier.b.y += dy;
			return true;
		}

		private static bool SetEndHeight(ref Bezier4x3 bezier, float y)
		{
			float dy = y - bezier.d.y;
			if (math.abs(dy) < 0.0005f) return false;
			bezier.d.y += dy;
			bezier.c.y += dy;
			return true;
		}

		// ------------------------------------------------------------------ helpers

		/// <summary>
		/// Scales the two corner points (and their adjacent control points) at the
		/// start-node end of the edge outward from the road centre on the xz plane.
		/// </summary>
		private static void ApplyStartStretch(ref EdgeGeometry geo, float stretch)
		{
			// Corner positions at the start node
			var leftA  = geo.m_Start.m_Left.a;
			var rightA = geo.m_Start.m_Right.a;
			var centerA = (leftA + rightA) * 0.5f;
			geo.m_Start.m_Left.a  = ScaleLateral(leftA,  centerA, stretch);
			geo.m_Start.m_Right.a = ScaleLateral(rightA, centerA, stretch);

			// First inner control points — scale from their own centre so the
			// tangent angles are preserved reasonable.
			var leftB  = geo.m_Start.m_Left.b;
			var rightB = geo.m_Start.m_Right.b;
			var centerB = (leftB + rightB) * 0.5f;
			geo.m_Start.m_Left.b  = ScaleLateral(leftB,  centerB, stretch);
			geo.m_Start.m_Right.b = ScaleLateral(rightB, centerB, stretch);

			// Recompute length estimate stored alongside the segment
			geo.m_Start.m_Length.x = MathUtils.Length(geo.m_Start.m_Left);
			geo.m_Start.m_Length.y = MathUtils.Length(geo.m_Start.m_Right);
		}

		/// <summary>
		/// Scales the two corner points (and their adjacent control points) at the
		/// end-node end of the edge outward from the road centre on the xz plane.
		/// </summary>
		private static void ApplyEndStretch(ref EdgeGeometry geo, float stretch)
		{
			// Corner positions at the end node
			var leftD  = geo.m_End.m_Left.d;
			var rightD = geo.m_End.m_Right.d;
			var centerD = (leftD + rightD) * 0.5f;
			geo.m_End.m_Left.d  = ScaleLateral(leftD,  centerD, stretch);
			geo.m_End.m_Right.d = ScaleLateral(rightD, centerD, stretch);

			// Last inner control points
			var leftC  = geo.m_End.m_Left.c;
			var rightC = geo.m_End.m_Right.c;
			var centerC = (leftC + rightC) * 0.5f;
			geo.m_End.m_Left.c  = ScaleLateral(leftC,  centerC, stretch);
			geo.m_End.m_Right.c = ScaleLateral(rightC, centerC, stretch);

			// Recompute length estimate
			geo.m_End.m_Length.x = MathUtils.Length(geo.m_End.m_Left);
			geo.m_End.m_Length.y = MathUtils.Length(geo.m_End.m_Right);
		}

		/// <summary>
		/// Scales a point laterally (xz) away from a centre point by <paramref name="scale"/>,
		/// leaving the Y (height) component unchanged.
		/// </summary>
		private static float3 ScaleLateral(float3 pos, float3 center, float scale)
		{
			return new float3(
				center.x + (pos.x - center.x) * scale,
				pos.y,
				center.z + (pos.z - center.z) * scale
			);
		}

		// ------------------------------------------------------------------ twist helpers

		/// <summary>
		/// Banks the edge's left and right curves, easing from the start height to the end
		/// height through the mid-edge point the two geometry segments share.
		/// </summary>
		private static void ApplyEdgeTwist(ref EdgeGeometry geo, float startHeight, float endHeight)
		{
			float mid = (startHeight + endHeight) * 0.5f;
			RaiseSegment(ref geo.m_Start, startHeight, mid);
			RaiseSegment(ref geo.m_End, mid, endHeight);
		}

		private static void RaiseSegment(ref Segment segment, float from, float to)
		{
			Raise(ref segment.m_Left, from, to);
			Raise(ref segment.m_Right, -from, -to);
			segment.m_Length.x = MathUtils.Length(segment.m_Left);
			segment.m_Length.y = MathUtils.Length(segment.m_Right);
		}

		private static void Raise(ref Bezier4x3 curve, float from, float to)
		{
			curve.a.y += from;
			curve.b.y += math.lerp(from, to, 1f / 3f);
			curve.c.y += math.lerp(from, to, 2f / 3f);
			curve.d.y += to;
		}

		/// <summary>
		/// Applies the pre-computed height delta to the edge-boundary corners (.a) of the
		/// StartNodeGeometry fan so the node surface matches the twisted edge body.
		/// m_Left fan = left side of road (rises), m_Right fan = right side (falls).
		/// </summary>
		private static void ApplyNodeTwistStart(ref StartNodeGeometry ng, float hDelta)
		{
			// Each Segment in the fan: .a is the edge-boundary end, .b is the first control point.
			ng.m_Geometry.m_Left.m_Left.a  += new float3(0, +hDelta, 0);
			ng.m_Geometry.m_Left.m_Right.a += new float3(0, +hDelta, 0);
			ng.m_Geometry.m_Left.m_Left.b  += new float3(0, +hDelta, 0);
			ng.m_Geometry.m_Left.m_Right.b += new float3(0, +hDelta, 0);

			ng.m_Geometry.m_Right.m_Left.a  += new float3(0, -hDelta, 0);
			ng.m_Geometry.m_Right.m_Right.a += new float3(0, -hDelta, 0);
			ng.m_Geometry.m_Right.m_Left.b  += new float3(0, -hDelta, 0);
			ng.m_Geometry.m_Right.m_Right.b += new float3(0, -hDelta, 0);

			// Middle spine — leave unchanged (it's the centre Y)
		}

		/// <summary>
		/// Same as ApplyNodeTwistStart but for the end-node fan where the edge boundary is at .d/.c.
		/// </summary>
		private static void ApplyNodeTwistEnd(ref EndNodeGeometry ng, float hDelta)
		{
			ng.m_Geometry.m_Left.m_Left.d  += new float3(0, +hDelta, 0);
			ng.m_Geometry.m_Left.m_Right.d += new float3(0, +hDelta, 0);
			ng.m_Geometry.m_Left.m_Left.c  += new float3(0, +hDelta, 0);
			ng.m_Geometry.m_Left.m_Right.c += new float3(0, +hDelta, 0);

			ng.m_Geometry.m_Right.m_Left.d  += new float3(0, -hDelta, 0);
			ng.m_Geometry.m_Right.m_Right.d += new float3(0, -hDelta, 0);
			ng.m_Geometry.m_Right.m_Left.c  += new float3(0, -hDelta, 0);
			ng.m_Geometry.m_Right.m_Right.c += new float3(0, -hDelta, 0);
		}
	}
}
