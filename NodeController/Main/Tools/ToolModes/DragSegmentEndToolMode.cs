using System;
using System.Collections.Generic;
using Game.Tools;
using Game.UI.Tooltip;

namespace NodeController.Main.Tools.ToolModes {
	using Game.Input;
	using Game.Net;
	using Game.Rendering;
	using Colossal.Mathematics;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine.InputSystem;
	using UnityEngine;
	using NodeController.Domain.Common;
	using NodeController.Extensions;
	using NodeController.Main.Rendering;
	using Mode = NodeController.Domain.Common.Mode;
	using HI =  HardcodedInput;

	public class DragSegmentEndToolMode : NodeControllerToolMode
	{
		public enum DragMode
		{
			NoneFreeForm,
			FreeFormWithScroll,
			FreeForm
		}
		
		public override ToolModeType Type => ToolModeType.DragEnd;
		public override bool ShowPanel => true;

		public SegmentEndData SegmentEnd { get; private set; }

		private float CachedRotate { get; set; }

		private float3 _cachedEndpoint;
		private float3 _cachedControlPoint;
		private float3 _cachedDragOrigin;
		private float _cachedDeltaHeight;
		private float3 _freeFormMouseDelta;
		private float3 _freeFormScrollDelta;
		private int _wasModifierState;
		

		private Keyboard kb = Keyboard.current;
		
		private float RoundTo => HI.IsShiftHeld(kb) ? 1f : 0.1f;

		private DragMode CurrentDragMode
		{
			get
			{
				if (SegmentEnd == null || SegmentEnd.Mode != Mode.FreeForm)
					return DragMode.NoneFreeForm;
				if (Mod.MSetting.EnableScrollWheelFreeForm && SegmentEnd.Mode == Mode.FreeForm)
					return DragMode.FreeFormWithScroll;
				return DragMode.FreeForm;
			}
		}
			
		

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			if (prevMode is EditNodeToolMode editMode)
				SegmentEnd = editMode.HoverSegmentCenter;
			else if (prevMode is DragSegmentEndToolMode dragMode)
				SegmentEnd = dragMode.SegmentEnd;
			else
				SegmentEnd = null;

			if (SegmentEnd == null) return;

			if (SegmentEnd.Mode != Mode.FreeForm)
			{
				CachedRotate = SegmentEnd.IsMinBorderT ? 0f : SegmentEnd.RotateAngle;
			}
			else
			{
				_cachedEndpoint = SegmentEnd.Endpoint;
				_cachedControlPoint = SegmentEnd.ControlPoint;
				_cachedDragOrigin = SegmentEnd.Endpoint;
				_cachedDeltaHeight = 0f;
				_freeFormMouseDelta = float3.zero;
				_freeFormScrollDelta = float3.zero;
				_wasModifierState = 0;
			}
		}

		public override void OnToolUpdate()
		{
			if (SegmentEnd == null) return;

			if (SegmentEnd.Mode == Mode.FreeForm)
			{
				var isPressed = GetModifierState();
				if (isPressed != _wasModifierState)
					Reset(this);
				_wasModifierState = isPressed;
			}
		}

		

		public override void OnMouseDrag(float3 mouseWorldPos)
		{
			if (SegmentEnd == null) return;

			if (SegmentEnd.Mode != Mode.FreeForm)
				DragNonFreeForm();
			else
				DragFreeForm();
		}

		public override void OnScroll(float delta)
		{
			if (SegmentEnd == null || SegmentEnd.Mode != Mode.FreeForm)
				return;
			if (Mod.MSetting == null || !Mod.MSetting.EnableScrollWheelFreeForm)
				return;
			var setting = Mod.MSetting;
			if (setting == null) return;
			
			var scrollDir = math.sign(delta); // +1 or -1 (or 0)
			if (scrollDir == 0f) return;

			float units;
			if (HI.IsShiftAndCtrlHeld(kb))
			{
			    units = scrollDir > 0
			        ? setting.ScrollWheelVerticalPositiveIncrement
			        : setting.ScrollWheelVerticalNegativeIncrement;
			}
			else if (HI.IsOnlyCtrlHeld(kb))
			{
			    units = scrollDir > 0
			        ? setting.ScrollWheelYPositiveIncrement
			        : setting.ScrollWheelYNegativeIncrement;
			}
			else if (HI.IsOnlyAltHeld(kb))
			{
			    units = scrollDir > 0
			        ? setting.ScrollWheelXPositiveIncrement
			        : setting.ScrollWheelXNegativeIncrement;
			}
			else
			{
			    return;
			}

			// Keep your existing scale convention (1 setting unit = 0.1 world units).
			var step = 0.1f * units;
			float3 scrollDelta;
			if (HI.IsShiftAndCtrlHeld(kb))
			{
				scrollDelta = new float3(0f, step, 0f);
			}
			else if (HI.IsOnlyCtrlHeld(kb) || HI.IsOnlyAltHeld(kb))
			{
				var tangent = math.normalizesafe(_cachedControlPoint - _cachedEndpoint);
				tangent.y = 0f;
				tangent = math.normalizesafe(tangent);
				var perp = new float3(-tangent.z, 0f, tangent.x);
				scrollDelta = HI.IsOnlyCtrlHeld(kb) ? tangent * step : perp * step;
			}
			else
			{
				return;
			}

			_freeFormScrollDelta += scrollDelta;
			ApplyFreeFormDrag();
		}

		private void DragNonFreeForm()
		{
			var ray = Tool.GetMouseRay();
			SegmentEnd.RawSegmentBezier.GetHitPosition(ray, out _, out var rawT, out _);

			// Compute distance along bezier; extrapolate negative when mouse crosses past t=0
			float dist;
			if (rawT < 0.01f)
			{
				// Project mouse onto the line through the node along the start tangent.
				// A negative projection means the mouse is on the "push past" side.
				var nodePos    = (float3)SegmentEnd.RawSegmentBezier.Position(0f);
				var startTan   = math.normalizesafe((float3)SegmentEnd.RawSegmentBezier.Tangent(0f));
				startTan.y     = 0f;
				startTan       = math.normalizesafe(startTan);
				var mousePos   = GetRayPosition(nodePos.y);
				var projected  = math.dot(mousePos - nodePos, startTan);
				dist = projected < 0f ? projected : SegmentEnd.RawSegmentBezier.Distance(0f, rawT);
			}
			else
			{
				dist = SegmentEnd.RawSegmentBezier.Distance(0f, rawT);
			}

			var snappedDist = MathUtils.Snap(dist, RoundTo);

			var maxAllowed = Manager.GetMaxAllowedOffset(SegmentEnd);
			snappedDist = Mathf.Clamp(snappedDist, SegmentEnd.MinOffset, maxAllowed);

			Bezier4x3 writeBezier;
			if (snappedDist <= SegmentEnd.MinOffset && SegmentEnd.MinOffset > 0f)
			{
				// MinOffset is where the game's own corners already sit on the uncut curve, so the
				// minimum means "original". Cutting the curve there would stack the game's corner
				// clearance on top of the cut and the end could never get back to where it started.
				snappedDist = SegmentEnd.MinOffset;
				writeBezier = GetOriginalCurve();
			}
			else if (snappedDist >= 0f)
			{
				var snappedT   = SegmentEnd.RawSegmentBezier.Travel(snappedDist);
				var subBezier  = SegmentEnd.RawSegmentBezier.Cut(snappedT, 1f);

				{
					var c    = subBezier.Curve;
					var bcy  = math.lerp(c.a.y, c.d.y, new float2(1f / 3f, 2f / 3f));
					c.b.y    = bcy.x;
					c.c.y    = bcy.y;
					subBezier = new BezierTrajectory(c);
				}

				writeBezier = SegmentEnd.IsStartNode
					? subBezier.Curve
					: MathUtils.Invert(subBezier.Curve);
			}
			else
			{
				// Extrapolate the bezier past t=0 — push the endpoint through the node.
				var curve      = SegmentEnd.RawSegmentBezier.Curve;
				var startTan   = math.normalizesafe(curve.b - curve.a);
				var armLen     = math.length(curve.b - curve.a);
				var newA       = curve.a + startTan * snappedDist; // snappedDist < 0
				var newB       = newA + startTan * armLen;

				curve.a = newA;
				curve.b = newB;

				writeBezier = SegmentEnd.IsStartNode ? curve : MathUtils.Invert(curve);
			}

			SegmentEnd.OffsetValue = snappedDist;
			SegmentEnd.SetRotate(CachedRotate, true);

			ApplyBezierModification(SegmentEnd, writeBezier);
		}

		/// <summary>
		/// The edge curve as it was before this node was edited, in edge direction.
		/// The far end is kept as it is now, in case the node at the other end has moved it since.
		/// </summary>
		private Bezier4x3 GetOriginalCurve()
		{
			var raw = SegmentEnd.RawSegmentBezier.Curve;
			var fallback = SegmentEnd.IsStartNode ? raw : MathUtils.Invert(raw);
			if (!Manager.HasOriginalEcs(SegmentEnd.NodeEntity)) return fallback;

			foreach (var edge in Manager.GetOriginalEcs(SegmentEnd.NodeEntity).Edges)
			{
				if (edge.EdgeEntity != SegmentEnd.SegmentEntity) continue;

				var original = edge.Curve.m_Bezier;
				var current = Manager.GetSegmentCurve(SegmentEnd.SegmentEntity);
				if (SegmentEnd.IsStartNode && math.distancesq(original.d, current.d) > 0.0001f)
				{
					original.c = current.c;
					original.d = current.d;
				}
				else if (!SegmentEnd.IsStartNode && math.distancesq(original.a, current.a) > 0.0001f)
				{
					original.a = current.a;
					original.b = current.b;
				}
				return original;
			}
			return fallback;
		}

		private void DragFreeForm()
		{
			float3 delta;
			if (HI.IsShiftAndCtrlHeld(kb))
			{
				var cam = Camera.main;
				if (cam != null)
				{
					var mousePos = InputManager.instance.mousePosition;
					var mouseRay = cam.ScreenPointToRay(new Vector3(mousePos.x, mousePos.y, 0f));
					var plane = new Plane(cam.transform.forward, _cachedDragOrigin);
					if (plane.Raycast(mouseRay, out var rayT))
					{
						var intersectPos = mouseRay.GetPoint(rayT);
						_cachedDeltaHeight = intersectPos.y - _cachedDragOrigin.y;
					}
				}
				delta = new float3(0f, _cachedDeltaHeight, 0f);
			}
			else
			{
				var rayPos = GetRayPosition(_cachedDragOrigin.y);
				delta = rayPos - _cachedDragOrigin;
				delta.y = 0f;
			}

			if (HI.IsOnlyCtrlHeld(kb) || HI.IsOnlyAltHeld(kb))
			{
				var tangent = math.normalizesafe(
					_cachedControlPoint - _cachedEndpoint);
				tangent.y = 0f;
				tangent = math.normalizesafe(tangent);
				var perp = new float3(-tangent.z, 0f, tangent.x);

				if (HI.IsOnlyCtrlHeld(kb))
					delta = tangent * math.dot(delta, tangent);
				else
					delta = perp * math.dot(delta, perp);
			}

			_freeFormMouseDelta = delta;
			ApplyFreeFormDrag();
		}
		
		

		public override void OnPrimaryMouseClicked() => ReturnToEdit();
		
		public override void OnMouseUp() => ReturnToEdit();
		
		
		private void ReturnToEdit()
		{
			Tool.SetMode(ToolModeType.Edit);
		}

		public override void OnSecondaryMouseClicked()
		{
			Tool.PlayCancelSound();
			Tool.SetDefaultMode();
		}

		public override IReadOnlyList<ITooltipEntry> GetHintTooltips(ProxyAction leftMouse, ProxyAction rightMouse)
		{
			return CurrentDragMode switch
			{
				DragMode.NoneFreeForm => new ITooltipEntry[]
				{
					new HintTooltipEntry("NodeController.HintTooltip.Drag.Move",       leftMouse),
					TooltipEntry.FromLocale("NodeController.HintTooltip.Drag.MoveShiftSnap"),
					new HintTooltipEntry("NodeController.HintTooltip.Common.Cancel",   rightMouse),
				},
				DragMode.FreeFormWithScroll => new ITooltipEntry[]
				{
					new HintTooltipEntry("NodeController.NodeController.Mod/VerticalMovementAction", Tool.ShiftCtrlScrollAction),
					new HintTooltipEntry("NodeController.NodeController.Mod/YAxisAction", Tool.CtrlScrollAction),
					new HintTooltipEntry("NodeController.NodeController.Mod/XAxisAction", Tool.AltScrollAction),
					new HintTooltipEntry("NodeController.HintTooltip.Drag.MoveFreeForm",     leftMouse),
					new HintTooltipEntry("NodeController.HintTooltip.Common.Cancel",         rightMouse),
				},
				DragMode.FreeForm => new ITooltipEntry[]
				{
					TooltipEntry.FromLocale("NodeController.HintTooltip.DragEnd.ShiftVertical"),
					TooltipEntry.FromLocale("NodeController.HintTooltip.DragEnd.CtrlLock"),
					TooltipEntry.FromLocale("NodeController.HintTooltip.DragEnd.AltLock"),
					new HintTooltipEntry("NodeController.HintTooltip.Drag.MoveFreeForm", leftMouse),
					new HintTooltipEntry("NodeController.HintTooltip.Common.Cancel",     rightMouse),
				},
				_ => Array.Empty<ITooltipEntry>(),
			};
		}
		

		
		
		
		
		public override bool GetExtraInfo(
			out string text, out Color color, out float size,
			out float3 position, out float3 direction)
		{
			if (SegmentEnd == null)
			{
				text = null;
				color = default;
				size = 0f;
				position = default;
				direction = default;
				return false;
			}

			position = SegmentEnd.Position + 5
				+ SegmentEnd.Direction * SegmentEndData.CircleRadius;
			direction = SegmentEnd.Direction;
			size = 2f;

			if (SegmentEnd.Mode != Mode.FreeForm)
			{
				text = SegmentEnd.OffsetValue.ToString("0.0");
				color = SegmentEnd.IsStartBorderOffset || SegmentEnd.IsEndBorderOffset
					? (Color)Colors.Red
					: (Color)Colors.Yellow;
				return true;
			}
			else if (HI.IsShiftAndCtrlHeld(kb))
			{
				var deltaY = SegmentEnd.Endpoint.y
					- SegmentEnd.OriginalEndpoint.y;
				var ySign = deltaY < 0 ? "-" : deltaY > 0 ? "+" : "";
				text = $"{ySign}{math.abs(deltaY):0.0}";
				color = (Color)Colors.Yellow;
				return true;
			}
			else
			{
				var d = SegmentEnd.Endpoint
					- SegmentEnd.OriginalEndpoint;
				var tangent = math.normalizesafe(
					SegmentEnd.OriginalControlPoint
					- SegmentEnd.OriginalEndpoint);
				tangent.y = 0f;
				tangent = math.normalizesafe(tangent);
				var perp = new float3(-tangent.z, 0f, tangent.x);
				var across = math.dot(
					new float3(d.x, 0f, d.z), perp);
				var along = math.dot(
					new float3(d.x, 0f, d.z), tangent);
				var xSign = across < 0 ? "-"
					: across > 0 ? "+" : "";
				var zSign = along < 0 ? "-"
					: along > 0 ? "+" : "";
				text = $"X: {xSign}{math.abs(across):0.0}\n"
					+ $"Y: {zSign}{math.abs(along):0.0}";
				color = (Color)Colors.Yellow;
				return true;
			}
		}

		public override void RenderOverlay(NcOverlayRenderSystem renderer)
		{
			if (SegmentEnd == null) return;

			SegmentEnd.UpdateOverlayPositions(EntityManager);

			var overlayColor = (Color)Colors.GetOverlayColor(SegmentEnd.Index);
			var yellowColor = (Color)Colors.Yellow;
			var allow = new OverlayData { Color = (Color)Colors.White };
			var forbidden = new OverlayData { Color = (Color)Colors.Red };
			var defaultData = new OverlayData { Color = overlayColor };

			if (SegmentEnd.Mode != Mode.FreeForm)
			{
				// Same order as the CS1 Node Controller: side guides, centre path, then the segment end.
				SegmentEnd.RenderGuides(renderer, allow, forbidden, new OverlayData());

				renderer.DrawCurve((Color)Colors.White, SegmentEnd.SegmentBezier.Curve,
					SegmentEndData.CenterRadius * 2f + 1f, new float2(0f, 0f));

				SegmentEnd.Render(renderer, defaultData, defaultData,
					new OverlayData { Color = yellowColor });
			}
			else
			{
				SegmentEnd.Render(renderer, defaultData, defaultData,
					new OverlayData { Color = yellowColor });
			}
		}

		private void ApplyFreeFormDrag()
		{
			var delta = SnapDelta(_freeFormMouseDelta + _freeFormScrollDelta, 0.1f);

			var newEndpoint = _cachedEndpoint + delta;
			var newControlPoint = _cachedControlPoint + delta;

			SegmentEnd.Endpoint = newEndpoint;
			SegmentEnd.ControlPoint = newControlPoint;

			Tool.WriteCurveAndMark(SegmentEnd);
		}
	}
	
	
}
