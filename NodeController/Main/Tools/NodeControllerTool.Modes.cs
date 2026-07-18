namespace NodeController.Main.Tools {
	using Game.Net;
	using Game.Tools;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Domain.Components;
	using NodeController.Main.Tools.ToolModes;
	using HI = HardcodedInput;

	public partial class NodeControllerTool
	{

		public void SetMode(ToolModeType type)
		{
			if (!_modes.TryGetValue(type, out var newMode))
				return;

			var prevMode = _currentMode;
			_currentMode?.Deactivate();

			// Enable edit-mode-only actions only while in Edit mode
			var enteringEdit = type == ToolModeType.Edit;
			if (ResetNodeAction != null) ResetNodeAction.shouldBeEnabled = enteringEdit;
			if (StraightenAction != null) StraightenAction.shouldBeEnabled = enteringEdit;
			if (AlignSegmentEndsAction != null) AlignSegmentEndsAction.shouldBeEnabled = enteringEdit;
			if (ChangeMainSlopeAction != null) ChangeMainSlopeAction.shouldBeEnabled = enteringEdit;

			_currentMode = newMode;
			_currentMode.Activate(prevMode);
		}

		public void SetDefaultMode()
		{
			SetMode(_selectedNode != Entity.Null ? ToolModeType.Edit : ToolModeType.Select);
		}

		public void Disable()
		{
			if (_selectedNode != Entity.Null)
				RemoveHighlight(_selectedNode);
			_selectedNode = Entity.Null;
			_currentMode?.Deactivate();
			_currentMode = null;
			_toolSystem.activeTool = m_DefaultToolSystem;
		}


		public void ProcessInput(
			bool applyClick, bool cancelClick,
			bool isMouseDown = false, bool isMouseUp = false,
			bool isDragging = false, float3 mouseWorldPos = default,
			float scrollDelta = 0f)
		{
			if (_currentMode == null) return;
			if (CurrentMode.Type == ToolModeType.Edit && !isDragging)
			{
				if (AlignSegmentEndsAction != null && AlignSegmentEndsAction.WasPressedThisFrame())
				{
					SetMode(ToolModeType.Align);
					return;
				}
				if (ChangeMainSlopeAction != null && ChangeMainSlopeAction.WasPressedThisFrame())
				{
					SetMode(ToolModeType.ChangeMain);
					return;
				}
			}

			_currentMode.OnToolUpdate();

			if (math.abs(scrollDelta) > 0.001f)
				_currentMode.OnScroll(math.sign(scrollDelta));

			if (cancelClick)
			{
				_currentMode.OnSecondaryMouseClicked();
				return;
			}

			if (isMouseDown)
				_currentMode.OnMouseDown();

			if (isDragging)
				_currentMode.OnMouseDrag(mouseWorldPos);

			if (isMouseUp)
				_currentMode.OnMouseUp();

			if (applyClick && !isDragging)
				_currentMode.OnPrimaryMouseClicked();
		}


		public void SelectNode(Entity nodeEntity)
		{
			_selectedNode = nodeEntity;

			_manager.CaptureOriginalEcs(nodeEntity);

			var edgeIter = CreateEdgeIterator(nodeEntity);
			EdgeIteratorValue iterVal;
			while (edgeIter.GetNext(out iterVal))
			{
				var segEnd = _manager.GetOrCreateSegmentEndData(iterVal.m_Edge, nodeEntity);
				_manager.InitializeSegmentEnd(segEnd);
				segEnd.CrosswalkMode = ReadCrosswalkFromEcs(segEnd);
			}

			// Restore any previously persisted user settings BEFORE RecalculateNode
			// so that offset/rotate/etc. are applied during CalculateOffset.
			_manager.TryLoadNodeFromEcs(nodeEntity);

			_manager.RecalculateNode(nodeEntity);

			// Write NC_NodeData / NC_SegmentEndData immediately so they exist on
			// the entity during editing (not only after deselect).
			_manager.PersistNodeToEcs(nodeEntity);

			// Mark the node as actively selected for rendering systems.
			if (!EntityManager.HasComponent<NcHighlighted>(nodeEntity))
				EntityManager.AddComponentData(nodeEntity, NcHighlighted.Default);
		}

		public void DeselectNode()
		{
			if (_selectedNode != Entity.Null)
			{
				if (!_mSuppressPersist)
					_manager.PersistNodeToEcs(_selectedNode);
				_mSuppressPersist = false;

				RemoveHighlight(_selectedNode);

				var segEnds = _manager.GetSegmentEnds(_selectedNode);
				if (segEnds != null)
				{
					foreach (var segEnd in segEnds)
						segEnd.HasBaseline = false;
				}
			}

			_selectedNode = Entity.Null;
		}
	}
}