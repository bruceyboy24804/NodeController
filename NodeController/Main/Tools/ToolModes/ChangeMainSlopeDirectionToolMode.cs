namespace NodeController.Main.Tools.ToolModes {
	using System.Linq;
	using Colossal.Mathematics;
	using Game.Net;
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

		private SegmentEndData m_hoveredMain;
		private SegmentEndData m_anchor;
		private SegmentEndData m_hoveredTarget;

		private bool IsAnchored => m_anchor != null;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			m_hoveredMain = null;
			m_anchor = null;
			m_hoveredTarget = null;
		}

		public override void OnToolUpdate()
		{
			if (Tool.SelectedNode == Entity.Null)
			{
				Tool.SetDefaultMode();
				return;
			}

			if (!AltHeld)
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
				var prevHovered = m_hoveredMain;
				m_hoveredMain = null;
				float bestT = float.MaxValue;

				var first = nodeData.FirstMainSegmentEnd;
				var second = nodeData.SecondMainSegmentEnd;

				if (first != null && Tool.RaySphereTest(first.Position, CircleRadius, out var t1) && t1 < bestT)
				{
					bestT = t1;
					m_hoveredMain = first;
				}
				if (second != null && Tool.RaySphereTest(second.Position, CircleRadius, out var t2) && t2 < bestT)
				{
					m_hoveredMain = second;
				}

				if (m_hoveredMain != null && m_hoveredMain != prevHovered)
					Tool.PlayHoverSound();
			}
			else
			{
				var prevTarget = m_hoveredTarget;
				m_hoveredTarget = null;
				float bestT = float.MaxValue;
				var targetRadius = SegmentEndData.CircleRadius - 0.5f;

				foreach (var seg in segEnds)
				{
					if (ReferenceEquals(seg, m_anchor)) continue;
					if (!seg.HasOverlayData) continue;

					if (Tool.RaySphereTest(seg.Position, targetRadius, out var t) && t < bestT)
					{
						bestT = t;
						m_hoveredTarget = seg;
					}
				}

				if (m_hoveredTarget != null && m_hoveredTarget != prevTarget)
					Tool.PlayHoverSound();
			}
		}

		public override void OnMouseDown()
		{
			if (!IsAnchored && m_hoveredMain != null)
			{
				var nodeData = Manager.GetOrCreateNodeData(Tool.SelectedNode);
				m_anchor = ReferenceEquals(m_hoveredMain, nodeData.FirstMainSegmentEnd)
					? nodeData.SecondMainSegmentEnd
					: nodeData.FirstMainSegmentEnd;
			}
		}

		public override void OnMouseUp()
		{
			if (IsAnchored && m_hoveredTarget != null)
			{
				var nodeData = Manager.GetOrCreateNodeData(Tool.SelectedNode);
				nodeData.SetMain(m_anchor, m_hoveredTarget);

				Manager.RecalculateNode(Tool.SelectedNode);

			
				var segEnds = Manager.GetSegmentEnds(Tool.SelectedNode);
				if (segEnds != null && segEnds.Any(s => !s.KeepDefaults))
					Tool.SyncAllSegmentEndsToECS(Tool.SelectedNode);

				Tool.PlaySelectSound();
			}

			Tool.SetDefaultMode();
		}

		public override void OnSecondaryMouseClicked()
		{
			Tool.PlayCancelSound();
			Tool.SetDefaultMode();
		}

		public override string GetToolInfo()
		{
			if (!IsAnchored)
			{
				if (m_hoveredMain != null)
					return LocaleHelper.GetTooltip("MainDirDragEnd")
						+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
				return LocaleHelper.GetTooltip("MainDirSelectEnd")
					+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
			}
			else
			{
				if (m_hoveredTarget != null)
					return LocaleHelper.GetTooltip("MainDirDropEnd")
						+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
				return LocaleHelper.GetTooltip("MainDirSelectTarget")
					+ "\n" + LocaleHelper.GetTooltip("RightClickCancel");
			}
		}

		public override void RenderOverlay(NCOverlayRenderSystem renderer)
		{
			var selectedNode = Tool.SelectedNode;
			if (selectedNode == Entity.Null) return;

			var nodeData = Manager.GetOrCreateNodeData(selectedNode);
			var segEnds = Manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			var yellow = new Color(1f, 0.73f, 0.2f, 0.9f);
			var yellowFaded = new Color(1f, 0.73f, 0.2f, 0.5f);
			var white = Color.white;
			var circleWidth = CircleRadius * 2f;
			var bezierWidth = CircleRadius * 2f;

			if (!IsAnchored)
			{
				var first = nodeData.FirstMainSegmentEnd;
				var second = nodeData.SecondMainSegmentEnd;

				if (first != null && second != null && first.HasOverlayData && second.HasOverlayData)
				{
					var firstPos = (float3)first.Position;
					var firstDir = (float3)(Vector3)first.CalculatedDirection;
					var secondPos = (float3)second.Position;
					var secondDir = (float3)(Vector3)second.CalculatedDirection;
					var mainBezier = NetUtils.FitCurve(
						new Line3.Segment(firstPos, firstPos + firstDir * 2f),
						new Line3.Segment(secondPos, secondPos + secondDir * 2f));

					renderer.DrawCurve(yellowFaded, yellowFaded, 0.15f, 0,
						mainBezier, bezierWidth, new float2(1f, 1f));
				}

				for (int i = 0; i < segEnds.Count; i++)
				{
					if (!segEnds[i].HasOverlayData) continue;
					segEnds[i].RenderCircle(renderer, new OverlayData
					{
						Color = (Color)Colors.GetOverlayColor(i)
					});
				}

				if (first != null && first.HasOverlayData)
				{
					var col = ReferenceEquals(first, m_hoveredMain) ? white : yellow;
					renderer.DrawCircle(col, col, 0f, 0,
						new float2(0f, 1f), first.Position, circleWidth);
				}
				if (second != null && second.HasOverlayData)
				{
					var col = ReferenceEquals(second, m_hoveredMain) ? white : yellow;
					renderer.DrawCircle(col, col, 0f, 0,
						new float2(0f, 1f), second.Position, circleWidth);
				}
			}
			else
			{

				if (m_anchor.HasOverlayData)
				{
					renderer.DrawCircle(yellow, yellow, 0f, 0,
						new float2(0f, 1f), m_anchor.Position, circleWidth);
				}

				if (m_anchor.HasOverlayData)
				{
					var anchorPos = (float3)m_anchor.Position;
					var anchorDir = (float3)(Vector3)m_anchor.CalculatedDirection;
					var anchorSegment = new Line3.Segment(anchorPos, anchorPos + anchorDir * 2f);

					if (m_hoveredTarget != null && m_hoveredTarget.HasOverlayData)
					{
						var targetPos = (float3)m_hoveredTarget.Position;
						var targetDir = (float3)(Vector3)m_hoveredTarget.CalculatedDirection;
						var preview = NetUtils.FitCurve(
							anchorSegment,
							new Line3.Segment(targetPos, targetPos + targetDir * 2f));
						renderer.DrawCurve(yellow, yellow, 0.15f, 0,
							preview, bezierWidth, new float2(1f, 1f));
					}
					else if (TryGetRaycast(out var hit) != Entity.Null)
					{
						var mousePos = hit.m_Position;
						mousePos.y = anchorPos.y;

						if (math.distancesq(mousePos.xz, anchorPos.xz) >= 1f)
						{
							float3 nodeCenter = anchorPos;
							if (EntityManager.HasComponent<Node>(Tool.SelectedNode))
								nodeCenter = EntityManager.GetComponentData<Node>(Tool.SelectedNode).m_Position;

							var preview = NetUtils.FitCurve(
								anchorSegment,
								new Line3.Segment(mousePos, nodeCenter));

							renderer.DrawCurve(yellow, yellow, 0.15f, 0,
								preview, bezierWidth, new float2(1f, 1f));
						}
					}
				}

				for (int i = 0; i < segEnds.Count; i++)
				{
					var seg = segEnds[i];
					if (ReferenceEquals(seg, m_anchor)) continue;
					if (!seg.HasOverlayData) continue;

					var col = ReferenceEquals(seg, m_hoveredTarget)
						? white
						: (Color)Colors.GetOverlayColor(i);
					seg.RenderCircle(renderer, new OverlayData { Color = col });
				}

				if (m_hoveredTarget != null && m_hoveredTarget.HasOverlayData)
				{
					renderer.DrawCircle(yellow, yellow, 0f, 0,
						new float2(0f, 1f), m_hoveredTarget.Position, circleWidth);
				}
			}
		}
	}
}
