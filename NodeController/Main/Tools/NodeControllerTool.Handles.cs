namespace NodeController.Main.Tools {
	using System.Collections.Generic;
	using Game.Common;
	using Unity.Collections;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Components;
	using NodeController.Domain.Common;

	public partial class NodeControllerTool
	{
		private NativeList<Entity> m_Handles;

		public bool HasHandles => m_Handles.IsCreated && m_Handles.Length > 0;


		private void InitializeHandles()
		{
			m_Handles = new NativeList<Entity>(16, Allocator.Persistent);
		}

		private void DisposeHandles()
		{
			DestroyAllHandles();
			if (m_Handles.IsCreated) m_Handles.Dispose();
		}

		private void CleanupHandles()
		{
			DestroyAllHandles();
		}


		public Entity CreatePositionHandle(
			Entity linkedNode, Entity linkedEdge, int key,
			float3 position, HandleTypeFlags typeFlags,
			float radius = NC_Handle.PrimaryRadius)
		{
			var handle = EntityManager.CreateEntity();

			EntityManager.AddComponentData(handle,
				NC_Handle.Create(typeFlags | HandleTypeFlags.Position, radius));

			EntityManager.AddComponentData(handle, new NC_HandleLink
			{
				LinkedNode = linkedNode,
				LinkedEdge = linkedEdge,
				Key = key,
			});

			EntityManager.AddComponentData(handle, new NC_HandlePosition
			{
				Position = position,
				Rotation = quaternion.identity,
			});

			m_Handles.Add(handle);
			return handle;
		}

		public Entity CreateRotationHandle(
			Entity linkedNode, Entity linkedEdge, int key,
			float3 position, HandleTypeFlags typeFlags,
			float hitRadius = NC_Handle.PrimaryRadius)
		{
			var handle = EntityManager.CreateEntity();

			EntityManager.AddComponentData(handle,
				NC_Handle.Create(
					typeFlags | HandleTypeFlags.Rotation | HandleTypeFlags.Ring,
					hitRadius));

			EntityManager.AddComponentData(handle, new NC_HandleLink
			{
				LinkedNode = linkedNode,
				LinkedEdge = linkedEdge,
				Key = key,
			});

			EntityManager.AddComponentData(handle, new NC_HandlePosition
			{
				Position = position,
				Rotation = quaternion.identity,
			});

			m_Handles.Add(handle);
			return handle;
		}


		public void DestroyAllHandles()
		{
			if (!m_Handles.IsCreated) return;

			for (int i = 0; i < m_Handles.Length; i++)
			{
				var handle = m_Handles[i];
				if (EntityManager.Exists(handle))
					EntityManager.DestroyEntity(handle);
			}

			m_Handles.Clear();
		}

		public void SyncHandlePositions(List<SegmentEndData> segEnds)
		{
			if (!m_Handles.IsCreated || m_Handles.Length == 0) return;

			var edgeMap = new Dictionary<Entity, SegmentEndData>(segEnds.Count);
			foreach (var seg in segEnds)
				edgeMap[seg.SegmentEntity] = seg;

			for (int i = 0; i < m_Handles.Length; i++)
			{
				var handle = m_Handles[i];
				if (!EntityManager.Exists(handle)) continue;

				var link = EntityManager.GetComponentData<NC_HandleLink>(handle);
				if (!edgeMap.TryGetValue(link.LinkedEdge, out var segEnd)) continue;

				var data = EntityManager.GetComponentData<NC_Handle>(handle);
				float3 newPos;
				if (data.HasAnyFlag(HandleTypeFlags.Corner))
				{
					newPos = data.HasAnyFlag(HandleTypeFlags.LeftSide)
						? segEnd.LeftCornerPos
						: segEnd.RightCornerPos;
				}
				else
				{
					newPos = segEnd.Position;
				}

				var pos = EntityManager.GetComponentData<NC_HandlePosition>(handle);
				if (math.any(pos.Position != newPos))
				{
					pos.Position = newPos;
					EntityManager.SetComponentData(handle, pos);
				}
			}
		}


		public Entity GetClosestHandleFromRay()
		{
			if (!m_Handles.IsCreated || m_Handles.Length == 0)
				return Entity.Null;

			var closestHandle = Entity.Null;
			var closestT = float.MaxValue;

			for (int i = 0; i < m_Handles.Length; i++)
			{
				var handleEntity = m_Handles[i];
				if (!EntityManager.Exists(handleEntity)) continue;

				var handleData = EntityManager
					.GetComponentData<NC_Handle>(handleEntity);
				var handlePos = EntityManager
					.GetComponentData<NC_HandlePosition>(handleEntity);
				var radius = handleData.Radius > 0f
					? handleData.Radius : NC_Handle.PrimaryRadius;

				float t;

				if (handleData.HasAnyFlag(HandleTypeFlags.Ring))
				{
					if (RayRingTest(handlePos.Position, radius, 1.5f, out t))
					{
						if (t < closestT)
						{
							closestT = t;
							closestHandle = handleEntity;
						}
					}
				}
				else
				{
					if (RaySphereTest(handlePos.Position, radius, out t))
					{
						if (t < closestT)
						{
							closestT = t;
							closestHandle = handleEntity;
						}
					}
				}
			}

			return closestHandle;
		}


		public void AddHighlight(Entity entity, NC_Highlighted data)
		{
			if (entity == Entity.Null || !EntityManager.Exists(entity))
				return;
			EntityManager.AddComponentData(entity, data);
			var ecb = toolOutputBarrier.CreateCommandBuffer();
			MarkEntityBatchesOnly(ecb, entity);
		}

		public void RemoveHighlight(Entity entity)
		{
			if (entity == Entity.Null || !EntityManager.Exists(entity))
				return;
			if (EntityManager.HasComponent<NC_Highlighted>(entity))
				EntityManager.RemoveComponent<NC_Highlighted>(entity);
			if (!EntityManager.HasComponent<BatchesUpdated>(entity))
				EntityManager.AddComponent<BatchesUpdated>(entity);
		}

	}
}
