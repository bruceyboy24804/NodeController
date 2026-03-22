using Colossal.Mathematics;
using Game.Input;
using Game.Net;
using Game.Rendering;
using NodeController.Domain.Common;
using Mode = NodeController.Domain.Common.Mode;
using NodeController.Extensions;
using NodeController.Main.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace NodeController.Main.Tools.ToolModes
{
	/// <summary>
	/// Drag the segment end along the segment direction.
	/// Ported from CS1 NodeController DragSegmentEndToolMode.
	/// - Non-FreeForm: sets Offset via ray-bezier intersection + SetRotate.
	/// - FreeForm: moves both corners' PosDelta with modifier keys.
	/// </summary>
	public class DragSegmentEndToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.DragEnd;
		public override bool ShowPanel => true;

		public SegmentEndData SegmentEnd { get; private set; }

		// Non-FreeForm state
		private float CachedRotate { get; set; }

		// FreeForm state
		private float3 cachedEndpoint;
		private float3 cachedControlPoint;
		private float3 cachedDragOrigin;
		private float cachedDeltaHeight;
		private int wasModifierState;

		// Snap: Shift=1, default=0.1
		private float RoundTo => OnlyShiftHeld ? 1f : 0.1f;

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
				cachedEndpoint = SegmentEnd.Endpoint;
				cachedControlPoint = SegmentEnd.ControlPoint;
				cachedDragOrigin = SegmentEnd.Endpoint;
				cachedDeltaHeight = 0f;
				wasModifierState = 0;
			}
		}

		public override void OnToolUpdate()
		{
			if (SegmentEnd == null) return;

			if (SegmentEnd.Mode == Mode.FreeForm)
			{
				var isPressed = GetModifierState();
				if (isPressed != wasModifierState)
					Reset(this);
				wasModifierState = isPressed;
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

		private void DragNonFreeForm()
		{
			// NetworkTools approach: directly modify bezier endpoint + control point.
			// Skip the full side-calculation pipeline for responsive drag.
			var ray = Tool.GetMouseRay();
			SegmentEnd.RawSegmentBezier.GetHitPosition(ray, out _, out var rawT, out _);

			// Snap offset distance, then convert back to T for position
			var dist = SegmentEnd.RawSegmentBezier.Distance(0f, rawT);
			var snappedDist = MathUtils.Snap(dist, RoundTo);
			var t = SegmentEnd.RawSegmentBezier.Travel(snappedDist);

			// Compute new endpoint + control point directly from bezier
			var newEndpoint = (float3)SegmentEnd.RawSegmentBezier.Position(t);
			var tangent = math.normalizesafe(
				(float3)SegmentEnd.RawSegmentBezier.Tangent(t));
			var armLength = math.length(
				SegmentEnd.OriginalControlPoint - SegmentEnd.OriginalEndpoint);
			var newControlPoint = newEndpoint + tangent * armLength;

			// Persist offset for UI display + future pipeline use
			SegmentEnd.OffsetValue = snappedDist;
			SegmentEnd.SetRotate(CachedRotate, true);

			// Write directly to domain object
			SegmentEnd.Endpoint = newEndpoint;
			SegmentEnd.ControlPoint = newControlPoint;

			// Write to ECS + trigger game geometry recalc
			Tool.WriteCurveAndMark(SegmentEnd);
			Tool.MarkEdgeAndNodeUpdated(Tool.SelectedNode);
		}

		private void DragFreeForm()
		{
			// NT pattern: translate endpoint + control point directly.
			float3 delta;
			if (OnlyShiftHeld)
			{
				// Vertical: intersect camera-facing plane at cached origin
				var cam = Camera.main;
				if (cam != null)
				{
					var mouseRay = cam.ScreenPointToRay(
						Game.Input.InputManager.instance.mousePosition);
					var plane = new Plane(
						cam.transform.forward, (Vector3)cachedDragOrigin);
					if (plane.Raycast(mouseRay, out var rayT))
					{
						var intersectPos = mouseRay.GetPoint(rayT);
						cachedDeltaHeight =
							intersectPos.y - cachedDragOrigin.y;
					}
				}
				delta = new float3(0f, cachedDeltaHeight, 0f);
			}
			else
			{
				// XZ plane at cached height
				var rayPos = GetRayPosition(cachedDragOrigin.y);
				delta = rayPos - cachedDragOrigin;
				delta.y = 0f;
			}

			// Axis locking in segment-local space
			if (OnlyCtrlHeld || OnlyAltHeld)
			{
				var tangent = math.normalizesafe(
					cachedControlPoint - cachedEndpoint);
				tangent.y = 0f;
				tangent = math.normalizesafe(tangent);
				var perp = new float3(-tangent.z, 0f, tangent.x);

				if (OnlyCtrlHeld)
					delta = perp * math.dot(delta, perp);
				else
					delta = tangent * math.dot(delta, tangent);
			}

			// Snap delta to 0.1m grid
			delta = SnapDelta(delta, 0.1f);

			// Translate both endpoint and control point
			var newEndpoint = cachedEndpoint + delta;
			var newControlPoint = cachedControlPoint + delta;

			SegmentEnd.Endpoint = newEndpoint;
			SegmentEnd.ControlPoint = newControlPoint;

			Tool.WriteCurveAndMark(SegmentEnd);
			Tool.MarkEdgeAndNodeUpdated(Tool.SelectedNode);
		}

		public override void OnPrimaryMouseClicked() => Tool.SetMode(ToolModeType.Edit);
		public override void OnMouseUp() => Tool.SetMode(ToolModeType.Edit);

		private static float3 SnapDelta(float3 delta, float step)
		{
			return new float3(
				math.round(delta.x / step) * step,
				math.round(delta.y / step) * step,
				math.round(delta.z / step) * step);
		}

		public override string GetToolInfo()
		{
			if (SegmentEnd == null) return null;

			if (SegmentEnd.Mode != Mode.FreeForm)
				return LocaleHelper.GetTooltip("DragSegEndMove");

			return LocaleHelper.GetTooltip("DragSegEndMoveFreeForm");
		}

		public override string[] GetModifierHints()
		{
			if (SegmentEnd == null) return null;

			if (SegmentEnd.Mode != Mode.FreeForm)
				return new[] { LocaleHelper.GetTooltip("DragSegEndShift1m") };

			return new[]
			{
				LocaleHelper.GetTooltip("HoldShiftVertical"),
				LocaleHelper.GetTooltip("HoldCtrlLockZ"),
				LocaleHelper.GetTooltip("HoldAltLockX"),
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

			position = SegmentEnd.Position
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
			else if (OnlyShiftHeld)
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

		public override void RenderOverlay(NCOverlayRenderSystem renderer)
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
				var originalMarker = new OverlayData { Color = (Color)Colors.Purple };
				SegmentEnd.RenderGuides(renderer, allow, forbidden, originalMarker);

				// Center bezier: solid white outline, semi-transparent white fill
				var outlineColor = (Color)Colors.White;
				var fillColor = new Color(1f, 1f, 1f, 0.15f);
				var width = SegmentEndData.CenterRadius * 2f + 1f;
				renderer.DrawCurve(outlineColor, fillColor, 0.15f, 0,
					SegmentEnd.SegmentBezier.Curve, width, new float2(1f, 1f));

				SegmentEnd.Render(renderer, defaultData, defaultData,
					new OverlayData { Color = yellowColor });
			}
			else
			{
				SegmentEnd.Render(renderer, defaultData, defaultData,
					new OverlayData { Color = yellowColor });
			}
		}

		private bool OnlyShiftHeld => ShiftHeld && !CtrlHeld && !AltHeld;
		private bool OnlyCtrlHeld => CtrlHeld && !ShiftHeld && !AltHeld;
		private bool OnlyAltHeld => AltHeld && !ShiftHeld && !CtrlHeld;

		private int GetModifierState()
		{
			int state = 0;
			if (AltHeld) state += 1;
			if (CtrlHeld) state += 2;
			if (ShiftHeld) state += 4;
			return state;
		}
	}
}
