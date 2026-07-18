using Game.Input;
using Game.UI.Tooltip;
using UnityEngine.InputSystem;

namespace NodeController.Main.Tools {
	using System.Collections.Generic;
	using System.Linq;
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
		private OverlayRenderSystem _overlayRenderSystem;
		private RenderingSystem _renderingSystem;
		private NodeController.Main.Systems.ModRaycastSystem _modRaycastSystem;
		private ToolOutputBarrier _toolOutputBarrier;
		public ToolOutputBarrier ToolOutputBarrier => _toolOutputBarrier;
		private ValidationSystem _validationSystem;
		private NodeReductionSystem _nodeReductionSystem;
		private AudioManager _audioManager;
		private EntityQuery _soundQuery;
		private ToolSystem _toolSystem;
		private OverlayTextRenderer _textRenderer;
		public OverlayTextRenderer TextRenderer => _textRenderer;

		private NodeControllerManager _manager;
		public NodeControllerManager Manager => _manager;
		public new EntityManager EntityManager => base.EntityManager;

		private BufferLookup<ConnectedEdge> _mConnectedEdgeLookup;
		private ComponentLookup<Edge> _mEdgeComponentLookup;
		private ComponentLookup<Temp> _mTempLookup;
		private ComponentLookup<Hidden> _mHiddenLookup;

		public Dictionary<ToolModeType, NodeControllerToolMode> _modes;
		private NodeControllerToolMode _currentMode;

		private bool _mWasMouseDown;
		private bool _mIsDragging;
		private float3 _mDragStartPos;
		private float2 _mDragStartMousePos;
		private const float InputDragThreshold = 0.5f;
		private const float InputDragThresholdPixels = 4f;

		public ToolModeType CurrentModeType => _currentMode?.Type ?? ToolModeType.Select;
		public NodeControllerToolMode CurrentMode => _currentMode;

		private Entity _selectedNode;
		public Entity SelectedNode => _selectedNode;

		// Set to true after ResetToDefault so DeselectNode doesn't re-persist defaults
		private bool _mSuppressPersist;

		// -1 = all, -2 = none, 0+ = specific segment index (set by UI hover)
		public int HoveredSegmentIndex { get; set; } = -2;

		private bool _underground;
		public bool Underground
		{
			get => _underground;
			set
			{
				_underground = value;
				requireUnderground = value;
			}
		}

		public ProxyAction ResetNodeAction;
		public ProxyAction StraightenAction;
		public ProxyAction AlignSegmentEndsAction;
		public ProxyAction ChangeMainSlopeAction;
		public ProxyAction RotateLeftAction;
		public ProxyAction RotateRightAction;
		public ProxyAction AltScrollAction;
		public ProxyAction CtrlScrollAction;
		public ProxyAction ShiftCtrlScrollAction;
		private bool _inputActionsBound;

		public IProxyAction _mApplyProxy;
		public IProxyAction _mSecondaryApplyProxy;
		public IProxyAction _mPreciseRotationProxy;
		private System.Reflection.MethodInfo _mPreciseReadValueMethod;
		private System.Reflection.MethodInfo _mPreciseIsInProgressMethod;
		public Keyboard kb = Keyboard.current;

		


		public float ReadPreciseRotationInput()
		{
			if (_mPreciseRotationProxy == null)
				return 0f;

			try
			{
				if (_mPreciseReadValueMethod == null)
				{
					var readValueDef = _mPreciseRotationProxy.GetType()
						.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
						.FirstOrDefault(m => m.Name == "ReadValue"
							&& m.IsGenericMethodDefinition
							&& m.GetGenericArguments().Length == 1
							&& m.GetParameters().Length == 0);

					if (readValueDef != null)
						_mPreciseReadValueMethod = readValueDef.MakeGenericMethod(typeof(float));
				}

				if (_mPreciseReadValueMethod != null)
				{
					var value = _mPreciseReadValueMethod.Invoke(_mPreciseRotationProxy, null);
					if (value is float f)
						return f;
				}
			}
			catch
			{
				return 0f;
			}

			return 0f;
		}

		public bool IsPreciseRotationInProgress()
		{
			if (_mPreciseRotationProxy == null)
				return false;

			try
			{
				if (_mPreciseIsInProgressMethod == null)
				{
					_mPreciseIsInProgressMethod = _mPreciseRotationProxy.GetType()
						.GetMethod("IsInProgress", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
				}

				if (_mPreciseIsInProgressMethod != null)
				{
					var value = _mPreciseIsInProgressMethod.Invoke(_mPreciseRotationProxy, null);
					if (value is bool b)
						return b;
				}
			}
			catch
			{
				return math.abs(ReadPreciseRotationInput()) > 0.0001f;
			}

			return math.abs(ReadPreciseRotationInput()) > 0.0001f;
		}

		private void TryBindInputActions()
		{
			var settings = Setting.Instance ?? Mod.MSetting;
			if (settings == null) return;

			RotateLeftAction = settings.GetAction(Setting.BindingActions.KRotateLeftActionName);
			RotateRightAction = settings.GetAction(Setting.BindingActions.KRotateRightActionName);
			AltScrollAction = InputManager.instance.FindAction("NodeController.NodeController.Mod", "XAxisAction");
			CtrlScrollAction = InputManager.instance.FindAction("NodeController.NodeController.Mod", "YAxisAction");
			ShiftCtrlScrollAction = InputManager.instance.FindAction("NodeController.NodeController.Mod", "VerticalMovementAction");

			ResetNodeAction = settings.GetAction(Setting.BindingActions.KResetNodeActionName);
			StraightenAction = settings.GetAction(Setting.BindingActions.KStraightenActionName);
			AlignSegmentEndsAction = settings.GetAction(Setting.BindingActions.KAlignSegmentEndsActionName);
			ChangeMainSlopeAction = settings.GetAction(Setting.BindingActions.KChangeMainSlopeActionName);
			
			

			_inputActionsBound = true;
		}

		protected override void OnCreate()
		{
			base.OnCreate();
			_overlayRenderSystem = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
			_renderingSystem = World.GetOrCreateSystemManaged<RenderingSystem>();
			_modRaycastSystem = World.GetOrCreateSystemManaged<NodeController.Main.Systems.ModRaycastSystem>();
			_toolOutputBarrier = World.GetOrCreateSystemManaged<ToolOutputBarrier>();
			_validationSystem = World.GetOrCreateSystemManaged<ValidationSystem>();
			_nodeReductionSystem = World.GetOrCreateSystemManaged<NodeReductionSystem>();
			_audioManager = World.GetOrCreateSystemManaged<AudioManager>();
			_soundQuery = GetEntityQuery(ComponentType.ReadOnly<ToolUXSoundSettingsData>());
			_toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
			_manager = new NodeControllerManager(EntityManager);
			_textRenderer = new OverlayTextRenderer(_overlayRenderSystem, _renderingSystem);

			_mApplyProxy = applyAction;
			_mSecondaryApplyProxy = secondaryApplyAction;
			_mPreciseRotationProxy = (typeof(InputManager)
				.GetProperty("toolActionCollection", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
				?.GetValue(InputManager.instance) as UIInputActionCollection)
				?.GetActionState("Precise Rotation", toolID);
			TryBindInputActions();

			
			
			
			
			_mConnectedEdgeLookup = GetBufferLookup<ConnectedEdge>(isReadOnly: true);
			_mEdgeComponentLookup = GetComponentLookup<Edge>(isReadOnly: true);
			_mTempLookup = GetComponentLookup<Temp>(isReadOnly: true);
			_mHiddenLookup = GetComponentLookup<Hidden>(isReadOnly: true);
			InitializeHandles();
			_modes = new Dictionary<ToolModeType, NodeControllerToolMode>
			{
				{ ToolModeType.Select, new SelectNodeToolMode() },
				{ ToolModeType.Edit, new EditNodeToolMode() },
				{ ToolModeType.DragEnd, new DragSegmentEndToolMode() },
				{ ToolModeType.RotateEnd, new RotateSegmentEndToolMode() },
				//{ ToolModeType.RotateCorner, new RotateCornerToolMode() },
				//{ ToolModeType.DragCorner,   new DragCornerToolMode() },
				{ ToolModeType.Align, new AlignSegmentEndsToolMode() },
				{ ToolModeType.ChangeMain, new ChangeMainSlopeDirectionToolMode() },
			};

			foreach (var mode in _modes.Values) mode.SetTool(this);
		}

		

		protected override JobHandle OnUpdate(JobHandle inputDeps)
		{
			_mConnectedEdgeLookup.Update(this);
			_mEdgeComponentLookup.Update(this);
			_mTempLookup.Update(this);
			_mHiddenLookup.Update(this);
			ReapplyAllModifications();

			if (!_inputActionsBound)
				TryBindInputActions();

			if (_currentMode is DragSegmentEndToolMode dragMode
				&& dragMode.SegmentEnd != null
				&& dragMode.SegmentEnd.Mode == Mode.FreeForm)
			{
				if (AltScrollAction != null) AltScrollAction.shouldBeEnabled = true;
				if (CtrlScrollAction != null) CtrlScrollAction.shouldBeEnabled = true;
				if (ShiftCtrlScrollAction != null) ShiftCtrlScrollAction.shouldBeEnabled = true;
			}

			var keyboard = Keyboard.current;
			var mouse = Mouse.current;

			// Escape.
			bool escapePressed = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
			if (escapePressed)
			{
				Disable();
				return inputDeps;
			}

			bool leftDown = mouse != null && mouse.leftButton.wasPressedThisFrame;
			bool leftHeld = mouse != null && mouse.leftButton.isPressed;
			bool leftUp   = mouse != null && mouse.leftButton.wasReleasedThisFrame;
			bool rightClicked = (_mSecondaryApplyProxy != null && _mSecondaryApplyProxy.WasPressedThisFrame())
				|| (mouse != null && mouse.rightButton.wasPressedThisFrame);

			bool uiDisabled = (m_ToolRaycastSystem.raycastFlags
				& (RaycastFlags.UIDisable | RaycastFlags.DebugDisable)) != 0;
			if (uiDisabled)
			{
				if (_mWasMouseDown && !leftHeld)
				{
					_mWasMouseDown = false;
					_mIsDragging = false;
				}
				return inputDeps;
			}
			float scrollDelta = mouse != null ? mouse.scroll.ReadValue().y : 0f;

			float3 mouseWorldPos = float3.zero;
			if (TryGetRaycast(out var hit) != Entity.Null)
				mouseWorldPos = hit.m_Position;

			bool isMouseDown = false;
			bool isMouseUp   = false;
			bool applyClick  = false;

			if (leftDown)
			{
				_mWasMouseDown = true;
				_mIsDragging = false;
				_mDragStartPos = mouseWorldPos;
				_mDragStartMousePos = mouse != null ? (float2)mouse.position.ReadValue() : float2.zero;
				isMouseDown = true;
			}

			if (_mWasMouseDown && leftHeld && !_mIsDragging)
			{
				var worldDist = math.distance(
					new float2(_mDragStartPos.x, _mDragStartPos.z),
					new float2(mouseWorldPos.x, mouseWorldPos.z));

				var currentMousePos = mouse != null ? (float2)mouse.position.ReadValue() : _mDragStartMousePos;
				var screenDist = math.distance(_mDragStartMousePos, currentMousePos);

				if (worldDist > InputDragThreshold || screenDist > InputDragThresholdPixels)
					_mIsDragging = true;
			}

			if (leftUp)
			{
				isMouseUp = true;
				if (!_mIsDragging)
					applyClick = true;
				_mWasMouseDown = false;
				_mIsDragging = false;
			}

			ProcessInput(
				applyClick: applyClick,
				cancelClick: rightClicked,
				isMouseDown: isMouseDown,
				isMouseUp: isMouseUp,
				isDragging: _mIsDragging && leftHeld,
				mouseWorldPos: mouseWorldPos,
				scrollDelta: scrollDelta);

			return inputDeps;
		}

		public EdgeIterator CreateEdgeIterator(Entity nodeEntity) =>
			new EdgeIterator(
				Entity.Null, nodeEntity,
				_mConnectedEdgeLookup, _mEdgeComponentLookup,
				_mTempLookup, _mHiddenLookup);
		protected override void OnStartRunning()
		{
			base.OnStartRunning();
			TryBindInputActions();
			_mApplyProxy.shouldBeEnabled = true;
			_mSecondaryApplyProxy.shouldBeEnabled = true;
			if (_mPreciseRotationProxy != null) _mPreciseRotationProxy.shouldBeEnabled = true;
			_validationSystem.Enabled = false;
			_nodeReductionSystem.Enabled = false;
			_selectedNode = Entity.Null;
			SetMode(ToolModeType.Select);
			ResetNodeAction.shouldBeEnabled = true;
			StraightenAction.shouldBeEnabled = true;
			AlignSegmentEndsAction.shouldBeEnabled = true;
			ChangeMainSlopeAction.shouldBeEnabled = true;
			RotateLeftAction.shouldBeEnabled = true;
			RotateRightAction.shouldBeEnabled = true;
			CtrlScrollAction.shouldBeEnabled = true;
			ShiftCtrlScrollAction.shouldBeEnabled = true;
			AltScrollAction.shouldBeEnabled = true;
		}
			
	

		protected override void OnStopRunning()
		{
			base.OnStopRunning();
			if (_selectedNode != Entity.Null && !_mSuppressPersist)
				_manager.PersistNodeToEcs(_selectedNode);
			_mSuppressPersist = false;
			_currentMode?.Deactivate();
			_currentMode = null;
			_selectedNode = Entity.Null;
			Underground = false;
			if (_modRaycastSystem != null)
				_modRaycastSystem.Enabled = false;
			_validationSystem.Enabled = true;
			_nodeReductionSystem.Enabled = true;
			_mApplyProxy.shouldBeEnabled = false;
			_mSecondaryApplyProxy.shouldBeEnabled = false;
			if (_mPreciseRotationProxy != null) _mPreciseRotationProxy.shouldBeEnabled = false;
			_textRenderer?.ClearCache();
			CleanupHandles();
			ResetNodeAction.shouldBeEnabled = false;
			StraightenAction.shouldBeEnabled = false;
			AlignSegmentEndsAction.shouldBeEnabled = false;
			ChangeMainSlopeAction.shouldBeEnabled = false;
			RotateLeftAction.shouldBeEnabled = false;
			RotateRightAction.shouldBeEnabled = false;
			CtrlScrollAction.shouldBeEnabled = false;
			ShiftCtrlScrollAction.shouldBeEnabled = false;
			AltScrollAction.shouldBeEnabled = false;
		}

		protected override void OnDestroy()
		{
			DisposeHandles();
			_textRenderer?.Dispose();
			_textRenderer = null;
			base.OnDestroy();
		}

		public override PrefabBase GetPrefab() => null;
		public override bool TrySetPrefab(PrefabBase prefab) => false;

		public override void InitializeRaycast()
		{
			base.InitializeRaycast();
			// Keep selection/edit interactions net-only so terrain does not steal hits when camera is very close.
			m_ToolRaycastSystem.typeMask = TypeMask.Net;
			m_ToolRaycastSystem.netLayerMask =
				Layer.Road | Layer.TrainTrack | Layer.TramTrack | Layer.Pathway | Layer.SubwayTrack;
			m_ToolRaycastSystem.collisionMask = _underground
				? CollisionMask.Underground
				: CollisionMask.OnGround | CollisionMask.Overground;
		}
	}
}
