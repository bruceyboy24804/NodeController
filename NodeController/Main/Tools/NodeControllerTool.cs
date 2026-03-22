using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Areas;
using Game.Audio;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Tools;
using NodeController.Domain.Common;
using NodeController.Extensions;
using NodeController.Main.Helpers;
using NodeController.Main.Tools.ToolModes;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Node = Game.Net.Node;

namespace NodeController.Main.Tools
{
	/// <summary>
	/// The main NodeController tool. Manages a state machine of tool modes
	/// (Select, Edit, DragEnd, DragCorner, RotateEnd, RotateCorner, etc.).
	/// Ported from CS1's NodeControllerTool pattern.
	/// </summary>
	public partial class NodeControllerTool : ToolBaseSystem
	{
		public override string toolID => "NodeController";

		// --- Dependencies (exposed to modes) ---
		private OverlayRenderSystem overlayRenderSystem;
		private RenderingSystem renderingSystem;
		private ToolOutputBarrier toolOutputBarrier;
		public ToolOutputBarrier ToolOutputBarrier => toolOutputBarrier;
		private ValidationSystem validationSystem;
		private NodeReductionSystem nodeReductionSystem;
		private EntityQuery definitionQuery;
		private bool hadTempEntities;
		private int pendingApplyFrames;

		private AudioManager audioManager;
		private EntityQuery soundQuery;
		public NodeData Data {get; private set;}
		// --- Text overlay rendering ---
		private OverlayTextRenderer textRenderer;

		// --- Manager (transient, like NetworkTools) ---
		private NodeControllerManager manager;
		public NodeControllerManager Manager => manager;
		public new EntityManager EntityManager => base.EntityManager;

		// --- Mode system ---
		private Dictionary<ToolModeType, NodeControllerToolMode> modes;
		private NodeControllerToolMode currentMode;

		public ToolModeType CurrentModeType => currentMode?.Type ?? ToolModeType.Select;
		public NodeControllerToolMode CurrentMode => currentMode;

		// --- Node selection state ---
		private Entity selectedNode;
		public Entity SelectedNode => selectedNode;

		// --- Lifecycle ---

		protected override void OnCreate()
		{
			base.OnCreate();
			overlayRenderSystem = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
			renderingSystem = World.GetOrCreateSystemManaged<RenderingSystem>();
			toolOutputBarrier = World.GetOrCreateSystemManaged<ToolOutputBarrier>();
			definitionQuery = GetDefinitionQuery();
			validationSystem = World.GetOrCreateSystemManaged<ValidationSystem>();
			nodeReductionSystem = World.GetOrCreateSystemManaged<NodeReductionSystem>();
			audioManager = World.GetOrCreateSystemManaged<AudioManager>();
			soundQuery = GetEntityQuery(ComponentType.ReadOnly<ToolUXSoundSettingsData>());
			manager = new NodeControllerManager(EntityManager);
			textRenderer = new OverlayTextRenderer(overlayRenderSystem, renderingSystem);
			modes = new Dictionary<ToolModeType, NodeControllerToolMode>
			{
				{ ToolModeType.Select, new SelectNodeToolMode() },
				{ ToolModeType.Edit, new EditNodeToolMode() },
				{ ToolModeType.DragEnd, new DragSegmentEndToolMode() },
				{ ToolModeType.DragCorner, new DragCornerToolMode() },
				{ ToolModeType.RotateEnd, new RotateSegmentEndToolMode() },
				{ ToolModeType.RotateCorner, new RotateCornerToolMode() },
				{ ToolModeType.Align, new AlignSegmentEndsToolMode() },
				{ ToolModeType.ChangeMain, new ChangeMainSlopeDirectionToolMode() },
				{ ToolModeType.Slope, new SlopeToolMode() },
				{ ToolModeType.StraightenEnd, new StraightenEndToolMode() },
			};

			foreach (var mode in modes.Values)
				mode.SetTool(this);
		}

		protected override JobHandle OnUpdate(JobHandle inputDeps)
		{
			// Re-apply our stored bezier positions every frame.
			ReapplyAllModifications();

			// --- Preview entity lifecycle (NT HandleTempEntities pattern) ---
			inputDeps = HandleTempEntities(inputDeps);

			return inputDeps;
		}

		/// <summary>
		/// Centralized preview entity dispatch (NT HandleTempEntities pattern).
		/// Dispatches based on the current mode's OperationPhase:
		///   Ready    → ToolOutputMode.Preview (emit ghost entities)
		///   Applying → clear preview, mode already wrote to ECS
		///   else     → clear stale previews if any
		/// Also handles tool-level straighten-all preview (UI slider).
		/// </summary>
		private JobHandle HandleTempEntities(JobHandle inputDeps)
		{
			var mode = currentMode;
			var phase = mode?.Phase ?? OperationPhase.Idle;
			var modeNeedsUpdate = mode?.UpdateNeeded ?? false;

			switch (phase)
			{
				case OperationPhase.Ready:
				{
					// ToolOutputMode.Preview — emit ghost entities
					if (modeNeedsUpdate)
					{
						applyMode = ApplyMode.Clear;
						inputDeps = DestroyDefinitions(
							definitionQuery, toolOutputBarrier, inputDeps);

						var ecb = toolOutputBarrier.CreateCommandBuffer();
						mode.EmitPreviewEntities(ecb);

						mode.UpdateNeeded = false;
					}
					else
					{
						applyMode = ApplyMode.None;
					}
					hadTempEntities = true;
					break;
				}

				case OperationPhase.Applying:
				{
					// ToolOutputMode.Apply — mode already wrote to Curve;
					// just clear stale preview entities.
					if (hadTempEntities)
					{
						applyMode = ApplyMode.Clear;
						inputDeps = DestroyDefinitions(
							definitionQuery, toolOutputBarrier, inputDeps);
						hadTempEntities = false;
					}
					else
					{
						applyMode = ApplyMode.None;
					}
					// Reset phase after applying
					if (mode != null) mode.Phase = OperationPhase.Idle;
					break;
				}

				default: // Idle, Configuring
				{
					if (pendingApplyFrames > 0)
					{
						// An external action (e.g. insert node) set applyMode=Apply.
						// Keep it alive for several frames so the game's temp entity
						// system can commit the created entities permanently.
						applyMode = ApplyMode.Apply;
						pendingApplyFrames--;
						hadTempEntities = false;
					}
					else
					{
						applyMode = ApplyMode.None;
					}
					break;
				}
			}

			return inputDeps;
		}

		protected override void OnStartRunning()
		{
			base.OnStartRunning();
			validationSystem.Enabled = false;
			nodeReductionSystem.Enabled = false;
			selectedNode = Entity.Null;
			SetMode(ToolModeType.Select);
		}

		protected override void OnStopRunning()
		{
			base.OnStopRunning();
			currentMode?.Deactivate();
			currentMode = null;
			selectedNode = Entity.Null;
			validationSystem.Enabled = true;
			nodeReductionSystem.Enabled = true;
			textRenderer?.ClearCache();
		}

		protected override void OnDestroy()
		{
			textRenderer?.Dispose();
			textRenderer = null;
			base.OnDestroy();
		}

		public override PrefabBase GetPrefab() => null;
		public override bool TrySetPrefab(PrefabBase prefab) => false;

		public override void InitializeRaycast()
		{
			base.InitializeRaycast();
			m_ToolRaycastSystem.typeMask = TypeMask.Net | TypeMask.Areas;
			m_ToolRaycastSystem.netLayerMask =
				Layer.Road | Layer.TrainTrack | Layer.TramTrack | Layer.Pathway | Layer.SubwayTrack;
			m_ToolRaycastSystem.collisionMask =
				CollisionMask.OnGround | CollisionMask.Overground | CollisionMask.Underground;
			m_ToolRaycastSystem.areaTypeMask = AreaTypeMask.Surfaces | AreaTypeMask.Districts;
			
		}

		// =====================================================================
		// Mode Management
		// =====================================================================

		/// <summary>
		/// Switches to a different tool mode.
		/// </summary>
		public void SetMode(ToolModeType type)
		{
			if (!modes.TryGetValue(type, out var newMode))
				return;

			var prevMode = currentMode;
			currentMode?.Deactivate();
			currentMode = newMode;
			currentMode.Activate(prevMode);
		}

		/// <summary>
		/// Returns to the default edit mode (Edit if node selected, Select otherwise).
		/// </summary>
		public void SetDefaultMode()
		{
			SetMode(selectedNode != Entity.Null ? ToolModeType.Edit : ToolModeType.Select);
		}

		/// <summary>
		/// Disables the tool (deselects and goes back to game default tool).
		/// </summary>
		public void Disable()
		{
			selectedNode = Entity.Null;
			currentMode?.Deactivate();
			currentMode = null;
		}

		// =====================================================================
		// Input Forwarding
		// =====================================================================

		/// <summary>
		/// Main input entry point. Called from NodeControllerInputSystem each frame.
		/// </summary>
		public void ProcessInput(
			bool applyClick, bool cancelClick,
			bool isMouseDown = false, bool isMouseUp = false,
			bool isDragging = false, float3 mouseWorldPos = default,
			bool shiftHeld = false, bool altHeld = false,
			bool ctrlHeld = false)
		{
			if (currentMode == null) return;

			// Update modifier key state on current mode
			currentMode.ShiftHeld = shiftHeld;
			currentMode.CtrlHeld = ctrlHeld;
			currentMode.AltHeld = altHeld;

			// Modifier-based mode transitions (from Edit mode)
			if (CurrentModeType == ToolModeType.Edit && selectedNode != Entity.Null)
			{
				if (shiftHeld && applyClick)
				{
					SetMode(ToolModeType.Align);
					return;
				}
				if (altHeld && applyClick)
				{
					SetMode(ToolModeType.Slope);
					return;
				}
				if (ctrlHeld && applyClick)
				{
					SetMode(ToolModeType.StraightenEnd);
					return;
				}
			}

			currentMode.OnToolUpdate();

			if (cancelClick)
			{
				currentMode.OnSecondaryMouseClicked();
				return;
			}

			if (isMouseDown)
				currentMode.OnMouseDown();

			if (isDragging)
				currentMode.OnMouseDrag(mouseWorldPos);

			if (isMouseUp)
				currentMode.OnMouseUp();

			if (applyClick && !isDragging)
				currentMode.OnPrimaryMouseClicked();
		}

		// =====================================================================
		// Node Selection (called by modes)
		// =====================================================================

		public void SelectNode(Entity nodeEntity)
		{
			selectedNode = nodeEntity;

			// Capture original ECS state before any modifications
			manager.CaptureOriginalEcs(nodeEntity);

			if (EntityManager.HasBuffer<ConnectedEdge>(nodeEntity))
			{
				var edges = EntityManager.GetBuffer<ConnectedEdge>(nodeEntity);
				for (int i = 0; i < edges.Length; i++)
				{
					var segEntity = edges[i].m_Edge;
					var segEnd = manager.GetOrCreateSegmentEndData(segEntity, nodeEntity);
					manager.InitializeSegmentEnd(segEnd);
					segEnd.CrosswalkMode = ReadCrosswalkFromECS(segEnd);
				}
			}

			manager.RecalculateNode(nodeEntity);
		}

		public void DeselectNode()
		{
			selectedNode = Entity.Null;
		}

		// =====================================================================
		// Helpers (exposed to modes)
		// =====================================================================

		public Entity TryGetRaycast(out RaycastHit hit)
		{
			hit = default;
			if (m_ToolRaycastSystem.GetRaycastResult(out RaycastResult result)
				&& result.m_Owner != Entity.Null)
			{
				hit = result.m_Hit;
				return result.m_Owner;
			}
			return Entity.Null;
		}

		public Entity ResolveNodeFromHit(Entity entity, RaycastHit hit)
		{
			if (EntityManager.HasComponent<Node>(entity))
				return entity;

			if (EntityManager.HasComponent<Edge>(entity))
			{
				var edge = EntityManager.GetComponentData<Edge>(entity);
				var startNode = EntityManager.GetComponentData<Node>(edge.m_Start);
				var endNode = EntityManager.GetComponentData<Node>(edge.m_End);
				var distStart = math.distance(hit.m_Position, startNode.m_Position);
				var distEnd = math.distance(hit.m_Position, endNode.m_Position);
				return distStart < distEnd ? edge.m_Start : edge.m_End;
			}

			return Entity.Null;
		}

		/// <summary>
		/// Projects the mouse ray to a given height, returning the XZ position.
		/// Falls back to vanilla raycast if camera is unavailable.
		/// </summary>
		public float3 GetRayPosition(float height)
		{
			// Primary: direct camera ray → Y-plane intersection (NetworkTools pattern).
			// Avoids dependency on vanilla terrain raycast, which can be inaccurate
			// when hovering over buildings or elevated terrain.
			var cam = UnityEngine.Camera.main;
			if (cam != null)
			{
				var mousePos = Game.Input.InputManager.instance.mousePosition;
				var ray = cam.ScreenPointToRay(mousePos);

				// Intersect ray with horizontal plane at target height
				if (math.abs(ray.direction.y) > 1e-6f)
				{
					float t = (height - ray.origin.y) / ray.direction.y;
					if (t >= 0f)
					{
						var hit = ray.origin + ray.direction * t;
						return new float3(hit.x, height, hit.z);
					}
				}
			}

			// Fallback: vanilla raycast result
			if (m_ToolRaycastSystem.GetRaycastResult(out RaycastResult result))
			{
				var hitPos = result.m_Hit.m_Position;
				return new float3(hitPos.x, height, hitPos.z);
			}
			return new float3(0f, height, 0f);
		}

		/// <summary>
		/// Returns the camera mouse ray as a Line3.Segment for use with
		/// ITrajectory.GetHitPosition (ray-to-curve intersection).
		/// The segment goes from the camera origin to a point far along the ray.
		/// </summary>
		public Colossal.Mathematics.Line3.Segment GetMouseRay()
		{
			var cam = UnityEngine.Camera.main;
			if (cam != null)
			{
				var mousePos = Game.Input.InputManager.instance.mousePosition;
				var ray = cam.ScreenPointToRay(mousePos);
				float3 a = ray.origin;
				float3 b = ray.origin + ray.direction * 1000f;
				return new Colossal.Mathematics.Line3.Segment(a, b);
			}
			return default;
		}

		// =====================================================================
		// Handle Raycasting (NetworkTools pattern: ray-sphere intersection)
		// =====================================================================

		/// <summary>
		/// Tests if the current camera mouse ray hits a sphere at the given
		/// world position. Uses proper 3D ray-sphere intersection instead of
		/// plane-projection distance, which handles perspective correctly.
		/// Based on NT_BaseToolSystem.Handles.TryRaySphereIntersection.
		/// </summary>
		/// <returns>True if the ray intersects the sphere; t = ray parameter.</returns>
		public bool RaySphereTest(float3 sphereCenter, float radius, out float t)
		{
			t = float.MaxValue;
			var cam = UnityEngine.Camera.main;
			if (cam == null) return false;

			var mousePos = Game.Input.InputManager.instance.mousePosition;
			var ray = cam.ScreenPointToRay(mousePos);
			float3 rayOrigin = ray.origin;
			float3 rayDir = math.normalize((float3)ray.direction);

			var oc = rayOrigin - sphereCenter;
			var a = math.dot(rayDir, rayDir);
			var b = 2.0f * math.dot(oc, rayDir);
			var c = math.dot(oc, oc) - radius * radius;
			var discriminant = b * b - 4f * a * c;

			if (discriminant < 0f) return false;

			t = (-b - math.sqrt(discriminant)) / (2.0f * a);
			return t >= 0f;
		}

		/// <summary>
		/// Tests if the current camera mouse ray hits a ring (circle outline)
		/// at the given world position. The ring lies on a horizontal plane.
		/// Based on NT_BaseToolSystem.Handles.TryRayCircleIntersection.
		/// </summary>
		/// <returns>True if the ray hits within threshold of the ring.</returns>
		public bool RayRingTest(
			float3 center, float ringRadius, float threshold, out float t)
		{
			t = float.MaxValue;
			var cam = UnityEngine.Camera.main;
			if (cam == null) return false;

			var mousePos = Game.Input.InputManager.instance.mousePosition;
			var ray = cam.ScreenPointToRay(mousePos);

			// Intersect ray with horizontal plane at center's Y
			float3 normal = new float3(0f, 1f, 0f);
			float denom = math.dot(normal, (float3)ray.direction);
			if (math.abs(denom) < 0.0001f) return false;

			float planeT = math.dot(center - (float3)ray.origin, normal) / denom;
			if (planeT < 0f) return false;

			var planeHit = (float3)ray.origin + (float3)ray.direction * planeT;
			var distFromCenter = math.distance(planeHit, center);

			if (math.abs(distFromCenter - ringRadius) <= threshold)
			{
				t = planeT;
				return true;
			}
			return false;
		}

		/// <summary>
		/// Projects the camera mouse ray onto a world-space axis line and
		/// returns the closest point on that axis.
		/// Adapted from NT_BaseToolSystem.Handles.TryGetAxisIntersection.
		/// Used for constrained handle dragging (e.g. vertical axis for slope handles).
		/// </summary>
		/// <param name="axisOrigin">A point on the axis line.</param>
		/// <param name="axisDir">Normalized direction of the axis.</param>
		/// <param name="intersection">Closest point on the axis to the mouse ray.</param>
		/// <returns>True if the projection succeeded.</returns>
		public bool TryGetAxisIntersection(
			float3 axisOrigin, float3 axisDir, out float3 intersection)
		{
			intersection = axisOrigin;

			var cam = UnityEngine.Camera.main;
			if (cam == null) return false;

			var mousePos = Game.Input.InputManager.instance.mousePosition;
			var ray = cam.ScreenPointToRay(mousePos);
			float3 rayOrigin = ray.origin;
			float3 rayDir = math.normalize((float3)ray.direction);

			// Closest point between two lines (ray and axis)
			var w0 = rayOrigin - axisOrigin;
			var a = math.dot(rayDir, rayDir);
			var b = math.dot(rayDir, axisDir);
			var c = math.dot(axisDir, axisDir);
			var d = math.dot(rayDir, w0);
			var e = math.dot(axisDir, w0);
			var denom = a * c - b * b;

			if (math.abs(denom) < 0.0001f) return false;

			var tAxis = (a * e - b * d) / denom;
			intersection = axisOrigin + axisDir * tAxis;
			return true;
		}

		// =====================================================================
		// Sound Feedback (Traffic mod pattern)
		// =====================================================================

		/// <summary>
		/// Plays the entity selection sound (node select, handle click).
		/// </summary>
		public void PlaySelectSound()
		{
			if (soundQuery.IsEmptyIgnoreFilter) return;
			var sounds = soundQuery.GetSingleton<ToolUXSoundSettingsData>();
			audioManager.PlayUISound(sounds.m_SelectEntitySound);
		}

		/// <summary>
		/// Plays the net placement start sound (drag start).
		/// </summary>
		public void PlayDragStartSound()
		{
			if (soundQuery.IsEmptyIgnoreFilter) return;
			var sounds = soundQuery.GetSingleton<ToolUXSoundSettingsData>();
			audioManager.PlayUISound(sounds.m_NetStartSound);
		}

		/// <summary>
		/// Plays the cancel/deselect sound (right click).
		/// </summary>
		public void PlayCancelSound()
		{
			if (soundQuery.IsEmptyIgnoreFilter) return;
			var sounds = soundQuery.GetSingleton<ToolUXSoundSettingsData>();
			audioManager.PlayUISound(sounds.m_NetCancelSound);
		}

		/// <summary>
		/// Plays a subtle hover feedback sound. Uses PlayUISoundIfNotPlaying
		/// to avoid spam during rapid mouse movement (NetToolSystem pattern).
		/// </summary>
		public void PlayHoverSound()
		{
			if (soundQuery.IsEmptyIgnoreFilter) return;
			var sounds = soundQuery.GetSingleton<ToolUXSoundSettingsData>();
			audioManager.PlayUISoundIfNotPlaying(sounds.m_NetExpandSound);
		}

		// =====================================================================
		// Reset (CS1-style: two levels)
		// =====================================================================

		/// <summary>
		/// Resets all segment end offsets/deltas back to zero, keeping the
		/// current node type and mode. CS1 equivalent: "Keep Default".
		/// The node stays selected and the panel refreshes.
		/// </summary>
		public void SetKeepDefaults()
		{
			if (selectedNode == Entity.Null) return;

			var segEnds = manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				segEnd.Endpoint = segEnd.OriginalEndpoint;
				segEnd.ControlPoint = segEnd.OriginalControlPoint;
				segEnd.ForceNodeLess = false;
				segEnd.FlushMedian = false;
				segEnd.ForceStraightEnd = false;
				segEnd.Stretch = 1f;

				if (segEnd.LeftSide != null)
				{
					segEnd.LeftSide.PosDelta = float3.zero;
					segEnd.LeftSide.DirDelta = float3.zero;
				}
				if (segEnd.RightSide != null)
				{
					segEnd.RightSide.PosDelta = float3.zero;
					segEnd.RightSide.DirDelta = float3.zero;
				}
			}

			var nodeData = manager.GetOrCreateNodeData(selectedNode);
			nodeData.Shift = 0f;

			manager.RecalculateNode(selectedNode);
			SyncAllSegmentEndsToECS(selectedNode);
		}

		/// <summary>
		/// Fully resets the node back to its auto-detected default type and
		/// mode. All modifications are removed. CS1 equivalent: "Reset to Default".
		/// The node stays selected and the panel rebuilds.
		/// </summary>
		public void ResetToDefault()
		{
			if (selectedNode == Entity.Null) return;

			// Restore original ECS components if we have a snapshot
			if (manager.HasOriginalEcs(selectedNode))
			{
				var ecsSnap = manager.GetOriginalEcs(selectedNode);
				ecsSnap.Restore(EntityManager);
			}

			// Remove all managed modification data
			manager.RemoveNode(selectedNode);

			// Trigger game recalculation so geometry updates
			MarkEdgeAndNodeUpdated(selectedNode);

			// Re-create node data with fresh defaults (auto-detected type)
			manager.GetOrCreateNodeData(selectedNode);

			// Re-capture the now-clean ECS state as the new baseline
			manager.CaptureOriginalEcs(selectedNode);

			// Re-initialize segment ends from the restored ECS state
			if (EntityManager.HasBuffer<ConnectedEdge>(selectedNode))
			{
				var edges = EntityManager
					.GetBuffer<ConnectedEdge>(selectedNode);
				for (int i = 0; i < edges.Length; i++)
				{
					var segEntity = edges[i].m_Edge;
					var segEnd = manager.GetOrCreateSegmentEndData(
						segEntity, selectedNode);
					manager.InitializeSegmentEnd(segEnd);
					segEnd.CrosswalkMode = ReadCrosswalkFromECS(segEnd);
				}
			}

			manager.RecalculateNode(selectedNode);

			// Stay in edit mode with the node selected
			SetMode(ToolModeType.Edit);
		}

		/// <summary>
		/// Resets a single segment end to defaults.
		/// </summary>
		public void ResetSegmentEnd(Entity segmentEntity)
		{
			if (selectedNode == Entity.Null) return;

			var segEnd = manager
				.GetOrCreateSegmentEndData(segmentEntity, selectedNode);
			segEnd.Endpoint = segEnd.OriginalEndpoint;
			segEnd.ControlPoint = segEnd.OriginalControlPoint;
			segEnd.ForceNodeLess = false;
			segEnd.FlushMedian = false;
			segEnd.ForceStraightEnd = false;
			segEnd.CrosswalkMode = CrosswalkMode.Default;
			ApplyCrosswalkToECS(segEnd);

			WriteCurveAndMark(segEnd);
		}

		/// <summary>
		/// Syncs all segment end domain data back to ECS for a node.
		/// Used after mode changes to push restored state to the game.
		/// </summary>
		public void SyncAllSegmentEndsToECS(Entity nodeEntity)
		{
			var segEnds = manager.GetSegmentEnds(nodeEntity);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				segEnd.UpdateBezierFromSides();
				WriteCurveAndMark(segEnd);
			}
		}

		// =====================================================================
		// Bulk Operations
		// =====================================================================

		/// <summary>
		/// Sets all segment ends at the node to have straight
		/// (perpendicular) road-edge cuts by computing the perpendicular
		/// corner positions (rotateAngle = 0) via the NC30 pattern.
		/// </summary>
		public void MakeStraightEnds()
		{
			if (selectedNode == Entity.Null) return;

			var segEnds = manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
				segEnd.MakeStraight();

			// Recalculate so the pipeline recomputes corner positions
			// with the new rotation value before syncing to ECS
			manager.RecalculateNode(selectedNode);
			SyncAllSegmentEndsToECS(selectedNode);
			MarkEdgeAndNodeUpdated(selectedNode);
		}

		/// <summary>
		/// Emits a single edge preview entity with CreationDefinition +
		/// NetCourse (NT pattern). Shared by straighten-all and mode previews.
		/// </summary>
		public void EmitEdgePreview(
			EntityCommandBuffer ecb, Entity segEntity, Edge edge,
			Bezier4x3 bezier, Entity startNode, Entity endNode)
		{
			var defEntity = ecb.CreateEntity();

			var def = new CreationDefinition
			{
				m_Original = segEntity,
				m_Flags = CreationFlags.Recreate
			};

			if (EntityManager.HasComponent<PrefabRef>(segEntity))
				def.m_Prefab =
					EntityManager.GetComponentData<PrefabRef>(segEntity);

			if (EntityManager.HasComponent<PseudoRandomSeed>(segEntity))
				def.m_RandomSeed =
					EntityManager.GetComponentData<PseudoRandomSeed>(
						segEntity).m_Seed;

			ecb.AddComponent(defEntity, def);
			ecb.AddComponent<Updated>(defEntity);

			var startNodePos = EntityManager
				.GetComponentData<Game.Net.Node>(startNode).m_Position;
			var endNodePos = EntityManager
				.GetComponentData<Game.Net.Node>(endNode).m_Position;

			var length = MathUtils.Length(bezier);
			var startFlags = CoursePosFlags.FreeHeight
				| CoursePosFlags.IsFirst | CoursePosFlags.IsGrid
				| CoursePosFlags.IsRight;
			var endFlags = CoursePosFlags.FreeHeight
				| CoursePosFlags.IsLast | CoursePosFlags.IsGrid
				| CoursePosFlags.IsRight;

			var netCourse = new NetCourse
			{
				m_Curve = bezier,
				m_Length = length,
				m_FixedIndex = -1,
				m_Elevation = new float2(bezier.a.y, bezier.d.y),
				m_StartPosition = new CoursePos
				{
					m_Entity = startNode,
					m_Position = startNodePos,
					m_Rotation = NetUtils.GetNodeRotation(
						MathUtils.StartTangent(bezier)),
					m_CourseDelta = 0f,
					m_Elevation = new float2(
						bezier.a.y, bezier.a.y),
					m_Flags = startFlags,
					m_ParentMesh = -1,
					m_SplitPosition = 0
				},
				m_EndPosition = new CoursePos
				{
					m_Entity = endNode,
					m_Position = endNodePos,
					m_Rotation = NetUtils.GetNodeRotation(
						MathUtils.EndTangent(bezier)),
					m_CourseDelta = 1f,
					m_Elevation = new float2(
						bezier.d.y, bezier.d.y),
					m_Flags = endFlags,
					m_ParentMesh = -1,
					m_SplitPosition = 0
				}
			};

			ecb.AddComponent(defEntity, netCourse);
		}

		/// <summary>
		/// Emits a CreationDefinition + NetCourse that tells the game to
		/// split an edge at the given t-parameter, inserting a new node.
		/// Follows NetworkTools' AddNode pattern.
		/// </summary>
		public void EmitInsertNodeDefinition(
			Entity edgeEntity, float3 hitPosition, float curvePosition)
		{
			if (edgeEntity == Entity.Null) return;
			if (!EntityManager.HasComponent<Edge>(edgeEntity)) return;
			if (!EntityManager.HasComponent<Curve>(edgeEntity)) return;
			if (!EntityManager.HasComponent<PrefabRef>(edgeEntity)) return;

			applyMode = ApplyMode.Apply;
			pendingApplyFrames = 4;
			var inputDeps = DestroyDefinitions(
				definitionQuery, toolOutputBarrier, Dependency);

			var ecb = toolOutputBarrier.CreateCommandBuffer();
			var defEntity = ecb.CreateEntity();

			var def = new CreationDefinition
			{
				m_Original = Entity.Null,
				m_Flags = CreationFlags.Recreate
			};
			def.m_Prefab =
				EntityManager.GetComponentData<PrefabRef>(edgeEntity);

			if (EntityManager.HasComponent<PseudoRandomSeed>(edgeEntity))
				def.m_RandomSeed =
					EntityManager.GetComponentData<PseudoRandomSeed>(
						edgeEntity).m_Seed;

			ecb.AddComponent(defEntity, def);
			ecb.AddComponent<Updated>(defEntity);

			var splitFlags = CoursePosFlags.IsFirst | CoursePosFlags.IsLast
				| CoursePosFlags.IsRight | CoursePosFlags.IsLeft;

			var netCourse = new NetCourse
			{
				m_Curve = new Bezier4x3(
					hitPosition, hitPosition, hitPosition, hitPosition),
				m_Length = 0,
				m_FixedIndex = -1,
				m_Elevation = default,
				m_StartPosition = new CoursePos
				{
					m_Entity = edgeEntity,
					m_Position = hitPosition,
					m_Rotation = default,
					m_CourseDelta = 0f,
					m_Elevation = default,
					m_Flags = splitFlags,
					m_ParentMesh = -1,
					m_SplitPosition = curvePosition
				},
				m_EndPosition = new CoursePos
				{
					m_Entity = edgeEntity,
					m_Position = hitPosition,
					m_Rotation = default,
					m_CourseDelta = 1f,
					m_Elevation = default,
					m_Flags = splitFlags,
					m_ParentMesh = -1,
					m_SplitPosition = curvePosition
				}
			};

			ecb.AddComponent(defEntity, netCourse);

			toolOutputBarrier.AddJobHandleForProducer(inputDeps);
			Dependency = inputDeps;
		}

		public float3 GetNeighborNodePosition(Entity segmentEntity, Entity thisNode)
		{
			if (!EntityManager.HasComponent<Edge>(segmentEntity))
				return float3.zero;

			var edge = EntityManager.GetComponentData<Edge>(segmentEntity);
			var otherNode = edge.m_Start == thisNode ? edge.m_End : edge.m_Start;

			if (EntityManager.HasComponent<Game.Net.Node>(otherNode))
				return EntityManager.GetComponentData<Game.Net.Node>(otherNode).m_Position;

			return float3.zero;
		}

		

		/// <summary>
		/// Writes modified points to Curve directly.
		/// Does NOT add Updated — that would cause the game to recalculate
		/// the Curve from scratch, overwriting our modifications.
		/// </summary>
		internal void WriteCurveAndMark(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

			var curve = EntityManager.GetComponentData<Curve>(segEntity);
			var bezier = curve.m_Bezier;
			if (segEnd.IsStartNode)
			{
				bezier.a = segEnd.Endpoint;
				bezier.b = segEnd.ControlPoint;
			}
			else
			{
				bezier.d = segEnd.Endpoint;
				bezier.c = segEnd.ControlPoint;
			}
			curve.m_Bezier = bezier;
			EntityManager.SetComponentData(segEntity, curve);
		}

		/// <summary>
		/// Writes SegmentSide calculated positions directly to EdgeGeometry
		/// for a single segment end. Used during corner drag to update the
		/// road surface without triggering game recalculation.
		///
		/// Side-to-EdgeGeometry mapping (from InitializeSegmentEnd):
		/// - Start node: LeftSide → m_Start.m_Left, RightSide → m_Start.m_Right
		/// - End node: LeftSide → Inv(m_End.m_Right), RightSide → Inv(m_End.m_Left)
		/// </summary>
		public void WriteEdgeGeometryCorners(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.HasComponent<EdgeGeometry>(segEntity)) return;
			if (segEnd.LeftSide == null || segEnd.RightSide == null) return;

			var edgeGeo = EntityManager.GetComponentData<EdgeGeometry>(segEntity);

			var leftPos = (float3)segEnd.LeftSide.StartPos;
			var rightPos = (float3)segEnd.RightSide.StartPos;

			if (segEnd.IsStartNode)
			{
				// LeftSide → m_Start.m_Left (node-side at .a/.b)
				var leftDelta = leftPos - edgeGeo.m_Start.m_Left.a;
				edgeGeo.m_Start.m_Left.a = leftPos;
				edgeGeo.m_Start.m_Left.b += leftDelta;

				// RightSide → m_Start.m_Right (node-side at .a/.b)
				var rightDelta = rightPos - edgeGeo.m_Start.m_Right.a;
				edgeGeo.m_Start.m_Right.a = rightPos;
				edgeGeo.m_Start.m_Right.b += rightDelta;
			}
			else
			{
				// LeftSide → Inv(m_End.m_Right), so LeftSide.StartPos = m_End.m_Right.d
				var leftDelta = leftPos - edgeGeo.m_End.m_Right.d;
				edgeGeo.m_End.m_Right.d = leftPos;
				edgeGeo.m_End.m_Right.c += leftDelta;

				// RightSide → Inv(m_End.m_Left), so RightSide.StartPos = m_End.m_Left.d
				var rightDelta = rightPos - edgeGeo.m_End.m_Left.d;
				edgeGeo.m_End.m_Left.d = rightPos;
				edgeGeo.m_End.m_Left.c += rightDelta;
			}

			EntityManager.SetComponentData(segEntity, edgeGeo);
		}

		/// <summary>
		/// Writes SegmentSide positions to StartNodeGeometry/EndNodeGeometry
		/// for a single segment end. Shifts outer bezier endpoints to match
		/// corner positions. Must be called BEFORE WriteEdgeGeometryCorners
		/// since both compute deltas from current EdgeGeometry.
		///
		/// NodeGeometry mapping (from inspector):
		/// - m_Left.m_Left = outer left edge (matches EdgeGeo left side)
		/// - m_Right.m_Right = outer right edge (matches EdgeGeo right side)
		/// - m_Left.m_Right / m_Right.m_Left = inner edges at center
		/// </summary>
		public void WriteNodeGeometryCorners(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			if (segEnd.LeftSide == null || segEnd.RightSide == null) return;
			if (!EntityManager.HasComponent<EdgeGeometry>(segEntity)) return;

			var edgeGeo = EntityManager.GetComponentData<EdgeGeometry>(segEntity);
			var leftPos = (float3)segEnd.LeftSide.StartPos;
			var rightPos = (float3)segEnd.RightSide.StartPos;

			if (segEnd.IsStartNode)
			{
				if (!EntityManager.HasComponent<StartNodeGeometry>(segEntity))
					return;
				var nodeGeo = EntityManager
					.GetComponentData<StartNodeGeometry>(segEntity);

				// Deltas from EdgeGeo (LeftSide → m_Start.m_Left)
				var leftDelta = leftPos - edgeGeo.m_Start.m_Left.a;
				var rightDelta = rightPos - edgeGeo.m_Start.m_Right.a;

				// Outer left: m_Left.m_Left (a = node side)
				nodeGeo.m_Geometry.m_Left.m_Left.a += leftDelta;
				nodeGeo.m_Geometry.m_Left.m_Left.b += leftDelta;

				// Outer right: m_Right.m_Right (a = node side)
				nodeGeo.m_Geometry.m_Right.m_Right.a += rightDelta;
				nodeGeo.m_Geometry.m_Right.m_Right.b += rightDelta;

				EntityManager.SetComponentData(segEntity, nodeGeo);
			}
			else
			{
				if (!EntityManager.HasComponent<EndNodeGeometry>(segEntity))
					return;
				var nodeGeo = EntityManager
					.GetComponentData<EndNodeGeometry>(segEntity);

				// End node: LeftSide → Inv(m_End.m_Right),
				// RightSide → Inv(m_End.m_Left)
				var leftDelta = leftPos - edgeGeo.m_End.m_Right.d;
				var rightDelta = rightPos - edgeGeo.m_End.m_Left.d;

				// Our LeftSide = game Right → m_Right.m_Right
				// (d = node side for end)
				nodeGeo.m_Geometry.m_Right.m_Right.d += leftDelta;
				nodeGeo.m_Geometry.m_Right.m_Right.c += leftDelta;

				// Our RightSide = game Left → m_Left.m_Left
				nodeGeo.m_Geometry.m_Left.m_Left.d += rightDelta;
				nodeGeo.m_Geometry.m_Left.m_Left.c += rightDelta;

				EntityManager.SetComponentData(segEntity, nodeGeo);
			}
		}

		/// <summary>
		/// Marks a node and all connected edges + far nodes as Updated
		/// so the game recalculates geometry.
		/// </summary>
		public void MarkEdgeAndNodeUpdated(Entity nodeEntity)
		{
			MarkEntityUpdated(nodeEntity);

			if (nodeEntity != Entity.Null
				&& EntityManager.HasBuffer<ConnectedEdge>(nodeEntity))
			{
				var connected = EntityManager.GetBuffer<ConnectedEdge>(nodeEntity);
				for (int i = 0; i < connected.Length; i++)
				{
					var edgeEntity = connected[i].m_Edge;
					if (!EntityManager.Exists(edgeEntity)) continue;

					MarkEntityUpdated(edgeEntity);

					if (EntityManager.HasComponent<Edge>(edgeEntity))
					{
						var edge = EntityManager.GetComponentData<Edge>(edgeEntity);
						var otherNode = edge.m_Start == nodeEntity
							? edge.m_End : edge.m_Start;
						MarkEntityUpdated(otherNode);
					}

					if (EntityManager.HasComponent<Aggregated>(edgeEntity))
					{
						var agg = EntityManager.GetComponentData<Aggregated>(edgeEntity)
							.m_Aggregate;
						MarkEntityUpdated(agg);
					}
				}
			}
		}

		private void MarkEntityUpdated(Entity entity)
		{
			if (entity == Entity.Null || !EntityManager.Exists(entity)) return;
			if (!EntityManager.HasComponent<Updated>(entity))
				EntityManager.AddComponent<Updated>(entity);
			if (!EntityManager.HasComponent<BatchesUpdated>(entity))
				EntityManager.AddComponent<BatchesUpdated>(entity);
		}

		private void MarkEntityBatchesOnly(Entity entity)
		{
			if (entity == Entity.Null || !EntityManager.Exists(entity)) return;
			if (!EntityManager.HasComponent<BatchesUpdated>(entity))
				EntityManager.AddComponent<BatchesUpdated>(entity);
		}

		/// <summary>
		/// Removes all modifications from a node (transient — just clears manager state
		/// and triggers game recalc to revert to vanilla geometry).
		/// </summary>
		public void ResetNode(Entity nodeEntity)
		{
			manager.RemoveNode(nodeEntity);
			MarkEdgeAndNodeUpdated(nodeEntity);
		}

		// =====================================================================
		// Per-Frame Re-Apply (NetworkTools pattern)
		// =====================================================================

		/// <summary>
		/// Re-writes all modified segment end positions to Curve + adds Updated
		/// every frame. The game recalculates EdgeGeometry/NodeGeometry from
		/// the Updated flag, then overwrites the Curve. Next frame we re-apply
		/// from our in-memory SegmentEndData, keeping modifications visible
		/// while geometry stays in sync. Same pattern as NetworkTools.
		/// </summary>
		public void ReapplyAllModifications()
		{
			if (selectedNode == Entity.Null) return;

			var segEnds = manager.GetSegmentEnds(selectedNode);
			if (segEnds == null || segEnds.Count == 0) return;

			bool anyModified = false;
			foreach (var segEnd in segEnds)
			{
				if (!segEnd.IsModified) continue;

				var segEntity = segEnd.SegmentEntity;
				if (!EntityManager.HasComponent<Curve>(segEntity)) continue;

				var curve = EntityManager.GetComponentData<Curve>(segEntity);
				var bezier = curve.m_Bezier;
				if (segEnd.IsStartNode)
				{
					bezier.a = segEnd.Endpoint;
					bezier.b = segEnd.ControlPoint;
				}
				else
				{
					bezier.d = segEnd.Endpoint;
					bezier.c = segEnd.ControlPoint;
				}
				curve.m_Bezier = bezier;
				EntityManager.SetComponentData(segEntity, curve);
				anyModified = true;
			}

			if (anyModified)
			{
				MarkEdgeAndNodeUpdated(selectedNode);
			}
		}

		// =====================================================================
		// Crosswalk Control
		// =====================================================================

		/// <summary>
		/// Determines whether crosswalk flags should be on m_Left or m_Right
		/// of the edge's Upgraded component for the given segment end.
		/// Reads the Invert flag from the node's composition data
		/// (set by CompositionSelectSystem based on isStart XOR handedness).
		/// Returns true = use m_Left, false = use m_Right.
		/// </summary>
		private bool GetCrosswalkSideIsLeft(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			if (EntityManager.HasComponent<Composition>(segEntity))
			{
				var comp = EntityManager.GetComponentData<Composition>(
					segEntity);
				var nodeComp = segEnd.IsStartNode
					? comp.m_StartNode : comp.m_EndNode;
				if (EntityManager.HasComponent<NetCompositionData>(
					nodeComp))
				{
					var ncd = EntityManager
						.GetComponentData<NetCompositionData>(nodeComp);
					return (ncd.m_Flags.m_General
						& CompositionFlags.General.Invert) != 0;
				}
			}
			// Fallback: standard mapping
			return segEnd.IsStartNode;
		}

		/// <summary>
		/// Reads the current crosswalk override state from the edge's
		/// Upgraded component for the given segment end.
		/// </summary>
		public CrosswalkMode ReadCrosswalkFromECS(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Upgraded>(segEntity))
				return CrosswalkMode.Default;

			var upgraded = EntityManager
				.GetComponentData<Upgraded>(segEntity);
			bool useLeft = GetCrosswalkSideIsLeft(segEnd);
			var side = useLeft
				? upgraded.m_Flags.m_Left : upgraded.m_Flags.m_Right;

			if ((side & CompositionFlags.Side.AddCrosswalk) != 0)
				return CrosswalkMode.ForceAdd;
			if ((side & CompositionFlags.Side.RemoveCrosswalk) != 0)
				return CrosswalkMode.ForceRemove;
			return CrosswalkMode.Default;
		}

		/// <summary>
		/// Writes crosswalk flags to the edge's Upgraded component
		/// for the given segment end, then triggers game recalculation.
		/// Only modifies AddCrosswalk/RemoveCrosswalk bits — preserves
		/// all other upgrade flags (traffic lights, beautification, etc.).
		/// </summary>
		public void ApplyCrosswalkToECS(SegmentEndData segEnd)
		{
			var segEntity = segEnd.SegmentEntity;
			bool useLeft = GetCrosswalkSideIsLeft(segEnd);

			// Read existing flags (or default if no Upgraded component)
			var flags = EntityManager.HasComponent<Upgraded>(segEntity)
				? EntityManager.GetComponentData<Upgraded>(segEntity)
					.m_Flags
				: default(CompositionFlags);

			// Clear old crosswalk bits on the relevant side
			const CompositionFlags.Side crosswalkBits =
				CompositionFlags.Side.AddCrosswalk
				| CompositionFlags.Side.RemoveCrosswalk;

			if (useLeft)
				flags.m_Left &= ~crosswalkBits;
			else
				flags.m_Right &= ~crosswalkBits;

			// Set new bits based on mode
			switch (segEnd.CrosswalkMode)
			{
				case CrosswalkMode.ForceAdd:
					if (useLeft)
						flags.m_Left |= CompositionFlags.Side.AddCrosswalk;
					else
						flags.m_Right |=
							CompositionFlags.Side.AddCrosswalk;
					break;
				case CrosswalkMode.ForceRemove:
					if (useLeft)
						flags.m_Left |=
							CompositionFlags.Side.RemoveCrosswalk;
					else
						flags.m_Right |=
							CompositionFlags.Side.RemoveCrosswalk;
					break;
			}

			// Write back
			if (flags == default(CompositionFlags))
			{
				// No flags left — remove component if it exists
				if (EntityManager.HasComponent<Upgraded>(segEntity))
					EntityManager.RemoveComponent<Upgraded>(segEntity);
			}
			else
			{
				var upgraded = new Upgraded { m_Flags = flags };
				if (EntityManager.HasComponent<Upgraded>(segEntity))
					EntityManager.SetComponentData(segEntity, upgraded);
				else
					EntityManager.AddComponentData(segEntity, upgraded);
			}

			// Trigger CompositionSelectSystem + geometry recalculation
			MarkEdgeAndNodeUpdated(segEnd.NodeEntity);
		}

		// =====================================================================
		// Overlay Rendering
		// =====================================================================

		/// <summary>
		/// Called by NCOverlayRenderSystem to let the active mode
		/// enqueue draw commands + render extra info text.
		/// </summary>
		public void EnqueueOverlays(Rendering.NCOverlayRenderSystem renderer)
		{
			if (currentMode == null) return;

			currentMode.RenderOverlay(renderer);

			// Draw extra info text (e.g. offset value during drag)
			if (textRenderer != null && currentMode.GetExtraInfo(
				out var text, out var color, out var size,
				out var position, out var direction))
			{
				textRenderer.DrawText(text, position, size, color);
			}
		}
	}
}
