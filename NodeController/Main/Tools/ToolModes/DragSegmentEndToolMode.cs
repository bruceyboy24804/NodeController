namespace NodeController.Main.Tools.ToolModes {
	using Game.Input;
	using Game.Net;
	using Game.Rendering;
	using Colossal.Mathematics;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine;
	using NodeController.Domain.Common;
	using NodeController.Extensions;
	using NodeController.Main.Rendering;
	using Mode = NodeController.Domain.Common.Mode;

	public class DragSegmentEndToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.DragEnd;
		public override bool ShowPanel => true;

		public SegmentEndData SegmentEnd { get; private set; }

		private float CachedRotate { get; set; }

		private float3 cachedEndpoint;
		private float3 cachedControlPoint;
		private float3 cachedDragOrigin;
		private float cachedDeltaHeight;
		private int wasModifierState;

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
			if (snappedDist >= 0f)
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

			SegmentEnd.Endpoint     = SegmentEnd.IsStartNode ? writeBezier.a : writeBezier.d;
			SegmentEnd.ControlPoint = SegmentEnd.IsStartNode ? writeBezier.b : writeBezier.c;

			Tool.WriteCurveAll(SegmentEnd, writeBezier);
			Tool.MarkEdgeAndNodeUpdated(SegmentEnd.NodeEntity);

			// Keep domain model in sync so visuals (contour) update during drag.
			//Manager.RecalculateNode(SegmentEnd.NodeEntity);
		}

		private void DragFreeForm()
		{
			float3 delta;
			if (OnlyShiftHeld)
			{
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
				var rayPos = GetRayPosition(cachedDragOrigin.y);
				delta = rayPos - cachedDragOrigin;
				delta.y = 0f;
			}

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

			delta = SnapDelta(delta, 0.1f);

			var newEndpoint = cachedEndpoint + delta;
			var newControlPoint = cachedControlPoint + delta;

			SegmentEnd.Endpoint = newEndpoint;
			SegmentEnd.ControlPoint = newControlPoint;

			Tool.WriteCurveAndMark(SegmentEnd);
		}

		public override void OnPrimaryMouseClicked() => ReturnToEdit();
		public override void OnMouseUp() => ReturnToEdit();

		private void ReturnToEdit()
		{
			Tool.SetMode(ToolModeType.Edit);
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
				var outlineColor = (Color)Colors.White;
				var fillColor = new Color(1f, 1f, 1f, 0.15f);
				var width = SegmentEndData.CenterRadius * 2f + 1f;
				renderer.DrawCurve(outlineColor, fillColor, 0.15f, 0,
					SegmentEnd.SegmentBezier.Curve, width, new float2(1f, 1f));

				// Draw circles at the four bezier control points
				var curve = SegmentEnd.SegmentBezier.Curve;
				var dotDiameter = 1.5f;
				var dotColor    = (Color)Colors.White;
				renderer.DrawCircle(dotColor, curve.a, dotDiameter);
				renderer.DrawCircle(dotColor, curve.b, dotDiameter);
				renderer.DrawCircle(dotColor, curve.c, dotDiameter);
				renderer.DrawCircle(dotColor, curve.d, dotDiameter);
				// Draw lines connecting endpoint → control point on each end
				renderer.DrawLine(dotColor, dotColor, 0f, 0,
					new Line3.Segment(curve.a, curve.b), 0.1f, new float2(1f, 1f));
				renderer.DrawLine(dotColor, dotColor, 0f, 0,
					new Line3.Segment(curve.d, curve.c), 0.1f, new float2(1f, 1f));

				SegmentEnd.Render(renderer, defaultData, defaultData,
					new OverlayData { Color = yellowColor });

				// Render guides after the contour so white/red lines appear on top.
				SegmentEnd.RenderGuides(renderer, allow, forbidden, allow);
			}
			else
			{
				SegmentEnd.Render(renderer, defaultData, defaultData,
					new OverlayData { Color = yellowColor });
			}
		}


	}
}
