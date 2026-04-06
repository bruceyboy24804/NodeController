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
			var ray = Tool.GetMouseRay();
			SegmentEnd.RawSegmentBezier.GetHitPosition(ray, out _, out var rawT, out _);

			// Snap offset distance.
			var dist = SegmentEnd.RawSegmentBezier.Distance(0f, rawT);
			var snappedDist = MathUtils.Snap(dist, RoundTo);

			// Enforce guardrail against the opposing end's live offset.
			var maxAllowed = Manager.GetMaxAllowedOffset(SegmentEnd);
			snappedDist = Mathf.Min(snappedDist, maxAllowed);

			var snappedT = SegmentEnd.RawSegmentBezier.Travel(snappedDist);

			// De Casteljau subdivision: cut the raw bezier from T=snappedT to T=1.
			// The resulting sub-bezier has all four control points consistent with
			// the original road arc — no S-curves regardless of slope, twist, etc.
			// This is mathematically correct: a cut bezier IS the original arc
			// between those two parameter values, not a deformed approximation.
			var subBezier = SegmentEnd.RawSegmentBezier.Cut(snappedT, 1f);

			// Linearize elevation on the sub-arc to match game conventions
			// (NetToolSystem does this after every FitCurve/StraightCurve).
			// The inner control points keep the exact XZ shape from De Casteljau
			// but get Y linearized between the two endpoints so sloped roads
			// don't accumulate elevation kinks at the dragged end.
			{
				var c = subBezier.Curve;
				var bcy = math.lerp(c.a.y, c.d.y, new float2(1f / 3f, 2f / 3f));
				c.b.y = bcy.x;
				c.c.y = bcy.y;
				subBezier = new BezierTrajectory(c);
			}

			// For a start node, bezier goes a→d (node side = a/b).
			// For an end node, RawSegmentBezier is inverted so Cut gives us the
			// end-node slice; we re-invert it to get the canonical d/c orientation.
			Bezier4x3 writeBezier;
			if (SegmentEnd.IsStartNode)
			{
				writeBezier = subBezier.Curve;
			}
			else
			{
				writeBezier = MathUtils.Invert(subBezier.Curve);
			}

			// Update domain object so offset label / UI stays accurate.
			SegmentEnd.OffsetValue = snappedDist;
			SegmentEnd.SetRotate(CachedRotate, true);

			// Record new endpoint/control for pipeline use (e.g. WriteCurveAndMark on release).
			SegmentEnd.Endpoint    = SegmentEnd.IsStartNode ? writeBezier.a : writeBezier.d;
			SegmentEnd.ControlPoint = SegmentEnd.IsStartNode ? writeBezier.b : writeBezier.c;

			// Write all four points so the rendered bezier is the clean sub-arc,
			// then mark updated so the game's geometry pipeline fires each frame.
			Tool.WriteCurveAll(SegmentEnd, writeBezier);
			Tool.MarkEdgeAndNodeUpdated(SegmentEnd.NodeEntity);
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


	}
}
