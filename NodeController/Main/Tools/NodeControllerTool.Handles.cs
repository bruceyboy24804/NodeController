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
		private HandleRegistry _handleRegistry;

		public bool HasHandles => _handleRegistry != null && _handleRegistry.HasHandles;

		private void InitializeHandles()
		{
			_handleRegistry = new HandleRegistry(this);
		}

		private void DisposeHandles()
		{
			_handleRegistry?.Dispose();
			_handleRegistry = null;
		}

		private void CleanupHandles()
		{
			_handleRegistry?.DestroyAllHandles();
		}


		public Entity CreatePositionHandle(
			Entity linkedNode, Entity linkedEdge, int key,
			float3 position, HandleTypeFlags typeFlags,
			float radius = NcHandle.PrimaryRadius)
		{
			return _handleRegistry.CreatePositionHandle(
				linkedNode, linkedEdge, key, position, typeFlags, radius);
		}

		public Entity CreateRotationHandle(
			Entity linkedNode, Entity linkedEdge, int key,
			float3 position, HandleTypeFlags typeFlags,
			float hitRadius = NcHandle.PrimaryRadius)
		{
			return _handleRegistry.CreateRotationHandle(
				linkedNode, linkedEdge, key, position, typeFlags, hitRadius);
		}


		public void DestroyAllHandles()
		{
			_handleRegistry?.DestroyAllHandles();
		}

		public void SyncHandlePositions(List<SegmentEndData> segEnds)
		{
			_handleRegistry?.SyncHandlePositions(segEnds);
		}


		public Entity GetClosestHandleFromRay()
		{
			return _handleRegistry?.GetClosestHandleFromRay() ?? Entity.Null;
		}


		public void AddHighlight(Entity entity, NcHighlighted data)
		{
			if (entity == Entity.Null || !EntityManager.Exists(entity))
				return;
			EntityManager.AddComponentData(entity, data);
			var ecb = _toolOutputBarrier.CreateCommandBuffer();
			MarkEntityBatchesOnly(ecb, entity);
		}

		public void RemoveHighlight(Entity entity)
		{
			if (entity == Entity.Null || !EntityManager.Exists(entity))
				return;
			if (EntityManager.HasComponent<NcHighlighted>(entity))
				EntityManager.RemoveComponent<NcHighlighted>(entity);
			if (!EntityManager.HasComponent<BatchesUpdated>(entity))
				EntityManager.AddComponent<BatchesUpdated>(entity);
		}

		private sealed class HandleRegistry
		{
			private readonly NodeControllerTool _tool;
			private NativeList<Entity> _handles;

			public bool HasHandles => _handles.IsCreated && _handles.Length > 0;

			public HandleRegistry(NodeControllerTool tool)
			{
				this._tool = tool;
				_handles = new NativeList<Entity>(16, Allocator.Persistent);
			}

			public void Dispose()
			{
				DestroyAllHandles();
				if (_handles.IsCreated)
					_handles.Dispose();
			}

			public Entity CreatePositionHandle(
				Entity linkedNode, Entity linkedEdge, int key,
				float3 position, HandleTypeFlags typeFlags,
				float radius)
			{
				var handle = _tool.EntityManager.CreateEntity();

				_tool.EntityManager.AddComponentData(handle,
					NcHandle.Create(typeFlags | HandleTypeFlags.Position, radius));

				_tool.EntityManager.AddComponentData(handle, new NcHandleLink
				{
					LinkedNode = linkedNode,
					LinkedEdge = linkedEdge,
					Key = key,
				});

				_tool.EntityManager.AddComponentData(handle, new NcHandlePosition
				{
					Position = position,
					Rotation = quaternion.identity,
				});

				_handles.Add(handle);
				return handle;
			}

			public Entity CreateRotationHandle(
				Entity linkedNode, Entity linkedEdge, int key,
				float3 position, HandleTypeFlags typeFlags,
				float hitRadius)
			{
				var handle = _tool.EntityManager.CreateEntity();

				_tool.EntityManager.AddComponentData(handle,
					NcHandle.Create(
						typeFlags | HandleTypeFlags.Rotation | HandleTypeFlags.Ring,
						hitRadius));

				_tool.EntityManager.AddComponentData(handle, new NcHandleLink
				{
					LinkedNode = linkedNode,
					LinkedEdge = linkedEdge,
					Key = key,
				});

				_tool.EntityManager.AddComponentData(handle, new NcHandlePosition
				{
					Position = position,
					Rotation = quaternion.identity,
				});

				_handles.Add(handle);
				return handle;
			}

			public void DestroyAllHandles()
			{
				if (!_handles.IsCreated)
					return;

				for (int i = 0; i < _handles.Length; i++)
				{
					var handle = _handles[i];
					if (_tool.EntityManager.Exists(handle))
						_tool.EntityManager.DestroyEntity(handle);
				}

				_handles.Clear();
			}

			public void SyncHandlePositions(List<SegmentEndData> segEnds)
			{
				if (!_handles.IsCreated || _handles.Length == 0)
					return;

				var edgeMap = new Dictionary<Entity, SegmentEndData>(segEnds.Count);
				foreach (var seg in segEnds)
					edgeMap[seg.SegmentEntity] = seg;

				for (int i = 0; i < _handles.Length; i++)
				{
					var handle = _handles[i];
					if (!_tool.EntityManager.Exists(handle)) continue;

					var link = _tool.EntityManager.GetComponentData<NcHandleLink>(handle);
					if (!edgeMap.TryGetValue(link.LinkedEdge, out var segEnd)) continue;

					var data = _tool.EntityManager.GetComponentData<NcHandle>(handle);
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

					var pos = _tool.EntityManager.GetComponentData<NcHandlePosition>(handle);
					if (math.any(pos.Position != newPos))
					{
						pos.Position = newPos;
						_tool.EntityManager.SetComponentData(handle, pos);
					}
				}
			}

			public Entity GetClosestHandleFromRay()
			{
				if (!_handles.IsCreated || _handles.Length == 0)
					return Entity.Null;

				var closestHandle = Entity.Null;
				var closestT = float.MaxValue;

				for (int i = 0; i < _handles.Length; i++)
				{
					var handleEntity = _handles[i];
					if (!_tool.EntityManager.Exists(handleEntity)) continue;

					var handleData = _tool.EntityManager.GetComponentData<NcHandle>(handleEntity);
					var handlePos = _tool.EntityManager.GetComponentData<NcHandlePosition>(handleEntity);
					var radius = handleData.Radius > 0f
						? handleData.Radius : NcHandle.PrimaryRadius;

					float t;

					if (handleData.HasAnyFlag(HandleTypeFlags.Ring))
					{
						if (_tool.RayRingTest(handlePos.Position, radius, 1.5f, out t))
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
						if (_tool.RaySphereTest(handlePos.Position, radius, out t))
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
		}

	}
}
