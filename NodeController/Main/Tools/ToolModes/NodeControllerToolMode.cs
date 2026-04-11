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

	public abstract class NodeControllerToolMode
	{
		public abstract ToolModeType Type { get; }
		public virtual bool ShowPanel => true;

		protected NodeControllerTool Tool { get; private set; }
		protected NodeControllerManager Manager => Tool.Manager;
		protected EntityManager EntityManager => Tool.EntityManager;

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

		public void Activate(NodeControllerToolMode prevMode)
		{
			Reset(prevMode);
		}

		public virtual void Deactivate() { }

		protected abstract void Reset(NodeControllerToolMode prevMode);

		public virtual void OnToolUpdate() { }

		public virtual void OnScroll(float delta) { }

		public virtual void OnPrimaryMouseClicked() { }

		public virtual void OnSecondaryMouseClicked() { }

		public virtual void OnMouseDown() { }

		public virtual void OnMouseUp() { }

		public virtual void OnMouseDrag(float3 mouseWorldPos) { }

		public abstract void RenderOverlay(NCOverlayRenderSystem renderer);


		public virtual void OnHandleClick(Entity handle) { }

		public virtual void OnHandleDragStart(Entity handle) { }

		public virtual void OnHandleDragging(Entity handle) { }

		public virtual void OnHandleDragEnd(Entity handle) { }

		public virtual string GetToolInfo() => null;

		public virtual string[] GetModifierHints() => null;

		public virtual ProxyAction[] GetHintActions() => null;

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

		protected void ApplyModification(
			SegmentEndData segEnd,
			float3 newEndpoint,
			float3 newControlPoint)
		{
			if (segEnd == null) return;

			var segEntity = segEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)) return;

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

			segEnd.Endpoint = newEndpoint;
			segEnd.ControlPoint = newControlPoint;

			Tool.MarkEdgeAndNodeUpdated(segEnd.NodeEntity);
		}
	}
}
