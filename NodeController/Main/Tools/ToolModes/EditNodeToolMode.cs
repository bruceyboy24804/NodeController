using Game.Input;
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
	/// Edit mode: the main hub when a node is selected.
	/// Detects hover over segment end centers, circles, and corners.
	/// Mouse down transitions to drag/rotate sub-modes.
	/// Ported from CS1 EditNodeToolMode.
	/// </summary>
	public class EditNodeToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Edit;

		public SegmentEndData HoverSegmentCenter { get; private set; }
		public SegmentEndData HoverSegmentCircle { get; private set; }
		public SegmentEndData HoverCornerCenter { get; private set; }
		public SegmentEndData HoverCornerCircle { get; private set; }
		public SideType HoverCorner { get; private set; }

		private bool IsHoverSegmentCenter => HoverSegmentCenter != null;
		private bool IsHoverSegmentCircle => HoverSegmentCircle != null;
		private bool IsHoverCornerCenter => HoverCornerCenter != null;
		private bool IsHoverCornerCircle => HoverCornerCircle != null;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			ClearHover();
		}

		private void ClearHover()
		{
			HoverSegmentCenter = null;
			HoverSegmentCircle = null;
			HoverCornerCenter = null;
			HoverCornerCircle = null;
		}

		public override void OnToolUpdate()
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null)
				return;

			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null)
				return;

			// Ray-based hover detection (NetworkTools pattern):
			// Test all handles, pick the closest hit by ray parameter t.
			SegmentEndData bestSegEnd = null;
			HoverType bestType = HoverType.None;
			SideType bestSide = SideType.Left;
			float bestT = float.MaxValue;

			foreach (var segEnd in segEnds)
			{
				segEnd.UpdateOverlayPositions(EntityManager);
				if (!segEnd.HasOverlayData) continue;

				// Segment end center (drag offset) — ray-sphere
				if (segEnd.IsOffsetChangeable
					&& Tool.RaySphereTest(segEnd.Position,
						SegmentEndData.CenterRadius, out var t)
					&& t < bestT)
				{
					bestT = t;
					bestSegEnd = segEnd;
					bestType = HoverType.SegmentCenter;
				}

				// Segment end circle (rotate) — ray-ring
				if (!segEnd.IsNarrow
					&& segEnd.IsRotateChangeable
					&& Tool.RayRingTest(segEnd.Position,
						SegmentEndData.CircleRadius, 1f, out t)
					&& t < bestT)
				{
					bestT = t;
					bestSegEnd = segEnd;
					bestType = HoverType.SegmentCircle;
				}

				// Left corner center — ray-sphere
				if (segEnd.IsOffsetChangeable
					&& Tool.RaySphereTest(segEnd.LeftCornerPos,
						SegmentEndData.CornerCenterRadius, out t)
					&& t < bestT)
				{
					bestT = t;
					bestSegEnd = segEnd;
					bestType = HoverType.CornerCenter;
					bestSide = SideType.Left;
				}

				// Right corner center — ray-sphere
				if (segEnd.IsOffsetChangeable
					&& Tool.RaySphereTest(segEnd.RightCornerPos,
						SegmentEndData.CornerCenterRadius, out t)
					&& t < bestT)
				{
					bestT = t;
					bestSegEnd = segEnd;
					bestType = HoverType.CornerCenter;
					bestSide = SideType.Right;
				}

				// Left corner circle (rotate, FreeForm only) — ray-ring
				if (segEnd.Mode == Mode.FreeForm
					&& segEnd.IsRotateChangeable
					&& Tool.RayRingTest(segEnd.LeftCornerPos,
						SegmentEndData.CornerCircleRadius, 1f, out t)
					&& t < bestT)
				{
					bestT = t;
					bestSegEnd = segEnd;
					bestType = HoverType.CornerCircle;
					bestSide = SideType.Left;
				}

				// Right corner circle (rotate, FreeForm only) — ray-ring
				if (segEnd.Mode == Mode.FreeForm
					&& segEnd.IsRotateChangeable
					&& Tool.RayRingTest(segEnd.RightCornerPos,
						SegmentEndData.CornerCircleRadius, 1f, out t)
					&& t < bestT)
				{
					bestT = t;
					bestSegEnd = segEnd;
					bestType = HoverType.CornerCircle;
					bestSide = SideType.Right;
				}
			}

			// Apply best hit
			HoverSegmentCenter = bestType == HoverType.SegmentCenter ? bestSegEnd : null;
			HoverSegmentCircle = bestType == HoverType.SegmentCircle ? bestSegEnd : null;
			HoverCornerCenter = bestType == HoverType.CornerCenter ? bestSegEnd : null;
			HoverCornerCircle = bestType == HoverType.CornerCircle ? bestSegEnd : null;
			if (bestType == HoverType.CornerCenter || bestType == HoverType.CornerCircle)
				HoverCorner = bestSide;
		}

		private enum HoverType { None, SegmentCenter, SegmentCircle, CornerCenter, CornerCircle }

		public override string GetToolInfo()
		{
			if (IsHoverSegmentCenter)
				return LocaleHelper.GetTooltip("EditDragMoveSegEnd");
			if (IsHoverSegmentCircle)
				return LocaleHelper.GetTooltip("EditDragRotateSegEnd");
			if (IsHoverCornerCenter)
				return LocaleHelper.GetTooltip("EditDragMoveCorner");
			if (IsHoverCornerCircle)
				return LocaleHelper.GetTooltip("EditDragRotateCorner");

			return null;
		}

		public override string[] GetModifierHints()
		{
			if (IsHoverSegmentCenter || IsHoverSegmentCircle
				|| IsHoverCornerCenter || IsHoverCornerCircle)
				return null;

			return new[]
			{
				LocaleHelper.GetTooltip("EditShiftAlign"),
				LocaleHelper.GetTooltip("EditAltMainRoad"),
			};
		}

		public override void OnMouseDown()
		{
			// Shift is reserved for Align mode (entered on mouseUp/applyClick)
			if (ShiftHeld) return;

			if (IsHoverSegmentCenter)
				Tool.SetMode(ToolModeType.DragEnd);
			else if (IsHoverSegmentCircle)
				Tool.SetMode(ToolModeType.RotateEnd);
			else if (IsHoverCornerCenter)
				Tool.SetMode(ToolModeType.DragCorner);
			else if (IsHoverCornerCircle)
				Tool.SetMode(ToolModeType.RotateCorner);
		}

		public override void OnSecondaryMouseClicked()
		{
			Tool.PlayCancelSound();
			Tool.DeselectNode();
			Tool.SetMode(ToolModeType.Select);
		}

		public override void RenderOverlay(NCOverlayRenderSystem renderer)
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null) return;

			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			for (int i = 0; i < segEnds.Count; i++)
			{
				var segEnd = segEnds[i];
				segEnd.UpdateOverlayPositions(EntityManager);
				if (!segEnd.HasOverlayData) continue;

				var segColor = (Color)Colors.GetOverlayColor(i);

				// Contour — green outline via SegmentEndData.RenderContour
				var contourData = new OverlayData
				{
					Color = (Color)Colors.Green,
					Width = 0.3f
				};

				// Rotation ring — yellow (or hover)
				var isHoverRing = segEnd == HoverSegmentCircle;
				var circleData = new OverlayData
				{
					Color = isHoverRing ? (Color)Colors.Hover : (Color)Colors.Yellow
				};

				// Center — segment color (or hover)
				var isHoverCenter = segEnd == HoverSegmentCenter;
				var centerData = new OverlayData
				{
					Color = isHoverCenter ? (Color)Colors.Hover : segColor
				};

				segEnd.Render(renderer, contourData, circleData, centerData);

				// Corner handles — filled circles at EdgeGeometry positions
				var leftCornerColor = segEnd == HoverCornerCenter
					&& HoverCorner == SideType.Left
					? (Color)Colors.Hover : (Color)Colors.Yellow;
				renderer.DrawCircle(leftCornerColor, leftCornerColor, 0f, 0,
					new float2(0f, 1f), segEnd.LeftCornerPos,
					SegmentEndData.CornerCenterRadius * 2f);

				var rightCornerColor = segEnd == HoverCornerCenter
					&& HoverCorner == SideType.Right
					? (Color)Colors.Hover : (Color)Colors.Yellow;
				renderer.DrawCircle(rightCornerColor, rightCornerColor, 0f, 0,
					new float2(0f, 1f), segEnd.RightCornerPos,
					SegmentEndData.CornerCenterRadius * 2f);

				// Corner rotation rings (FreeForm only)
				if (segEnd.Mode == Mode.FreeForm)
				{
					var leftRingColor = segEnd == HoverCornerCircle
						&& HoverCorner == SideType.Left
						? (Color)Colors.Hover : (Color)Colors.Yellow;
					var transparent = new Color(0f, 0f, 0f, 0f);
					renderer.DrawCircle(leftRingColor, transparent,
						SegmentEndData.CornerCircleRadius * 0.3f, 0,
						new float2(0f, 1f), segEnd.LeftCornerPos,
						SegmentEndData.CornerCircleRadius * 2f);

					var rightRingColor = segEnd == HoverCornerCircle
						&& HoverCorner == SideType.Right
						? (Color)Colors.Hover : (Color)Colors.Yellow;
					renderer.DrawCircle(rightRingColor, transparent,
						SegmentEndData.CornerCircleRadius * 0.3f, 0,
						new float2(0f, 1f), segEnd.RightCornerPos,
						SegmentEndData.CornerCircleRadius * 2f);
				}
			}
		}
	}
}
