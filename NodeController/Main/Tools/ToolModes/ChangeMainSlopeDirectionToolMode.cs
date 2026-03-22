using Colossal.Mathematics;
using Game.Rendering;
using NodeController.Domain.Common;
using NodeController.Extensions;
using NodeController.Main.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace NodeController.Main.Tools.ToolModes
{
	/// <summary>
	/// Change main slope direction — two-click workflow (Traffic pattern):
	///   Phase 1: Hover any segment end, click to pick the first main end.
	///   Phase 2: Hover another segment end, click to pick the second.
	///            Right-click at any step cancels.
	/// Hit detection uses Curve bezier positions (reliable).
	/// Sound feedback on pick / confirm / cancel.
	/// </summary>
	public class ChangeMainSlopeDirectionToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.ChangeMain;
		public override bool ShowPanel => false;

		// Phase 1: first picked segment end (null = nothing picked yet)
		private SegmentEndData firstPick;

		// Current hover (updated each frame)
		private SegmentEndData hoverSegEnd;

		private bool HasFirstPick => firstPick != null;
		private bool HasHover => hoverSegEnd != null;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			firstPick = null;
			hoverSegEnd = null;
		}

		public override void OnToolUpdate()
		{
			if (Tool.SelectedNode == Entity.Null)
			{
				Tool.SetDefaultMode();
				return;
			}

			var segEnds = Manager.GetSegmentEnds(Tool.SelectedNode);
			if (segEnds == null || segEnds.Count < 2)
			{
				Tool.SetDefaultMode();
				return;
			}

			// Update overlay positions and find best hover
			SegmentEndData bestHit = null;
			float bestT = float.MaxValue;

			foreach (var segEnd in segEnds)
			{
				segEnd.UpdateOverlayPositions(EntityManager);
				if (!segEnd.HasOverlayData) continue;

				// Skip the already-picked end in Phase 2
				if (HasFirstPick && segEnd == firstPick)
					continue;

				if (Tool.RaySphereTest(segEnd.Position,
					SegmentEndData.CenterRadius + 0.5f, out var t)
					&& t < bestT)
				{
					bestT = t;
					bestHit = segEnd;
				}
			}

			// Hover sound feedback (NetToolSystem pattern)
			if (bestHit != null && bestHit != hoverSegEnd)
				Tool.PlayHoverSound();

			hoverSegEnd = bestHit;
		}

		public override void OnPrimaryMouseClicked()
		{
			if (!HasHover) return;

			if (!HasFirstPick)
			{
				// Phase 1 → pick first end
				firstPick = hoverSegEnd;
				Tool.PlaySelectSound();
			}
			else
			{
				// Phase 2 → pick second end, apply and exit
				var nodeData = Manager.GetOrCreateNodeData(Tool.SelectedNode);
				nodeData.SetMain(
					firstPick.SegmentEntity,
					hoverSegEnd.SegmentEntity);

				Manager.RecalculateNode(Tool.SelectedNode);
				Tool.SyncAllSegmentEndsToECS(Tool.SelectedNode);
				Tool.PlayDragStartSound();
				Tool.SetDefaultMode();
			}
		}

		public override void OnSecondaryMouseClicked()
		{
			if (HasFirstPick)
			{
				// Phase 2 → back to Phase 1
				firstPick = null;
				Tool.PlayCancelSound();
			}
			else
			{
				// Phase 1 → exit mode
				Tool.PlayCancelSound();
				Tool.SetDefaultMode();
			}
		}

		public override string GetToolInfo()
		{
			if (!HasFirstPick)
			{
				if (HasHover)
					return LocaleHelper.GetTooltip("MainDirPickFirst")
						+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
				return LocaleHelper.GetTooltip("MainDirHover")
					+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
			}
			if (HasHover)
				return LocaleHelper.GetTooltip("MainDirPickSecond")
					+ "\n" + LocaleHelper.GetTooltip("RightClickGoBack");
			return LocaleHelper.GetTooltip("MainDirHoverAnother")
				+ "\n" + LocaleHelper.GetTooltip("RightClickGoBack");
		}

		public override void RenderOverlay(NCOverlayRenderSystem renderer)
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null) return;

			var nodeData = Manager.GetOrCreateNodeData(selectedNode);
			var segEnds = nodeData.SegmentEndDatas;
			if (segEnds == null) return;

			// --- Color palette ---
			var transparent = new Color(0f, 0f, 0f, 0f);
			var mainYellow = new Color(1f, 0.73f, 0.2f, 0.5f);
			var previewGreen = new Color(0.4f, 1f, 0.6f, 0.65f);
			var pickedGreen = new Color(0.2f, 1f, 0.4f, 1f);
			var markerSize = SegmentEndData.CenterRadius * 2.5f;

			// --- Edge road beziers for context ---
			for (int i = 0; i < segEnds.Count; i++)
			{
				var segEnd = segEnds[i];
				segEnd.UpdateOverlayPositions(EntityManager);
				if (!segEnd.HasOverlayData) continue;

				var segEntity = segEnd.SegmentEntity;
				if (!EntityManager.HasComponent<Game.Net.Curve>(segEntity))
					continue;

				bool isPicked = segEnd == firstPick;
				bool isHovered = segEnd == hoverSegEnd;

				var edgeColor = (Color)Colors.GetOverlayColor(i);
				if (isPicked)
				{
					edgeColor = pickedGreen;
					edgeColor.a = 0.55f;
				}
				else if (isHovered)
					edgeColor.a = 0.45f;
				else
					edgeColor.a = 0.2f;

				var bezier = EntityManager
					.GetComponentData<Game.Net.Curve>(segEntity).m_Bezier;
				renderer.DrawCurve(
					edgeColor, bezier, 1.5f,
					new float2(1f, 1f));
			}

			// --- Current main bezier with direction arrows (Phase 1) ---
			if (!HasFirstPick)
			{
				var mainBezier = nodeData.MainBezier;
				if (!mainBezier.IsZero)
				{
					renderer.DrawCurve(
						mainYellow, mainYellow, 0.15f, 0,
						mainBezier.Curve, 3f,
						new float2(1f, 1f));

					// Direction chevrons at 25%, 50%, 75%
					DrawChevrons(renderer, mainBezier.Curve,
						mainYellow, 1.5f);
				}
			}

			// --- Segment end markers ---
			for (int i = 0; i < segEnds.Count; i++)
			{
				var segEnd = segEnds[i];
				if (!segEnd.HasOverlayData) continue;

				bool isPicked = segEnd == firstPick;
				bool isHovered = segEnd == hoverSegEnd;

				Color markerColor;
				if (isPicked) markerColor = pickedGreen;
				else if (isHovered) markerColor = (Color)Colors.Hover;
				else markerColor = (Color)Colors.GetOverlayColor(i);

				if (isPicked || isHovered)
				{
					// Filled circle for picked/hovered
					renderer.DrawCircle(
						markerColor, markerColor, 0.2f, 0,
						new float2(0f, 1f),
						segEnd.Position, markerSize);
				}
				else
				{
					// Ring outline for default
					renderer.DrawCircle(
						markerColor, transparent,
						SegmentEndData.CenterRadius * 0.4f, 0,
						new float2(0f, 1f),
						segEnd.Position, markerSize);
				}
			}

			// --- Preview bezier from firstPick to hover/mouse ---
			if (HasFirstPick)
			{
				firstPick.UpdateOverlayPositions(EntityManager);
				var pickCenter = firstPick.Position;
				var pickDir = firstPick.Direction;

				Bezier4x3 previewBez;
				if (HasHover)
				{
					var traj = new BezierTrajectory(
						pickCenter, -pickDir,
						hoverSegEnd.Position, -hoverSegEnd.Direction,
						new BezierTrajectory.Data(true, true, true));
					previewBez = traj.Curve;
				}
				else
				{
					var mousePos = GetRayPosition(pickCenter.y);
					var traj = new BezierTrajectory(
						pickCenter, -pickDir,
						mousePos, float3.zero,
						new BezierTrajectory.Data(true, true, true));
					previewBez = traj.Curve;
				}

				renderer.DrawCurve(
					previewGreen, previewGreen, 0.15f, 0,
					previewBez, 2.5f,
					new float2(1f, 1f));

				// Direction chevrons on preview
				DrawChevrons(renderer, previewBez,
					previewGreen, 1.2f);
			}
		}

		/// <summary>
		/// Draws V-shaped direction chevrons at 25%, 50%, 75% along
		/// a bezier curve. Each chevron is two short lines forming a
		/// ">" pointing in the curve direction.
		/// </summary>
		private void DrawChevrons(
			NCOverlayRenderSystem renderer,
			Bezier4x3 bezier, Color color, float size)
		{
			var chevronColor = color;
			chevronColor.a = math.min(color.a + 0.3f, 1f);

			for (int c = 1; c <= 3; c++)
			{
				float t = c * 0.25f;

				// Position and tangent at t
				var pos = MathUtils.Position(bezier, t);
				var tangent = math.normalize(
					MathUtils.Tangent(bezier, t));

				// Perpendicular in XZ plane
				var perp = new float3(-tangent.z, 0f, tangent.x);

				// Chevron arms: two lines from wing tips to tip
				var tip = pos + tangent * size * 0.5f;
				var wingL = pos - tangent * size * 0.3f
					+ perp * size * 0.4f;
				var wingR = pos - tangent * size * 0.3f
					- perp * size * 0.4f;

				renderer.DrawLine(
					chevronColor, chevronColor, 0f, 0,
					new Line3.Segment(wingL, tip),
					0.2f, new float2(1f, 1f));
				renderer.DrawLine(
					chevronColor, chevronColor, 0f, 0,
					new Line3.Segment(wingR, tip),
					0.2f, new float2(1f, 1f));
			}
		}
	}
}
