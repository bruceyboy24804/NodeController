namespace NodeController.Main.Systems {
	using Game.Common;
	using Game.Tools;
	using Game;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine.InputSystem;
	using NodeController.Extensions;
	using NodeController.Main.Tools;

	/// <summary>
	/// Reads mouse/keyboard input each frame and forwards events
	/// to the NodeControllerTool's ProcessInput method.
	///
	/// Clicks are gated behind ToolRaycastSystem.raycastFlags: when
	/// CS2 sets UIDisable (e.g. a panel has mouse focus) or DebugDisable
	/// we skip processing — same check Traffic/NetworkTools use inside
	/// ToolBaseSystem.OnUpdate.
	/// </summary>
	public partial class NodeControllerInputSystem : GameSystemBase
	{
		private PrefixedLogger m_Log;
		private NodeControllerTool tool;
		private ToolSystem toolSystem;
		private ToolRaycastSystem toolRaycastSystem;

		// Drag tracking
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
			// Handle tool toggle hotkey (works even when tool is not active)
			if (Mod.m_ToggleToolAction != null
				&& Mod.m_ToggleToolAction.WasPerformedThisFrame())
			{
				if (toolSystem.activeTool == tool)
					tool.Disable();
				else
					toolSystem.activeTool = tool;
				return;
			}

			// Only process mouse/keyboard input when our tool is active
			if (toolSystem.activeTool != tool)
			{
				ResetState();
				return;
			}

			var mouse = Mouse.current;
			var keyboard = Keyboard.current;
			if (mouse == null || keyboard == null)
				return;

			// --- Escape to deactivate tool ---
			if (keyboard.escapeKey.wasPressedThisFrame)
			{
				tool.Disable();
				return;
			}

			// --- UI / focus guard ---
			// Same flag check Traffic uses: skip click processing when CS2 UI
			// panels have mouse focus or the game window is unfocused.
			bool uiDisabled = (toolRaycastSystem.raycastFlags
				& (RaycastFlags.UIDisable | RaycastFlags.DebugDisable)) != 0;

			if (uiDisabled)
			{
				// Don't register clicks while UI owns the mouse, but do cancel
				// any in-progress drag so we don't get a stuck drag on refocus.
				if (wasMouseDown && !mouse.leftButton.isPressed)
					ResetState();
				return;
			}

			// --- Mouse state ---
			bool leftDown = mouse.leftButton.wasPressedThisFrame;
			bool leftHeld = mouse.leftButton.isPressed;
			bool leftUp = mouse.leftButton.wasReleasedThisFrame;
			bool rightClicked = mouse.rightButton.wasPressedThisFrame;

			// --- Modifier keys ---
			bool shiftHeld = keyboard.shiftKey.isPressed;
			bool altHeld = keyboard.altKey.isPressed;
			bool ctrlHeld = keyboard.ctrlKey.isPressed;
			float scrollDelta = Mouse.current.scroll.ReadValue().y;

			// --- Get mouse world position from raycast ---
			float3 mouseWorldPos = float3.zero;
			if (tool.TryGetRaycast(out var hit) != Entity.Null)
				mouseWorldPos = hit.m_Position;

			// --- Drag detection ---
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

			// --- Forward to tool ---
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
