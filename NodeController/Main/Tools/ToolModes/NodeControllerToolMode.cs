namespace NodeController.Main.Tools.ToolModes {
	using Game.Common;
	using Game.Input;
	using Game.Net;
	using Game.Rendering;
	using Colossal.Mathematics;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine;
	using NodeController.Domain.Common;
	using NodeController.Domain.Components;
	using NodeController.Extensions;
	using NodeController.Main.Helpers;
	using NodeController.Main.Rendering;

	/// <summary>
	/// Base class for all NodeController tool modes.
	/// Mirrors the CS1 NodeControllerToolMode pattern.
	/// </summary>
	public abstract class NodeControllerToolMode
	{
		public abstract ToolModeType Type { get; }
		public virtual bool ShowPanel => true;

		protected NodeControllerTool Tool { get; private set; }
		protected NodeControllerManager Manager => Tool.Manager;
		protected EntityManager EntityManager => Tool.EntityManager;

		// Modifier key state, updated each frame from ProcessInput
		public bool ShiftHeld { get; set; }
		public bool CtrlHeld { get; set; }
		public bool AltHeld { get; set; }

		protected bool OnlyShiftHeld => ShiftHeld && !CtrlHeld && !AltHeld;
		protected bool OnlyCtrlHeld => CtrlHeld && !ShiftHeld && !AltHeld;
		protected bool OnlyAltHeld => AltHeld && !ShiftHeld && !CtrlHeld;

		protected int GetModifierState()
		{
			int state = 0;
			if (AltHeld) state += 1;
			if (CtrlHeld) state += 2;
			if (ShiftHeld) state += 4;
			return state;
		}

		protected static float3 SnapDelta(float3 delta, float step)
		{
			return new float3(
				math.round(delta.x / step) * step,
				math.round(delta.y / step) * step,
				math.round(delta.z / step) * step);
		}

		public void SetTool(NodeControllerTool tool)
		{
			Tool = tool;
		}

		/// <summary>
		/// Called when this mode becomes active.
		/// </summary>
		public void Activate(NodeControllerToolMode prevMode)
		{
			Reset(prevMode);
		}

		/// <summary>
		/// Called when this mode is deactivated.
		/// </summary>
		public virtual void Deactivate() { }

		/// <summary>
		/// Override to reset state when mode is entered.
		/// </summary>
		protected abstract void Reset(NodeControllerToolMode prevMode);

		/// <summary>
		/// Called every frame while this mode is active.
		/// </summary>
		public virtual void OnToolUpdate() { }

		/// <summary>
		/// Called when the mouse scroll wheel is moved.
		/// delta is normalised to +1 (scroll up) or -1 (scroll down).
		/// </summary>
		public virtual void OnScroll(float delta) { }

		/// <summary>
		/// Called when primary mouse button is clicked (down + up).
		/// </summary>
		public virtual void OnPrimaryMouseClicked() { }

		/// <summary>
		/// Called when secondary mouse button is clicked (right click / cancel).
		/// </summary>
		public virtual void OnSecondaryMouseClicked() { }

		/// <summary>
		/// Called when mouse button is pressed down.
		/// </summary>
		public virtual void OnMouseDown() { }

		/// <summary>
		/// Called when mouse button is released.
		/// </summary>
		public virtual void OnMouseUp() { }

		/// <summary>
		/// Called while mouse is being dragged.
		/// </summary>
		public virtual void OnMouseDrag(float3 mouseWorldPos) { }

		/// <summary>
		/// Enqueues overlay draw commands for this mode.
		/// Called by NCOverlayRenderSystem each frame.
		/// </summary>
		public abstract void RenderOverlay(NCOverlayRenderSystem renderer);

		// =============================================================
		// Handle callbacks (NT pattern)
		// Tool modes override these to react to handle interactions.
		// =============================================================

		/// <summary>Called when a handle is clicked (down + up, no drag).</summary>
		public virtual void OnHandleClick(Entity handle) { }

		/// <summary>Called when a handle drag starts (past threshold).</summary>
		public virtual void OnHandleDragStart(Entity handle) { }

		/// <summary>Called each frame while dragging a handle.</summary>
		public virtual void OnHandleDragging(Entity handle) { }

		/// <summary>Called when a handle drag ends (mouse released).</summary>
		public virtual void OnHandleDragEnd(Entity handle) { }

		/// <summary>
		/// Returns context-sensitive tooltip text for the current mode state.
		/// Override in subclasses to provide hints like CS1 NodeController.
		/// </summary>
		public virtual string GetToolInfo() => null;

		/// <summary>
		/// Returns non-bindable modifier key hints for the current mode.
		/// Displayed as StringTooltips, formatted like Platter's fake bindings.
		/// Override in subclasses to provide context-sensitive modifier hints.
		/// </summary>
		public virtual string[] GetModifierHints() => null;

		/// <summary>
		/// Returns ProxyActions whose InputHintTooltips should be shown
		/// for the current mode state. Returns null if none.
		/// </summary>
		public virtual ProxyAction[] GetHintActions() => null;

		/// <summary>
		/// Returns extra info text to display as a world-space overlay.
		/// Matches CS1's GetExtraInfo pattern.
		/// </summary>
		/// <param name="text">The text to display (e.g. offset value).</param>
		/// <param name="color">Text color.</param>
		/// <param name="size">Text size in world units.</param>
		/// <param name="position">World-space position for the text.</param>
		/// <param name="direction">Direction the text faces.</param>
		/// <returns>True if there is text to display.</returns>
		public virtual bool GetExtraInfo(
			out string text, out Color color, out float size,
			out float3 position, out float3 direction)
		{
			text = null;
			color = default;
			size = 0f;
			position = default;
			direction = default;
			return false;
		}

		// --- Helpers ---

		protected Entity TryGetRaycast(out RaycastHit hit)
		{
			return Tool.TryGetRaycast(out hit);
		}

		protected Entity ResolveNodeFromHit(Entity entity, RaycastHit hit)
		{
			return Tool.ResolveNodeFromHit(entity, hit);
		}

		protected float3 GetRayPosition(float height)
		{
			return Tool.GetRayPosition(height);
		}

		/// <summary>
		/// Writes modified bezier points directly to the Curve (NT pattern)
		/// and stores the absolute values for persistence. Call from tool
		/// modes during/after drags.
		/// </summary>
		protected void ApplyModification(
			SegmentEndData segEnd,
			float3 newEndpoint,
			float3 newControlPoint)
		{
			if (segEnd == null) return;

			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

			// Write directly to Curve (like NetworkTools)
			var curve = EntityManager.GetComponentData<Curve>(segEntity);
			var bezier = curve.m_Bezier;

			if (segEnd.IsStartNode)
			{
				bezier.a = newEndpoint;
				bezier.b = newControlPoint;
			}
			else
			{
				bezier.d = newEndpoint;
				bezier.c = newControlPoint;
			}

			curve.m_Bezier = bezier;
			EntityManager.SetComponentData(segEntity, curve);

			// Store absolute points in domain data
			segEnd.Endpoint = newEndpoint;
			segEnd.ControlPoint = newControlPoint;

			Tool.MarkEdgeAndNodeUpdated(segEnd.NodeEntity);
		}
	}
}
