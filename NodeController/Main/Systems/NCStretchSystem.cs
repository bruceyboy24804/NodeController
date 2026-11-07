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
					{
						ApplyStartStretch(ref geo, stretchComp.MStartStretch);
						if (math.abs(twistComp.MStartTwist) > 0.0005f)
						{
							var halfWidth = math.length(
								(geo.m_Start.m_Left.a - geo.m_Start.m_Right.a).xz) * 0.5f;
							var hDelta = halfWidth * math.tan(math.radians(twistComp.MStartTwist));
							ApplyStartTwist(ref geo, hDelta);
							if (EntityManager.HasComponent<StartNodeGeometry>(entity))
							{
								var ng = EntityManager.GetComponentData<StartNodeGeometry>(entity);
								ApplyNodeTwistStart(ref ng, hDelta);
								EntityManager.SetComponentData(entity, ng);
							}
						}
					}

					if (endChanged)
					{
						ApplyEndStretch(ref geo, stretchComp.MEndStretch);
						if (math.abs(twistComp.MEndTwist) > 0.0005f)
						{
							var halfWidth = math.length(
								(geo.m_End.m_Left.d - geo.m_End.m_Right.d).xz) * 0.5f;
							var hDelta = halfWidth * math.tan(math.radians(twistComp.MEndTwist));
							ApplyEndTwist(ref geo, hDelta);
							if (EntityManager.HasComponent<EndNodeGeometry>(entity))
							{
								var ng = EntityManager.GetComponentData<EndNodeGeometry>(entity);
								ApplyNodeTwistEnd(ref ng, hDelta);
								EntityManager.SetComponentData(entity, ng);
							}
						}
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
							bool laneChanged = false;

if (math.abs(twistComp.MStartTwist) > 0.0005f)
						{
							var tang  = math.normalizesafe((edgeCurve.b - edgeCurve.a).xz);
							var perp  = new float2(-tang.y, tang.x);
							var lat   = math.dot((laneCurve.m_Bezier.a - edgeCurve.a).xz, perp);
							var dy    = TwistMath.LateralHeight(lat, twistComp.MStartTwist);
							laneCurve.m_Bezier.a += new float3(0, dy, 0);
							laneCurve.m_Bezier.b += new float3(0, dy, 0);
							laneChanged = true;
						}

							if (math.abs(twistComp.MEndTwist) > 0.0005f)
							{
								var tang  = math.normalizesafe((edgeCurve.d - edgeCurve.c).xz);
								var perp  = new float2(-tang.y, tang.x);
								var lat   = math.dot((laneCurve.m_Bezier.d - edgeCurve.d).xz, perp);
								var dy    = TwistMath.LateralHeight(lat, twistComp.MEndTwist);
								laneCurve.m_Bezier.d += new float3(0, dy, 0);
								laneCurve.m_Bezier.c += new float3(0, dy, 0);
								laneChanged = true;
							}

							if (laneChanged)
								EntityManager.SetComponentData(laneEntity, laneCurve);
						}
					}

					// Node lanes are built separately, so make them meet the adjusted edge lanes.
					AlignNodeLanes(entity, twistComp);

					// Clone the composition node entities and modify their NetCompositionLane
					// Y positions so rail/track rendering respects the twist angle.
					PatchCompositionLanes(entity, twistComp);
				}
			}
			finally
			{
				entities.Dispose();
			}
		}

		/// <summary>
		/// For each twisted end, clones the edge's Composition.m_StartNode / m_EndNode entity
		/// and sets <c>NetCompositionLane.m_Position.y = m_Position.x * tan(twist)</c> in the
		/// clone so the renderer places rails at the correct banked heights.
		/// Tracks originals in <see cref="NcCompositionOverride"/> for cleanup.
		/// </summary>
		private void PatchCompositionLanes(Entity edge, NcTwist stretch)
		{
			if (!EntityManager.HasComponent<Composition>(edge)) return;

			var comp = EntityManager.GetComponentData<Composition>(edge);

			bool hasOver = EntityManager.HasComponent<NcCompositionOverride>(edge);
			var over = hasOver
				? EntityManager.GetComponentData<NcCompositionOverride>(edge)
				: new NcCompositionOverride
				{
					MOriginalStart = comp.m_StartNode,
					MOriginalEnd   = comp.m_EndNode,
					MCustomStart   = Entity.Null,
					MCustomEnd     = Entity.Null,
				};

			bool compChanged = false;

			// --- start node ---
			if (math.abs(stretch.MStartTwist) > 0.0005f)
			{
				Entity src = (over.MOriginalStart != Entity.Null && EntityManager.Exists(over.MOriginalStart))
					? over.MOriginalStart : comp.m_StartNode;
				over.MOriginalStart = src;

				Entity clone = GetTwistedComposition(over.MCustomStart, src, stretch.MStartTwist);
				compChanged |= clone != over.MCustomStart || comp.m_StartNode != clone;
				over.MCustomStart = clone;
				comp.m_StartNode  = clone;
			}
			else if (over.MCustomStart != Entity.Null)
			{
				// twist removed — restore original
				comp.m_StartNode = over.MOriginalStart;
				if (EntityManager.Exists(over.MCustomStart))
					EntityManager.DestroyEntity(over.MCustomStart);
				over.MCustomStart = Entity.Null;
				compChanged = true;
			}

			// --- end node ---
			if (math.abs(stretch.MEndTwist) > 0.0005f)
			{
				Entity src = (over.MOriginalEnd != Entity.Null && EntityManager.Exists(over.MOriginalEnd))
					? over.MOriginalEnd : comp.m_EndNode;
				over.MOriginalEnd = src;

				Entity clone = GetTwistedComposition(over.MCustomEnd, src, stretch.MEndTwist);
				compChanged |= clone != over.MCustomEnd || comp.m_EndNode != clone;
				over.MCustomEnd = clone;
				comp.m_EndNode  = clone;
			}
			else if (over.MCustomEnd != Entity.Null)
			{
				comp.m_EndNode = over.MOriginalEnd;
				if (EntityManager.Exists(over.MCustomEnd))
					EntityManager.DestroyEntity(over.MCustomEnd);
				over.MCustomEnd = Entity.Null;
				compChanged = true;
			}

			if (compChanged)
			{
				EntityManager.SetComponentData(edge, comp);
				if (hasOver)
					EntityManager.SetComponentData(edge, over);
				else
					EntityManager.AddComponentData(edge, over);
			}
		}

		/// <summary>
		/// Returns <paramref name="existing"/> when it already holds the banked lane heights
		/// for <paramref name="degrees"/>; otherwise replaces it with a fresh clone of
		/// <paramref name="source"/>. Composition x is positive to the right.
		/// </summary>
		private Entity GetTwistedComposition(Entity existing, Entity source, float degrees)
		{
			bool hasLanes = EntityManager.HasBuffer<Game.Prefabs.NetCompositionLane>(source);
			if (existing != Entity.Null && EntityManager.Exists(existing))
			{
				if (hasLanes && MatchesTwist(existing, source, degrees))
					return existing;
				EntityManager.DestroyEntity(existing);
			}

			Entity clone = EntityManager.Instantiate(source);
			// prevent game systems from treating our clone as a new net composition
			if (EntityManager.HasComponent<Created>(clone))
				EntityManager.RemoveComponent<Created>(clone);
			if (EntityManager.HasComponent<Updated>(clone))
				EntityManager.RemoveComponent<Updated>(clone);

			if (hasLanes)
			{
				var lanes = EntityManager.GetBuffer<Game.Prefabs.NetCompositionLane>(clone);
				for (int j = 0; j < lanes.Length; j++)
				{
					var l = lanes[j];
					l.m_Position.y += TwistMath.LateralHeight(-l.m_Position.x, degrees);
					lanes[j] = l;
				}
			}
			return clone;
		}

		private bool MatchesTwist(Entity clone, Entity source, float degrees)
		{
			if (!EntityManager.HasBuffer<Game.Prefabs.NetCompositionLane>(clone)) return false;
			var cloned = EntityManager.GetBuffer<Game.Prefabs.NetCompositionLane>(clone, isReadOnly: true);
			var original = EntityManager.GetBuffer<Game.Prefabs.NetCompositionLane>(source, isReadOnly: true);
			if (cloned.Length != original.Length) return false;
			for (int i = 0; i < cloned.Length; i++)
			{
				float expected = original[i].m_Position.y
					+ TwistMath.LateralHeight(-original[i].m_Position.x, degrees);
				if (math.abs(cloned[i].m_Position.y - expected) > 0.0005f) return false;
			}
			return true;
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
		/// Banks the start-node end of the edge: raises the left corner and lowers the right
		/// corner (or vice versa) proportionally to half the road width, by <paramref name="degrees"/>.
		/// Positive degrees = left side rises.
		/// </summary>
		private static void ApplyStartTwist(ref EdgeGeometry geo, float hDelta)
		{
			geo.m_Start.m_Left.a  += new float3(0, +hDelta, 0);
			geo.m_Start.m_Right.a += new float3(0, -hDelta, 0);
			geo.m_Start.m_Left.b  += new float3(0, +hDelta, 0);
			geo.m_Start.m_Right.b += new float3(0, -hDelta, 0);

			geo.m_Start.m_Length.x = MathUtils.Length(geo.m_Start.m_Left);
			geo.m_Start.m_Length.y = MathUtils.Length(geo.m_Start.m_Right);
		}

		/// <summary>
		/// Banks the end-node end of the edge. Positive degrees = left side rises.
		/// </summary>
		private static void ApplyEndTwist(ref EdgeGeometry geo, float hDelta)
		{
			geo.m_End.m_Left.d  += new float3(0, +hDelta, 0);
			geo.m_End.m_Right.d += new float3(0, -hDelta, 0);
			geo.m_End.m_Left.c  += new float3(0, +hDelta, 0);
			geo.m_End.m_Right.c += new float3(0, -hDelta, 0);

			geo.m_End.m_Length.x = MathUtils.Length(geo.m_End.m_Left);
			geo.m_End.m_Length.y = MathUtils.Length(geo.m_End.m_Right);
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
