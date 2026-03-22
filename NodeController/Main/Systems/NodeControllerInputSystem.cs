using Game;
using Game.Tools;
using NodeController.Main.Tools;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.InputSystem;

namespace NodeController.Main.Systems
{
	/// <summary>
	/// Reads mouse/keyboard input each frame and forwards events
	/// to the NodeControllerTool's ProcessInput method.
	/// Also handles undo/redo keyboard shortcuts and modifier keys
	/// for Align (Shift) and ChangeMain (Alt) modes.
	/// </summary>
	public partial class NodeControllerInputSystem : GameSystemBase
	{
		private NodeControllerTool tool;
		private ToolSystem toolSystem;

		// Drag tracking
		private bool wasMouseDown;
		private bool isDragging;
		private float3 dragStartPos;
		private const float DragThreshold = 0.5f;

		protected override void OnCreate()
		{
			base.OnCreate();
			tool = World.GetOrCreateSystemManaged<NodeControllerTool>();
			toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
		}

		protected override void OnUpdate()
		{
			// Handle tool toggle hotkey (works even when tool is not active)
			if (Mod.m_ToggleToolAction != null
				&& Mod.m_ToggleToolAction.WasPerformedThisFrame())
			{
				if (toolSystem.activeTool == tool)
					toolSystem.activeTool = null;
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
				toolSystem.activeTool = null;
				return;
			}

			// --- Mouse state ---
			bool leftDown = mouse.leftButton.wasPressedThisFrame;
			bool leftHeld = mouse.leftButton.isPressed;
			bool leftUp = mouse.leftButton.wasReleasedThisFrame;
			bool rightClicked = mouse.rightButton.wasPressedThisFrame;

			// --- Modifier keys for special modes ---
			bool shiftHeld = keyboard.shiftKey.isPressed;
			bool altHeld = keyboard.altKey.isPressed;
			bool ctrlHeld = keyboard.ctrlKey.isPressed;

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
				ctrlHeld: ctrlHeld);

			// Re-apply is now handled by NodeControllerTool.OnUpdate (runs after InputSystem).
		}

		private void ResetState()
		{
			wasMouseDown = false;
			isDragging = false;
		}
	}
}
