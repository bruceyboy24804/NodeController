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
	/// Runs after GeometrySystem (Modification4) and SecondaryLaneSystem (Modification4B) to
	/// post-process EdgeGeometry for any edges that have independent per-corner position offsets.
	///
	/// Each corner can be moved independently in world space, unlike the normal FreeForm endpoint
	/// drag which moves both corners together (the whole bezier midpoint).
	/// </summary>
	public partial class NcCornerOffsetSystem : GameSystemBase
	{
		private EntityQuery _query;

		protected override void OnCreate()
		{
			base.OnCreate();

			_query = new EntityQueryBuilder(Unity.Collections.Allocator.Temp)
				.WithAll<EdgeGeometry, StartNodeGeometry, EndNodeGeometry, Updated>()
				.WithAll<NcCornerOffset>()
				.Build(this);

			RequireForUpdate(_query);
		}

		protected override void OnUpdate()
		{
			var entities = _query.ToEntityArray(Allocator.Temp);
			try
			{
				foreach (var entity in entities)
				{
					var offset = EntityManager.GetComponentData<NcCornerOffset>(entity);
					if (offset.IsZero) continue;

					var geo = EntityManager.GetComponentData<EdgeGeometry>(entity);

					if (math.any(offset.StartLeft  != float3.zero) ||
					    math.any(offset.StartRight != float3.zero))
					{
						ApplyStartCorners(ref geo, offset.StartLeft, offset.StartRight);
					}

					if (math.any(offset.EndLeft  != float3.zero) ||
					    math.any(offset.EndRight != float3.zero))
					{
						ApplyEndCorners(ref geo, offset.EndLeft, offset.EndRight);
					}

					EntityManager.SetComponentData(entity, geo);

					// Propagate to node geometry so the intersection surface matches
					if (math.any(offset.StartLeft != float3.zero) ||
					    math.any(offset.StartRight != float3.zero))
					{
						if (EntityManager.HasComponent<StartNodeGeometry>(entity))
						{
							var ng = EntityManager.GetComponentData<StartNodeGeometry>(entity);
							ApplyNodeCornersStart(ref ng, offset.StartLeft, offset.StartRight);
							EntityManager.SetComponentData(entity, ng);
						}
					}

					if (math.any(offset.EndLeft != float3.zero) ||
					    math.any(offset.EndRight != float3.zero))
					{
						if (EntityManager.HasComponent<EndNodeGeometry>(entity))
						{
							var ng = EntityManager.GetComponentData<EndNodeGeometry>(entity);
							ApplyNodeCornersEnd(ref ng, offset.EndLeft, offset.EndRight);
							EntityManager.SetComponentData(entity, ng);
						}
					}
				}
			}
			finally
			{
				entities.Dispose();
			}
		}

		/// <summary>Applies per-corner world offsets to the start-node end of EdgeGeometry.</summary>
		private static void ApplyStartCorners(ref EdgeGeometry geo, float3 leftOffset, float3 rightOffset)
		{
			geo.m_Start.m_Left.a  += leftOffset;
			geo.m_Start.m_Left.b  += leftOffset;
			geo.m_Start.m_Right.a += rightOffset;
			geo.m_Start.m_Right.b += rightOffset;
			geo.m_Start.m_Length.x = MathUtils.Length(geo.m_Start.m_Left);
			geo.m_Start.m_Length.y = MathUtils.Length(geo.m_Start.m_Right);
		}

		/// <summary>Applies per-corner world offsets to the end-node end of EdgeGeometry.</summary>
		private static void ApplyEndCorners(ref EdgeGeometry geo, float3 leftOffset, float3 rightOffset)
		{
			geo.m_End.m_Left.d  += leftOffset;
			geo.m_End.m_Left.c  += leftOffset;
			geo.m_End.m_Right.d += rightOffset;
			geo.m_End.m_Right.c += rightOffset;
			geo.m_End.m_Length.x = MathUtils.Length(geo.m_End.m_Left);
			geo.m_End.m_Length.y = MathUtils.Length(geo.m_End.m_Right);
		}

		/// <summary>Propagates corner offsets to the start-node geometry fan.</summary>
		private static void ApplyNodeCornersStart(ref StartNodeGeometry ng, float3 leftOffset, float3 rightOffset)
		{
			ng.m_Geometry.m_Left.m_Left.a  += leftOffset;
			ng.m_Geometry.m_Left.m_Left.b  += leftOffset;
			ng.m_Geometry.m_Right.m_Left.a += rightOffset;
			ng.m_Geometry.m_Right.m_Left.b += rightOffset;
		}

		/// <summary>Propagates corner offsets to the end-node geometry fan.</summary>
		private static void ApplyNodeCornersEnd(ref EndNodeGeometry ng, float3 leftOffset, float3 rightOffset)
		{
			ng.m_Geometry.m_Left.m_Right.d  += leftOffset;
			ng.m_Geometry.m_Left.m_Right.c  += leftOffset;
			ng.m_Geometry.m_Right.m_Right.d += rightOffset;
			ng.m_Geometry.m_Right.m_Right.c += rightOffset;
		}
	}
}
