namespace NodeController.Main.Tools {
	using Game.Net;
	using Game.Tools;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Main.Tools.ToolModes;

	public partial class NodeControllerTool
	{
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
			toolSystem.activeTool = m_DefaultToolSystem;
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
			bool ctrlHeld = false, float scrollDelta = 0f)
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
					SetMode(ToolModeType.ChangeMain);
					return;
				}
			}

			currentMode.OnToolUpdate();

			if (math.abs(scrollDelta) > 0.001f)
				currentMode.OnScroll(math.sign(scrollDelta));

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

			var edgeIter = CreateEdgeIterator(nodeEntity);
			EdgeIteratorValue iterVal;
			while (edgeIter.GetNext(out iterVal))
			{
				var segEnd = manager.GetOrCreateSegmentEndData(iterVal.m_Edge, nodeEntity);
				manager.InitializeSegmentEnd(segEnd);
				segEnd.CrosswalkMode = ReadCrosswalkFromECS(segEnd);
			}

			manager.RecalculateNode(nodeEntity);
		}

		public void DeselectNode()
		{
			// Reset HasBaseline for all segment ends of the deselected node so that
			// the next SelectNode re-reads OriginalEndpoint/OriginalControlPoint from
			// ECS. This lets external tools (NetworkTools slope, etc.) make changes
			// while NC is not active, and have those changes adopted as the new
			// baseline on next select instead of being overwritten by our stale cache.
			if (selectedNode != Entity.Null)
			{
				var segEnds = manager.GetSegmentEnds(selectedNode);
				if (segEnds != null)
				{
					foreach (var segEnd in segEnds)
						segEnd.HasBaseline = false;
				}
			}

			selectedNode = Entity.Null;
		}
	}
}
