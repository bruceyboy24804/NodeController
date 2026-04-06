namespace NodeController.Main.Tools {
	using System.Collections.Generic;
	using Game.Common;
	using Unity.Collections;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine.InputSystem;
	using UnityEngine;
	using NodeController.Domain.Components;

	/// <summary>
	/// Handle input state machine (NT pattern).
	/// </summary>
	public enum HandleInputState
	{
		Idle = 0,
		PendingAction = 1,
		Dragging = 2,
	}

	/// <summary>
	/// Partial class containing centralized handle management.
	/// NT pattern: handles are ECS entities created/destroyed per mode,
	/// with lifecycle mirroring NT_BaseToolSystem.Handles.
	/// </summary>
	public partial class NodeControllerTool
	{
		// --- Handle state ---
		private NativeList<Entity> m_Handles;
		private HandleInputState m_HandleInputState;
		private Entity m_DraggedHandle;
		private float3 m_HandleMouseDownPos;

		private const float HandleDragThreshold = 0.5f;

		/// <summary>True when handles exist and should receive raycasts.</summary>
		public bool HasHandles => m_Handles.IsCreated && m_Handles.Length > 0;

		// --- Lifecycle (called from OnCreate/OnDestroy/OnStopRunning) ---

		private void InitializeHandles()
		{
			m_Handles = new NativeList<Entity>(16, Allocator.Persistent);
			m_HandleInputState = HandleInputState.Idle;
			m_DraggedHandle = Entity.Null;
		}

		private void DisposeHandles()
		{
			DestroyAllHandles();
			if (m_Handles.IsCreated) m_Handles.Dispose();
		}

		private void CleanupHandles()
		{
			DestroyAllHandles();
			m_HandleInputState = HandleInputState.Idle;
			m_DraggedHandle = Entity.Null;
		}

		// =====================================================================
		// Handle Creation
		// =====================================================================

		/// <summary>
		/// Creates a position handle entity for controlling a world position.
		/// NT pattern: each handle is a real ECS entity with NC_Handle + NC_HandlePosition + NC_HandleLink.
		/// </summary>
		public Entity CreatePositionHandle(
			Entity linkedNode, Entity linkedEdge, int key,
			float3 position, HandleTypeFlags typeFlags,
			NC_HandleConstraints? constraints = null,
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

			if (constraints.HasValue)
				EntityManager.AddComponentData(handle, constraints.Value);

			m_Handles.Add(handle);
			return handle;
		}

		/// <summary>
		/// Creates a rotation handle entity (ring interaction).
		/// </summary>
		public Entity CreateRotationHandle(
			Entity linkedNode, Entity linkedEdge, int key,
			float3 position, float ringRadius, HandleTypeFlags typeFlags,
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

		// =====================================================================
		// Handle Destruction
		// =====================================================================

		/// <summary>Destroys all handles created by this tool.</summary>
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

		// =====================================================================
		// Handle Raycasting
		// =====================================================================

		/// <summary>
		/// Gets the closest handle entity from the current camera ray.
		/// Performs type-aware intersection (sphere for position/corner,
		/// ring for rotation). NT pattern.
		/// </summary>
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
					// Ring intersection: use RayRingTest with ring radius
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
					// Sphere intersection for position handles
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

		// =====================================================================
		// Handle Drag
		// =====================================================================

		/// <summary>
		/// Updates the dragged handle's position by projecting mouse
		/// onto the appropriate plane. Applies constraints if present.
		/// NT pattern.
		/// </summary>
		public void UpdateHandleDragPosition(Entity handleEntity)
		{
			if (!EntityManager.Exists(handleEntity)) return;
			if (!EntityManager.HasComponent<NC_HandlePosition>(handleEntity))
				return;

			var currentPos = EntityManager
				.GetComponentData<NC_HandlePosition>(handleEntity).Position;
			var newPos = currentPos;

			if (EntityManager.HasComponent<NC_HandleConstraints>(handleEntity))
			{
				var constraints = EntityManager
					.GetComponentData<NC_HandleConstraints>(handleEntity);
				newPos = ApplyConstrainedMovement(currentPos, constraints);
			}
			else
			{
				// Default: project onto XZ plane at handle's Y
				newPos = GetRayPosition(currentPos.y);
			}

			EntityManager.SetComponentData(handleEntity, new NC_HandlePosition
			{
				Position = newPos,
				Rotation = quaternion.identity,
			});
		}

		private float3 ApplyConstrainedMovement(
			float3 currentPos, NC_HandleConstraints constraints)
		{
			var newPos = currentPos;

			if (constraints.HasFlag(ConstraintFlags.SnapToAxis))
			{
				if (TryGetAxisIntersection(
					constraints.Origin, constraints.SnapAxis, out var axisPoint))
				{
					newPos = axisPoint;

					if (constraints.HasFlag(ConstraintFlags.ClampAxisDistance))
					{
						var dist = math.dot(
							newPos - constraints.Origin, constraints.SnapAxis);
						var clamped = math.clamp(
							dist,
							constraints.MinAxisDistance,
							constraints.MaxAxisDistance);
						newPos = constraints.Origin
							+ constraints.SnapAxis * clamped;
					}
				}
			}
			else if (constraints.HasFlag(ConstraintFlags.LockY))
			{
				newPos = GetRayPosition(currentPos.y);
			}
			else
			{
				newPos = GetRayPosition(currentPos.y);
			}

			return newPos;
		}

		// =====================================================================
		// Handle Input Processing (NT pattern)
		// =====================================================================

		/// <summary>
		/// Processes handle input for the current frame.
		/// Returns true if input was consumed by handle interaction.
		/// Tool modes call this before their own input processing.
		/// </summary>
		public bool ProcessHandleInput()
		{
			if (!HasHandles) return false;

			switch (m_HandleInputState)
			{
				case HandleInputState.Idle:
					return ProcessHandleIdleState();
				case HandleInputState.PendingAction:
					return ProcessHandlePendingState();
				case HandleInputState.Dragging:
					return ProcessHandleDraggingState();
			}

			return false;
		}

		private bool ProcessHandleIdleState()
		{
			var hoveredHandle = GetClosestHandleFromRay();

			// TODO: Update NC_Highlighted on hover change

			if (hoveredHandle != Entity.Null
				&& Mouse.current.leftButton.wasPressedThisFrame)
			{
				m_HandleInputState = HandleInputState.PendingAction;
				m_DraggedHandle = hoveredHandle;
				m_HandleMouseDownPos = EntityManager
					.GetComponentData<NC_HandlePosition>(hoveredHandle)
					.Position;
				return true;
			}

			return hoveredHandle != Entity.Null;
		}

		private bool ProcessHandlePendingState()
		{
			if (Mouse.current.leftButton.wasReleasedThisFrame)
			{
				// Click (no drag)
				currentMode?.OnHandleClick(m_DraggedHandle);
				m_HandleInputState = HandleInputState.Idle;
				m_DraggedHandle = Entity.Null;
				return true;
			}

			if (!Mouse.current.leftButton.isPressed)
			{
				m_HandleInputState = HandleInputState.Idle;
				m_DraggedHandle = Entity.Null;
				return false;
			}

			// Check drag threshold
			var handlePos = EntityManager
				.GetComponentData<NC_HandlePosition>(m_DraggedHandle)
				.Position;
			var currentMousePos = GetRayPosition(handlePos.y);
			var distance = math.distance(
				currentMousePos.xz, m_HandleMouseDownPos.xz);

			if (distance > HandleDragThreshold)
			{
				m_HandleInputState = HandleInputState.Dragging;
				currentMode?.OnHandleDragStart(m_DraggedHandle);
				return true;
			}

			return true;
		}

		private bool ProcessHandleDraggingState()
		{
			if (Mouse.current.leftButton.wasReleasedThisFrame)
			{
				currentMode?.OnHandleDragEnd(m_DraggedHandle);
				m_HandleInputState = HandleInputState.Idle;
				m_DraggedHandle = Entity.Null;
				return true;
			}

			// Continue dragging
			UpdateHandleDragPosition(m_DraggedHandle);
			currentMode?.OnHandleDragging(m_DraggedHandle);
			return true;
		}

		/// <summary>Cancels any in-progress handle interaction.</summary>
		public void CancelHandleInteraction()
		{
			if (m_DraggedHandle != Entity.Null
				&& EntityManager.Exists(m_DraggedHandle))
			{
				if (EntityManager.HasComponent<NC_Selected>(m_DraggedHandle))
					EntityManager.RemoveComponent<NC_Selected>(m_DraggedHandle);
			}

			m_DraggedHandle = Entity.Null;
			m_HandleInputState = HandleInputState.Idle;
		}

		// =====================================================================
		// ECS Tag Helpers (NT pattern: batch operations via EntityQuery)
		// =====================================================================

		/// <summary>Adds NC_Highlighted to an entity.</summary>
		public void AddHighlight(Entity entity, NC_Highlighted data)
		{
			if (entity == Entity.Null || !EntityManager.Exists(entity))
				return;
			EntityManager.AddComponentData(entity, data);
			var ecb = toolOutputBarrier.CreateCommandBuffer();
			MarkEntityBatchesOnly(ecb, entity);
		}

		/// <summary>Removes NC_Highlighted from an entity.</summary>
		public void RemoveHighlight(Entity entity)
		{
			if (entity == Entity.Null || !EntityManager.Exists(entity))
				return;
			if (EntityManager.HasComponent<NC_Highlighted>(entity))
				EntityManager.RemoveComponent<NC_Highlighted>(entity);
			if (!EntityManager.HasComponent<BatchesUpdated>(entity))
				EntityManager.AddComponent<BatchesUpdated>(entity);
		}

		/// <summary>Swaps highlighting between two entities.</summary>
		public void SwapHighlight(
			Entity oldEntity, Entity newEntity, NC_Highlighted data)
		{
			RemoveHighlight(oldEntity);
			AddHighlight(newEntity, data);
		}
	}
}
