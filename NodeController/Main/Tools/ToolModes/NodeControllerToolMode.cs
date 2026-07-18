using System;
using System.Collections.Generic;
using Game.UI.Tooltip;
using Colossal.Mathematics;
using Game.Input;
using UnityEngine.InputSystem;

namespace NodeController.Main.Tools.ToolModes {
	using Game.Common;
	using Game.Net;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine;
	using Domain.Common;
	using Helpers;
	using Rendering;

	public abstract class NodeControllerToolMode
	{
		public abstract ToolModeType Type { get; }
		public virtual bool ShowPanel => true;

		protected NodeControllerTool Tool { get; private set; }
		protected NodeControllerManager Manager => Tool.Manager;
		protected EntityManager EntityManager => Tool.EntityManager;

		

		

		

		protected bool OnlyShiftHeld => HardcodedInput.IsOnlyShiftHeld(Keyboard.current);
		protected bool OnlyCtrlHeld  => HardcodedInput.IsOnlyCtrlHeld(Keyboard.current);
		protected bool OnlyAltHeld   => HardcodedInput.IsOnlyAltHeld(Keyboard.current);
		protected bool ShiftHeld     => HardcodedInput.IsShiftHeld(Keyboard.current);
		protected bool CtrlHeld      => HardcodedInput.IsCtrlHeld(Keyboard.current);
		protected bool AltHeld       => HardcodedInput.IsAltHeld(Keyboard.current);

		protected int GetModifierState()
		{
			var kb = Keyboard.current;
			int state = 0;
			if (HardcodedInput.IsAltHeld(kb)) state += 1;
			if (HardcodedInput.IsCtrlHeld(kb)) state += 2;
			if (HardcodedInput.IsShiftHeld(kb)) state += 4;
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

		public abstract void RenderOverlay(NcOverlayRenderSystem renderer);

		public virtual IReadOnlyList<ITooltipEntry> GetHintTooltips(ProxyAction leftMouse, ProxyAction rightMouse)
			=> Array.Empty<ITooltipEntry>();

		public virtual IReadOnlyList<ITooltipEntry> GetHintTooltips(
			ProxyAction leftMouse,
			ProxyAction rightMouse,
			ProxyAction preciseRotation)
		{
			return GetHintTooltips(leftMouse, rightMouse);
		}
		public virtual ProxyAction[] GetActions() => null;
		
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

			var bezier = EntityManager.GetComponentData<Curve>(segEnd.SegmentEntity).m_Bezier;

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

			ApplyBezierModification(segEnd, bezier);
		}

		protected void ApplyBezierModification(
			SegmentEndData segEnd,
			Bezier4x3 bezier)
		{
			if (segEnd == null) return;

			Tool.WriteCurveAll(segEnd, bezier);

			segEnd.Endpoint = segEnd.IsStartNode ? bezier.a : bezier.d;
			segEnd.ControlPoint = segEnd.IsStartNode ? bezier.b : bezier.c;

			Tool.MarkEdgeAndNodeUpdated(segEnd.NodeEntity);
		}
	}
}
