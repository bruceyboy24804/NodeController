namespace NodeController.Main.Tools {
	using Game.Net;
	using Game.Tools;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Main.Tools.ToolModes;

	public partial class NodeControllerTool
	{

		public void SetMode(ToolModeType type)
		{
			if (!modes.TryGetValue(type, out var newMode))
				return;

			var prevMode = currentMode;
			currentMode?.Deactivate();
			currentMode = newMode;
			currentMode.Activate(prevMode);
		}

		public void SetDefaultMode()
		{
			SetMode(selectedNode != Entity.Null ? ToolModeType.Edit : ToolModeType.Select);
		}

		public void Disable()
		{
			selectedNode = Entity.Null;
			currentMode?.Deactivate();
			currentMode = null;
			toolSystem.activeTool = m_DefaultToolSystem;
		}


		public void ProcessInput(
			bool applyClick, bool cancelClick,
			bool isMouseDown = false, bool isMouseUp = false,
			bool isDragging = false, float3 mouseWorldPos = default,
			bool shiftHeld = false, bool altHeld = false,
			bool ctrlHeld = false, float scrollDelta = 0f)
		{
			if (currentMode == null) return;

			currentMode.ShiftHeld = shiftHeld;
			currentMode.CtrlHeld = ctrlHeld;
			currentMode.AltHeld = altHeld;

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


		public void SelectNode(Entity nodeEntity)
		{
			selectedNode = nodeEntity;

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
