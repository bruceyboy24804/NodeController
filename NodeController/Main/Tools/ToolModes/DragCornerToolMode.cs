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
	/// Drag a corner of a segment end in FreeForm mode.
	/// NT pattern: translates endpoint + control point directly,
	/// using the corner position as drag origin for natural UX.
	/// </summary>
	public class DragCornerToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.DragCorner;

		public SegmentEndData SegmentEnd { get; private set; }
		public SideType Corner { get; private set; }

		// Cached bezier state at drag start
		private float3 cachedEndpoint;
		private float3 cachedControlPoint;
		private float3 cachedDragOrigin;
		private float cachedDeltaHeight;
		private int wasModifierState;

		private bool OnlyShiftHeld => ShiftHeld && !CtrlHeld && !AltHeld;
		private bool OnlyCtrlHeld => CtrlHeld && !ShiftHeld && !AltHeld;
		private bool OnlyAltHeld => AltHeld && !ShiftHeld && !CtrlHeld;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			if (prevMode is EditNodeToolMode editMode)
			{
				SegmentEnd = editMode.HoverCornerCenter;
				Corner = editMode.HoverCorner;
			}
			else if (prevMode is DragCornerToolMode dragMode)
			{
				SegmentEnd = dragMode.SegmentEnd;
				Corner = dragMode.Corner;
			}
			else
				SegmentEnd = null;

			if (SegmentEnd == null) return;

			if (SegmentEnd.Mode != Mode.FreeForm)
			{
				SegmentEnd = null;
				return;
			}

			var segEntity = SegmentEnd.SegmentEntity;
			if (!EntityManager.HasComponent<Curve>(segEntity)
				|| !EntityManager.HasComponent<EdgeGeometry>(segEntity))
			{
				SegmentEnd = null;
				return;
			}

			SegmentEnd.UpdateOverlayPositions(EntityManager);

			cachedEndpoint = SegmentEnd.Endpoint;
			cachedControlPoint = SegmentEnd.ControlPoint;
			cachedDragOrigin = Corner == SideType.Left
				? SegmentEnd.LeftCornerPos
				: SegmentEnd.RightCornerPos;
			cachedDeltaHeight = 0f;
			wasModifierState = 0;

			Tool.PlayDragStartSound();
		}

		public override void OnToolUpdate()
		{
			if (SegmentEnd == null) return;

			var isPressed = 0;
			if (AltHeld) isPressed += 1;
			if (CtrlHeld) isPressed += 2;
			if (ShiftHeld) isPressed += 4;

			if (isPressed != wasModifierState)
				Reset(this);
			wasModifierState = isPressed;
		}

		public override void OnMouseDrag(float3 mouseWorldPos)
		{
			if (SegmentEnd == null) return;

			// NT pattern: translate endpoint + control point directly.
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

			var newEndpoint = cachedEndpoint + delta;
			var newControlPoint = cachedControlPoint + delta;

			SegmentEnd.Endpoint = newEndpoint;
			SegmentEnd.ControlPoint = newControlPoint;

			Tool.WriteCurveAndMark(SegmentEnd);
			Tool.MarkEdgeAndNodeUpdated(Tool.SelectedNode);
		}

		public override void OnPrimaryMouseClicked() => ReturnToEdit();
		public override void OnMouseUp() => ReturnToEdit();

		private void ReturnToEdit()
		{
			Tool.MarkEdgeAndNodeUpdated(Tool.SelectedNode);
			Tool.SetMode(ToolModeType.Edit);
		}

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
			return LocaleHelper.GetTooltip("DragCornerMove");
		}

		public override string[] GetModifierHints()
		{
			if (SegmentEnd == null) return null;
			return new[]
			{
				LocaleHelper.GetTooltip("HoldShiftVertical"),
				LocaleHelper.GetTooltip("HoldCtrlLockZ"),
				LocaleHelper.GetTooltip("HoldAltLockX"),
			};
		}

		public override void RenderOverlay(
			NCOverlayRenderSystem renderer)
		{
			if (SegmentEnd == null) return;

			var segEntity = SegmentEnd.SegmentEntity;
			if (!EntityManager.HasComponent<EdgeGeometry>(segEntity))
				return;

			SegmentEnd.UpdateOverlayPositions(EntityManager);

			var segColor = (Color)Colors.GetOverlayColor(0);
			var yellowColor = (Color)Colors.Yellow;

			var contourData = new OverlayData
			{
				Color = segColor,
				Width = 0.3f
			};
			SegmentEnd.RenderContour(renderer, contourData);

			// Corner handle at EdgeGeometry position
			var cornerPos = Corner == SideType.Left
				? SegmentEnd.LeftCornerPos
				: SegmentEnd.RightCornerPos;
			renderer.DrawCircle(yellowColor, yellowColor, 0f, 0,
				new float2(0f, 1f), cornerPos,
				SegmentEndData.CornerCenterRadius * 2f);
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

			size = 2f;
			position = SegmentEnd.Position
				+ SegmentEnd.Direction * SegmentEndData.CircleRadius;
			direction = SegmentEnd.Direction;

			if (OnlyShiftHeld)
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
	}
}
