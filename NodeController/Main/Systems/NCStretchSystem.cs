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
	using NodeController.Domain.Components;

	/// <summary>
	/// Runs after LaneSystem (Modification4B) to post-process EdgeGeometry and sub-lane
	/// curves for any edges that have a user-specified stretch or twist factor.
	///
	/// Twist applies a banked height gradient to the road surface (EdgeGeometry corners) AND
	/// to each sub-lane Curve proportionally to the lane's lateral distance from the centreline,
	/// so rail/track lanes tilt together with the ballast mesh.
	/// </summary>
	public partial class NCStretchSystem : GameSystemBase
	{
		private EntityQuery m_Query;

		protected override void OnCreate()
		{
			base.OnCreate();

			// Only process edges where geometry was just recalculated (Updated)
			// AND we have at least one stretch/twist override stored.
			m_Query = new EntityQueryBuilder(Unity.Collections.Allocator.Temp)
				.WithAll<EdgeGeometry, StartNodeGeometry, EndNodeGeometry, Updated>()
				.WithAny<NC_Stretch, NC_Twist>()
				.Build(this);

			RequireForUpdate(m_Query);
		}

		protected override void OnUpdate()
		{
			var entities = m_Query.ToEntityArray(Allocator.Temp);
			try
			{
				foreach (var entity in entities)
				{
					var stretchComp = EntityManager.HasComponent<NC_Stretch>(entity)
						? EntityManager.GetComponentData<NC_Stretch>(entity)
						: new NC_Stretch { m_StartStretch = 1f, m_EndStretch = 1f };
					var twistComp = EntityManager.HasComponent<NC_Twist>(entity)
						? EntityManager.GetComponentData<NC_Twist>(entity)
						: new NC_Twist();
					var geo = EntityManager.GetComponentData<EdgeGeometry>(entity);

					bool startChanged = math.abs(stretchComp.m_StartStretch - 1f) > 0.0005f
					                 || math.abs(twistComp.m_StartTwist) > 0.0005f;
					bool endChanged   = math.abs(stretchComp.m_EndStretch   - 1f) > 0.0005f
					                 || math.abs(twistComp.m_EndTwist)   > 0.0005f;

					if (!startChanged && !endChanged)
						continue;

					if (startChanged)
					{
						ApplyStartStretch(ref geo, stretchComp.m_StartStretch);
						if (math.abs(twistComp.m_StartTwist) > 0.0005f)
						{
							var halfWidth = math.length(
								(geo.m_Start.m_Left.a - geo.m_Start.m_Right.a).xz) * 0.5f;
							var hDelta = halfWidth * math.tan(math.radians(twistComp.m_StartTwist));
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
						ApplyEndStretch(ref geo, stretchComp.m_EndStretch);
						if (math.abs(twistComp.m_EndTwist) > 0.0005f)
						{
							var halfWidth = math.length(
								(geo.m_End.m_Left.d - geo.m_End.m_Right.d).xz) * 0.5f;
							var hDelta = halfWidth * math.tan(math.radians(twistComp.m_EndTwist));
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

if (math.abs(twistComp.m_StartTwist) > 0.0005f)
						{
							var tang  = math.normalizesafe((edgeCurve.b - edgeCurve.a).xz);
							var perp  = new float2(-tang.y, tang.x);
							var slope = math.tan(math.radians(twistComp.m_StartTwist));
							var lat   = math.dot((laneCurve.m_Bezier.a - edgeCurve.a).xz, perp);
							var dy    = lat * slope;
							laneCurve.m_Bezier.a += new float3(0, dy, 0);
							laneCurve.m_Bezier.b += new float3(0, dy, 0);
							laneChanged = true;
						}

							if (math.abs(twistComp.m_EndTwist) > 0.0005f)
							{
								var tang  = math.normalizesafe((edgeCurve.d - edgeCurve.c).xz);
								var perp  = new float2(-tang.y, tang.x);
								var slope = math.tan(math.radians(twistComp.m_EndTwist));
								var lat   = math.dot((laneCurve.m_Bezier.d - edgeCurve.d).xz, perp);
								var dy    = lat * slope;
								laneCurve.m_Bezier.d += new float3(0, dy, 0);
								laneCurve.m_Bezier.c += new float3(0, dy, 0);
								laneChanged = true;
							}

							if (laneChanged)
								EntityManager.SetComponentData(laneEntity, laneCurve);
						}
					}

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
		/// Tracks originals in <see cref="NC_CompositionOverride"/> for cleanup.
		/// </summary>
		private void PatchCompositionLanes(Entity edge, NC_Twist stretch)
		{
			if (!EntityManager.HasComponent<Composition>(edge)) return;

			var comp = EntityManager.GetComponentData<Composition>(edge);

			bool hasOver = EntityManager.HasComponent<NC_CompositionOverride>(edge);
			var over = hasOver
				? EntityManager.GetComponentData<NC_CompositionOverride>(edge)
				: new NC_CompositionOverride
				{
					m_OriginalStart = comp.m_StartNode,
					m_OriginalEnd   = comp.m_EndNode,
					m_CustomStart   = Entity.Null,
					m_CustomEnd     = Entity.Null,
				};

			bool compChanged = false;

			// --- start node ---
			if (math.abs(stretch.m_StartTwist) > 0.0005f)
			{
				float slope = math.tan(math.radians(stretch.m_StartTwist));
				// destroy stale clone
				if (over.m_CustomStart != Entity.Null && EntityManager.Exists(over.m_CustomStart))
					EntityManager.DestroyEntity(over.m_CustomStart);

				Entity src = (over.m_OriginalStart != Entity.Null && EntityManager.Exists(over.m_OriginalStart))
					? over.m_OriginalStart : comp.m_StartNode;
				over.m_OriginalStart = src;

				Entity clone = EntityManager.Instantiate(src);
				// prevent game systems from treating our clone as a new net composition
				if (EntityManager.HasComponent<Game.Common.Created>(clone))
					EntityManager.RemoveComponent<Game.Common.Created>(clone);
				if (EntityManager.HasComponent<Game.Common.Updated>(clone))
					EntityManager.RemoveComponent<Game.Common.Updated>(clone);

				if (EntityManager.HasBuffer<Game.Prefabs.NetCompositionLane>(clone))
				{
					var lanes = EntityManager.GetBuffer<Game.Prefabs.NetCompositionLane>(clone);
					for (int j = 0; j < lanes.Length; j++)
					{
						var l = lanes[j];
						l.m_Position.y = l.m_Position.x * slope;
						lanes[j] = l;
					}
				}

				over.m_CustomStart = clone;
				comp.m_StartNode   = clone;
				compChanged = true;
			}
			else if (over.m_CustomStart != Entity.Null)
			{
				// twist removed — restore original
				comp.m_StartNode = over.m_OriginalStart;
				if (EntityManager.Exists(over.m_CustomStart))
					EntityManager.DestroyEntity(over.m_CustomStart);
				over.m_CustomStart = Entity.Null;
				compChanged = true;
			}

			// --- end node ---
			if (math.abs(stretch.m_EndTwist) > 0.0005f)
			{
				float slope = math.tan(math.radians(stretch.m_EndTwist));
				if (over.m_CustomEnd != Entity.Null && EntityManager.Exists(over.m_CustomEnd))
					EntityManager.DestroyEntity(over.m_CustomEnd);

				Entity src = (over.m_OriginalEnd != Entity.Null && EntityManager.Exists(over.m_OriginalEnd))
					? over.m_OriginalEnd : comp.m_EndNode;
				over.m_OriginalEnd = src;

				Entity clone = EntityManager.Instantiate(src);
				if (EntityManager.HasComponent<Game.Common.Created>(clone))
					EntityManager.RemoveComponent<Game.Common.Created>(clone);
				if (EntityManager.HasComponent<Game.Common.Updated>(clone))
					EntityManager.RemoveComponent<Game.Common.Updated>(clone);

				if (EntityManager.HasBuffer<Game.Prefabs.NetCompositionLane>(clone))
				{
					var lanes = EntityManager.GetBuffer<Game.Prefabs.NetCompositionLane>(clone);
					for (int j = 0; j < lanes.Length; j++)
					{
						var l = lanes[j];
						l.m_Position.y = l.m_Position.x * slope;
						lanes[j] = l;
					}
				}

				over.m_CustomEnd = clone;
				comp.m_EndNode   = clone;
				compChanged = true;
			}
			else if (over.m_CustomEnd != Entity.Null)
			{
				comp.m_EndNode = over.m_OriginalEnd;
				if (EntityManager.Exists(over.m_CustomEnd))
					EntityManager.DestroyEntity(over.m_CustomEnd);
				over.m_CustomEnd = Entity.Null;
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
