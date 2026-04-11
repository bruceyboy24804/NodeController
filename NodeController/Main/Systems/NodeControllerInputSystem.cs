namespace NodeController.Main.Systems {
	using Game.Common;
	using Game.Tools;
	using Game;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine.InputSystem;
	using NodeController.Extensions;
	using NodeController.Main.Tools;

	public partial class NodeControllerInputSystem : GameSystemBase
	{
		private PrefixedLogger m_Log;
		private NodeControllerTool tool;
		private ToolSystem toolSystem;
		private ToolRaycastSystem toolRaycastSystem;

		private bool wasMouseDown;
		private bool isDragging;
		private float3 dragStartPos;
		private const float DragThreshold = 0.5f;

		protected override void OnCreate()
		{
			base.OnCreate();
			m_Log = new PrefixedLogger(nameof(NodeControllerInputSystem));
			tool = World.GetOrCreateSystemManaged<NodeControllerTool>();
			toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
			toolRaycastSystem = World.GetOrCreateSystemManaged<ToolRaycastSystem>();
		}

		protected override void OnUpdate()
		{
			if (Mod.m_ToggleToolAction != null
				&& Mod.m_ToggleToolAction.WasPerformedThisFrame())
			{
				if (toolSystem.activeTool == tool)
					tool.Disable();
				else
					toolSystem.activeTool = tool;
				return;
			}

			if (toolSystem.activeTool != tool)
			{
				ResetState();
				return;
			}

			var mouse = Mouse.current;
			var keyboard = Keyboard.current;
			if (mouse == null || keyboard == null)
				return;

			if (keyboard.escapeKey.wasPressedThisFrame)
			{
				tool.Disable();
				return;
			}

			bool uiDisabled = (toolRaycastSystem.raycastFlags
				& (RaycastFlags.UIDisable | RaycastFlags.DebugDisable)) != 0;

			if (uiDisabled)
			{
				if (wasMouseDown && !mouse.leftButton.isPressed)
					ResetState();
				return;
			}

			bool leftDown = mouse.leftButton.wasPressedThisFrame;
			bool leftHeld = mouse.leftButton.isPressed;
			bool leftUp = mouse.leftButton.wasReleasedThisFrame;
			bool rightClicked = mouse.rightButton.wasPressedThisFrame;

			bool shiftHeld = keyboard.shiftKey.isPressed;
			bool altHeld = keyboard.altKey.isPressed;
			bool ctrlHeld = keyboard.ctrlKey.isPressed;
			float scrollDelta = Mouse.current.scroll.ReadValue().y;

			float3 mouseWorldPos = float3.zero;
			if (tool.TryGetRaycast(out var hit) != Entity.Null)
				mouseWorldPos = hit.m_Position;

			bool isMouseDown = false;
			bool isMouseUp = false;
			bool applyClick = false;

			if (leftDown)
			{
				wasMouseDown = true;
				isDragging = false;
				dragStartPos = mouseWorldPos;
				isMouseDown = true;
			}

			if (wasMouseDown && leftHeld && !isDragging)
			{
				var dist = math.distance(
					new float2(dragStartPos.x, dragStartPos.z),
					new float2(mouseWorldPos.x, mouseWorldPos.z));
				if (dist > DragThreshold)
					isDragging = true;
			}

			if (leftUp)
			{
				isMouseUp = true;
				if (!isDragging)
					applyClick = true;
				wasMouseDown = false;
				isDragging = false;
			}

			tool.ProcessInput(
				applyClick: applyClick,
				cancelClick: rightClicked,
				isMouseDown: isMouseDown,
				isMouseUp: isMouseUp,
				isDragging: isDragging && leftHeld,
				mouseWorldPos: mouseWorldPos,
				shiftHeld: shiftHeld,
				altHeld: altHeld,
				ctrlHeld: ctrlHeld,
				scrollDelta: scrollDelta);
		}

		private void ResetState()
		{
			wasMouseDown = false;
			isDragging = false;
		}
	}
}
