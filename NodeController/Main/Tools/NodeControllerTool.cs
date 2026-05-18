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

	public partial class NodeControllerTool : ToolBaseSystem
	{
		public override string toolID => "NodeController";

		private OverlayRenderSystem overlayRenderSystem;
		private RenderingSystem renderingSystem;
		private ToolOutputBarrier toolOutputBarrier;
		public ToolOutputBarrier ToolOutputBarrier => toolOutputBarrier;
		private ValidationSystem validationSystem;
		private NodeReductionSystem nodeReductionSystem;

		private AudioManager audioManager;
		private EntityQuery soundQuery;
		private ToolSystem toolSystem;
		private OverlayTextRenderer textRenderer;
		public OverlayTextRenderer TextRenderer => textRenderer;

		private NodeControllerManager manager;
		public NodeControllerManager Manager => manager;
		public new EntityManager EntityManager => base.EntityManager;

		private BufferLookup<ConnectedEdge> m_ConnectedEdgeLookup;
		private ComponentLookup<Edge> m_EdgeComponentLookup;
		private ComponentLookup<Temp> m_TempLookup;
		private ComponentLookup<Hidden> m_HiddenLookup;

		private Dictionary<ToolModeType, NodeControllerToolMode> modes;
		private NodeControllerToolMode currentMode;

		public ToolModeType CurrentModeType => currentMode?.Type ?? ToolModeType.Select;
		public NodeControllerToolMode CurrentMode => currentMode;

		private Entity selectedNode;
		public Entity SelectedNode => selectedNode;

		// Set to true after ResetToDefault so DeselectNode doesn't re-persist defaults
		private bool m_SuppressPersist;

		// -1 = all, -2 = none, 0+ = specific segment index (set by UI hover)
		public int HoveredSegmentIndex { get; set; } = -2;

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


		protected override void OnCreate()
		{
			base.OnCreate();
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
			if (selectedNode != Entity.Null && !m_SuppressPersist)
				manager.PersistNodeToECS(selectedNode);
			m_SuppressPersist = false;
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
