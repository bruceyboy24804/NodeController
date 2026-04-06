namespace NodeController.Main.Tools {
	using System.Collections.Generic;
	using Game.Areas;
	using Game.Audio;
	using Game.Common;
	using Game.Net;
	using Game.Prefabs;
	using Game.Rendering;
	using Game.Tools;
	using Unity.Entities;
	using Unity.Jobs;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Extensions;
	using NodeController.Main.Helpers;
	using NodeController.Main.Tools.ToolModes;

	/// <summary>
	/// The main NodeController tool. Manages a state machine of tool modes
	/// (Select, Edit, DragEnd, DragCorner, RotateEnd, RotateCorner, etc.).
	/// Ported from CS1's NodeControllerTool pattern.
	/// </summary>
	public partial class NodeControllerTool : ToolBaseSystem
	{
		public override string toolID => "NodeController";

		private PrefixedLogger m_Log;

		// --- Dependencies (exposed to modes) ---
		private OverlayRenderSystem overlayRenderSystem;
		private RenderingSystem renderingSystem;
		private ToolOutputBarrier toolOutputBarrier;
		public ToolOutputBarrier ToolOutputBarrier => toolOutputBarrier;
		private ValidationSystem validationSystem;
		private NodeReductionSystem nodeReductionSystem;

		private AudioManager audioManager;
		private EntityQuery soundQuery;
		private ToolSystem toolSystem;
		// --- Text overlay rendering ---
		private OverlayTextRenderer textRenderer;
		public OverlayTextRenderer TextRenderer => textRenderer;

		// --- Manager (transient, like NetworkTools) ---
		private NodeControllerManager manager;
		public NodeControllerManager Manager => manager;
		public new EntityManager EntityManager => base.EntityManager;

		// --- EdgeIterator lookups (updated each frame, used to filter middle connections) ---
		private BufferLookup<ConnectedEdge> m_ConnectedEdgeLookup;
		private ComponentLookup<Edge> m_EdgeComponentLookup;
		private ComponentLookup<Temp> m_TempLookup;
		private ComponentLookup<Hidden> m_HiddenLookup;

		// --- Mode system ---
		private Dictionary<ToolModeType, NodeControllerToolMode> modes;
		private NodeControllerToolMode currentMode;

		public ToolModeType CurrentModeType => currentMode?.Type ?? ToolModeType.Select;
		public NodeControllerToolMode CurrentMode => currentMode;

		// --- Node selection state ---
		private Entity selectedNode;
		public Entity SelectedNode => selectedNode;

		// --- Underground mode ---
		private bool underground;
		public bool Underground
		{
			get => underground;
			set
			{
				underground = value;
				requireUnderground = value;
			}
		}

		// --- Lifecycle ---

		protected override void OnCreate()
		{
			base.OnCreate();
			m_Log = new PrefixedLogger(nameof(NodeControllerTool));
			overlayRenderSystem = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
			renderingSystem = World.GetOrCreateSystemManaged<RenderingSystem>();
			toolOutputBarrier = World.GetOrCreateSystemManaged<ToolOutputBarrier>();
			validationSystem = World.GetOrCreateSystemManaged<ValidationSystem>();
			nodeReductionSystem = World.GetOrCreateSystemManaged<NodeReductionSystem>();
			audioManager = World.GetOrCreateSystemManaged<AudioManager>();
			soundQuery = GetEntityQuery(ComponentType.ReadOnly<ToolUXSoundSettingsData>());
			toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
			manager = new NodeControllerManager(EntityManager);
			textRenderer = new OverlayTextRenderer(overlayRenderSystem, renderingSystem);
			m_ConnectedEdgeLookup = GetBufferLookup<ConnectedEdge>(isReadOnly: true);
			m_EdgeComponentLookup = GetComponentLookup<Edge>(isReadOnly: true);
			m_TempLookup = GetComponentLookup<Temp>(isReadOnly: true);
			m_HiddenLookup = GetComponentLookup<Hidden>(isReadOnly: true);
			InitializeHandles();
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
			};

			foreach (var mode in modes.Values)
				mode.SetTool(this);
		}

		protected override JobHandle OnUpdate(JobHandle inputDeps)
		{
			m_ConnectedEdgeLookup.Update(this);
			m_EdgeComponentLookup.Update(this);
			m_TempLookup.Update(this);
			m_HiddenLookup.Update(this);
			ReapplyAllModifications();
			return inputDeps;
		}

		/// <summary>
		/// Creates an EdgeIterator for the given node, filtering middle connections
		/// and honouring Temp/Hidden edge states.
		/// </summary>
		public EdgeIterator CreateEdgeIterator(Entity nodeEntity) =>
			new EdgeIterator(
				Entity.Null, nodeEntity,
				m_ConnectedEdgeLookup, m_EdgeComponentLookup,
				m_TempLookup, m_HiddenLookup);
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
			Underground = false;
			validationSystem.Enabled = true;
			nodeReductionSystem.Enabled = true;
			textRenderer?.ClearCache();
			CleanupHandles();
		}

		protected override void OnDestroy()
		{
			DisposeHandles();
			textRenderer?.Dispose();
			textRenderer = null;
			base.OnDestroy();
		}

		public override PrefabBase GetPrefab() => null;
		public override bool TrySetPrefab(PrefabBase prefab) => false;

		public override void InitializeRaycast()
		{
			base.InitializeRaycast();
			m_ToolRaycastSystem.typeMask = underground
				? TypeMask.Net
				: TypeMask.Net | TypeMask.Terrain;
			m_ToolRaycastSystem.netLayerMask =
				Layer.Road | Layer.TrainTrack | Layer.TramTrack | Layer.Pathway | Layer.SubwayTrack;
			m_ToolRaycastSystem.collisionMask = underground
				? CollisionMask.Underground
				: CollisionMask.OnGround | CollisionMask.Overground;
		}
			





		

	}
}
