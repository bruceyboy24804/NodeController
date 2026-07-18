using System.Collections.Generic;
using Game.Input;
using Game.UI.Tooltip;

namespace NodeController.Main.Tools.ToolModes {
	using Colossal.Mathematics;
	using Game.Net;
	using Game.Rendering;
	using Unity.Entities;
	using Unity.Mathematics;
	using UnityEngine;
	using NodeController.Domain.Common;
	using NodeController.Extensions;
	using NodeController.Main.Rendering;

	public class ChangeMainSlopeDirectionToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.ChangeMain;
		public override bool ShowPanel => false;

		private float CircleRadius => SegmentEndData.CenterRadius + 0.5f;
		private float TargetRadius => SegmentEndData.CircleRadius - 0.5f;

		private SegmentEndData _mHoveredMain;
		private SegmentEndData _mHoveredTarget;
		private Entity _mAnchorEntity;
		private Entity _mSourceMainEntity;

		private bool IsAnchored => _mAnchorEntity != Entity.Null;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			_mHoveredMain = null;
			_mHoveredTarget = null;
			_mAnchorEntity = Entity.Null;
			_mSourceMainEntity = Entity.Null;
		}

		public override void OnToolUpdate()
		{
			if (Tool.SelectedNode == Entity.Null)
			{
				Tool.SetDefaultMode();
				return;
			}

			var nodeData = Manager.GetOrCreateNodeData(Tool.SelectedNode);
			var segEnds = Manager.GetSegmentEnds(Tool.SelectedNode);
			if (segEnds == null || segEnds.Count < 2)
			{
				Tool.SetDefaultMode();
				return;
			}

			foreach (var s in segEnds)
				s.UpdateOverlayPositions(EntityManager);

			if (!IsAnchored)
			{
				var prevHovered = _mHoveredMain;
				_mHoveredMain = Tool.TryCustomSegmentEndRaycast(nodeData, CircleRadius, out _);

				if (_mHoveredMain != null && _mHoveredMain != prevHovered)
					Tool.PlayHoverSound();
			}
			else
			{
				var prevTarget = _mHoveredTarget;
				_mHoveredTarget = Tool.TryCustomSegmentEndRaycast(
					segEnds,
					TargetRadius,
					out _,
					excludedSegEntity: _mAnchorEntity);

				if (_mHoveredTarget != null && _mHoveredTarget != prevTarget)
					Tool.PlayHoverSound();
			}
		}

		public override void OnPrimaryMouseClicked()
		{
			if (Tool.SelectedNode == Entity.Null)
			{
				Tool.SetDefaultMode();
				return;
			}

			if (!IsAnchored)
			{
				if (_mHoveredMain == null) return;

				var nodeData = Manager.GetOrCreateNodeData(Tool.SelectedNode);
				if (nodeData.FirstMainSegmentEnd == null || nodeData.SecondMainSegmentEnd == null)
				{
					Tool.SetDefaultMode();
					return;
				}

				_mSourceMainEntity = _mHoveredMain.SegmentEntity;
				_mAnchorEntity = _mSourceMainEntity;
				Tool.PlaySelectSound();
				return;
			}

			if (_mHoveredTarget != null)
			{
				ApplyChangeMain(_mHoveredTarget);
				_mSourceMainEntity = _mHoveredTarget.SegmentEntity;
			}
		}

		public override void OnSecondaryMouseClicked()
		{
			if (IsAnchored)
			{
				_mHoveredTarget = null;
				_mAnchorEntity = Entity.Null;
				_mSourceMainEntity = Entity.Null;
				Tool.PlayCancelSound();
				return;
			}

			Tool.PlayCancelSound();
			Tool.SetDefaultMode();
		}

		public override IReadOnlyList<ITooltipEntry> GetHintTooltips(ProxyAction leftMouse, ProxyAction rightMouse)
		{
			var actionKey = !IsAnchored
				? "NodeController.HintTooltip.MainDir.SelectEnd"
				: (_mHoveredTarget != null
					? "NodeController.HintTooltip.MainDir.DropEnd"
					: "NodeController.HintTooltip.MainDir.SelectTarget");
			return new List<HintTooltipEntry>
			{
				new (actionKey, leftMouse),
				new ("NodeController.HintTooltip.Common.Cancel", rightMouse),
			};
		}

		public override void RenderOverlay(NcOverlayRenderSystem renderer)
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null) return;

			var nodeData = Manager.GetOrCreateNodeData(selectedNode);
			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			for (int i = 0; i < segEnds.Count; i++)
			{
				var seg = segEnds[i];
				if (!seg.HasOverlayData) continue;

				var isMainLinked = ReferenceEquals(seg, nodeData.FirstMainSegmentEnd)
					|| ReferenceEquals(seg, nodeData.SecondMainSegmentEnd);
				var contourColor = isMainLinked ? (Color)Colors.Green : new Color(0.2f, 1f, 0.2f, 0.9f);
				var isHovered = (!IsAnchored && ReferenceEquals(seg, _mHoveredMain))
					|| (IsAnchored && ReferenceEquals(seg, _mHoveredTarget));
				var isAnchor = Equals(seg.SegmentEntity, _mAnchorEntity);

				if (isAnchor)
				{
					contourColor = Colors.Purple;
					seg.Render(renderer,
						new OverlayData { Color = contourColor, Width = 0.35f },
						new OverlayData { Color = contourColor },
						new OverlayData { Color = contourColor });
					continue;
				}

				if (isHovered)
				{
					contourColor = new Color(0f, 0.9f, 1f, 1f);
				}

				RenderSegmentEndContour(renderer, seg, contourColor, !isMainLinked, isHovered);
			}
		}

		private static void RenderSegmentEndContour(
			NcOverlayRenderSystem renderer,
			SegmentEndData seg,
			Color color,
			bool dashed,
			bool highlight)
		{
			var contourWidth = highlight ? 0.35f : 0.3f;
			if (dashed)
			{
				renderer.DrawDashedCurve(color, color, 0f, 0,
					seg.LeftFullCurve, contourWidth, 1.2f, 0.55f);
				renderer.DrawDashedCurve(color, color, 0f, 0,
					seg.RightFullCurve, contourWidth, 1.2f, 0.55f);
				var lineColor = color;
				renderer.DrawDashedLine(lineColor, lineColor, 0f, 0,
					new Line3.Segment(seg.LeftCornerPos, seg.RightCornerPos), contourWidth, 1.2f, 0.55f);
				renderer.DrawDashedLine(lineColor, lineColor, 0f, 0,
					new Line3.Segment(seg.LeftFullCurve.d, seg.RightFullCurve.d), contourWidth, 1.2f, 0.55f);
			}
			else
			{
				seg.RenderContour(renderer,
					new OverlayData { Color = color, Width = contourWidth },
					fullCrossbar: true);
			}

			seg.RenderCenter(renderer,
				new OverlayData { Color = color, Width = highlight ? 1.25f : 1f });
			if (!seg.IsNarrow)
			{
				seg.RenderCircle(renderer,
					new OverlayData { Color = color, Width = highlight ? 1.15f : 1f });
			}
		}

		private SegmentEndData FindSegmentEnd(IReadOnlyList<SegmentEndData> segEnds, Entity segEntity)
		{
			if (segEntity == Entity.Null || segEnds == null) return null;
			for (int i = 0; i < segEnds.Count; i++)
			{
				if (segEnds[i].SegmentEntity == segEntity)
					return segEnds[i];
			}
			return null;
		}

		private void ApplyChangeMain(SegmentEndData target)
		{
			if (target == null || Tool.SelectedNode == Entity.Null) return;

			var segEnds = Manager.GetSegmentEnds(Tool.SelectedNode);
			var anchor = FindSegmentEnd(segEnds, _mAnchorEntity);
			if (anchor == null || ReferenceEquals(anchor, target)) return;

			var nodeData = Manager.GetOrCreateNodeData(Tool.SelectedNode);
			nodeData.SetMain(anchor, target);

			Manager.RecalculateNode(Tool.SelectedNode);
			Tool.MarkEdgeAndNodeUpdated(Tool.SelectedNode);
			Tool.PlaySelectSound();
		}
	}
}