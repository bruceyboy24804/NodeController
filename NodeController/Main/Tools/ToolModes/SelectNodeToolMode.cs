using System.Collections.Generic;
using Game.UI.Tooltip;
using UnityEngine;

namespace NodeController.Main.Tools.ToolModes {
	using Game.Common;
	using Game.Input;
	using Game.Net;
	using Game.Rendering;
	using Colossal.Mathematics;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Extensions;
	using NodeController.Main.Rendering;

	public class SelectNodeToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Select;
		public override bool ShowPanel => false;

		private Entity _hoveredEntity;
		private RaycastHit _lastHit;
		private Entity _hoveredNode;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			_hoveredEntity = Entity.Null;
			_lastHit = default;
			_hoveredNode = Entity.Null;
		}

		public override void OnToolUpdate()
		{
			_hoveredEntity = TryGetRaycast(out _lastHit);
			_hoveredNode = Entity.Null;

			if (_hoveredEntity == Entity.Null) return;

			if (EntityManager.HasComponent<Node>(_hoveredEntity))
			{
				_hoveredNode = _hoveredEntity;
				return;
			}

			if (EntityManager.HasComponent<Edge>(_hoveredEntity))
				_hoveredNode = ResolveNodeFromHit(_hoveredEntity, _lastHit);
		}

		

		
		
		public override IReadOnlyList<ITooltipEntry> GetHintTooltips(ProxyAction leftMouse, ProxyAction rightMouse)
		{
			if (_hoveredNode != Entity.Null)
				return new ITooltipEntry[]
				{
					TooltipEntry.Raw(string.Format(LocaleHelper.GetTooltip("SelectNodeInfo"), _hoveredNode.Index)),
					new HintTooltipEntry("NodeController.HintTooltip.Select.Click", leftMouse),
					new HintTooltipEntry("NodeController.HintTooltip.Common.Exit", rightMouse),
				};

			return new ITooltipEntry[]
			{
				TooltipEntry.FromLocale("NodeController.SelectHover"),
				new HintTooltipEntry("NodeController.HintTooltip.Common.Exit", rightMouse),
			};
		}

		public override void OnPrimaryMouseClicked()
		{
			if (_hoveredNode != Entity.Null
				&& EntityManager.HasComponent<Node>(_hoveredNode))
			{
				Tool.SelectNode(_hoveredNode);
				Tool.PlaySelectSound();
				Tool.SetMode(ToolModeType.Edit);
			}
		}

		public override void OnSecondaryMouseClicked()
		{
			Tool.PlayCancelSound();
			Tool.Disable();
		}

		public override void RenderOverlay(NcOverlayRenderSystem renderer)
		{
			if (_hoveredNode == Entity.Null) return;
			if (!EntityManager.HasComponent<Node>(_hoveredNode)) return;
			if (!EntityManager.HasBuffer<ConnectedEdge>(_hoveredNode)) return;

			var color = Manager.IsModified(_hoveredNode)
				? (UnityEngine.Color)Colors.Green
				: (UnityEngine.Color)Colors.Yellow;

			RenderNodeIntersection(renderer, _hoveredNode, color, 0.5f);
		}

		private void RenderNodeIntersection(
			NcOverlayRenderSystem renderer,
			Entity nodeEntity,
			UnityEngine.Color color,
			float width)
		{
			var edgeIter = Tool.CreateEdgeIterator(nodeEntity);
			EdgeIteratorValue iterVal;
			while (edgeIter.GetNext(out iterVal))
			{
				var edgeEntity = iterVal.m_Edge;
				bool isStart = !iterVal.m_End;

				if (EntityManager.HasComponent<EdgeGeometry>(edgeEntity))
				{
					var edgeGeo = EntityManager
						.GetComponentData<EdgeGeometry>(edgeEntity);
					var seg = isStart ? edgeGeo.m_Start : edgeGeo.m_End;

					var leftPos = math.select(
						seg.m_Left.a, seg.m_Left.d, iterVal.m_End);
					var rightPos = math.select(
						seg.m_Right.a, seg.m_Right.d, iterVal.m_End);
					renderer.DrawLine(color, color, 0, 0,
						new Line3.Segment(leftPos, rightPos), width, 1);
				}

				if (isStart
					&& EntityManager.HasComponent<StartNodeGeometry>(edgeEntity))
				{
					var nodeGeo = EntityManager
						.GetComponentData<StartNodeGeometry>(edgeEntity)
						.m_Geometry;
					renderer.DrawCurve(color, color, 0, 0,
						nodeGeo.m_Left.m_Left, width, 1);
					renderer.DrawCurve(color, color, 0, 0,
						nodeGeo.m_Right.m_Right, width, 1);
					if (nodeGeo.m_MiddleRadius > 0f)
					{
						renderer.DrawCurve(color, color, 0, 0,
							nodeGeo.m_Left.m_Right, width, 1);
						renderer.DrawCurve(color, color, 0, 0,
							nodeGeo.m_Right.m_Left, width, 1);
					}
				}
				else if (!isStart
					&& EntityManager.HasComponent<EndNodeGeometry>(edgeEntity))
				{
					var nodeGeo = EntityManager
						.GetComponentData<EndNodeGeometry>(edgeEntity)
						.m_Geometry;
					renderer.DrawCurve(color, color, 0, 0,
						nodeGeo.m_Left.m_Left, width, 1);
					renderer.DrawCurve(color, color, 0, 0,
						nodeGeo.m_Right.m_Right, width, 1);
					if (nodeGeo.m_MiddleRadius > 0f)
					{
						renderer.DrawCurve(color, color, 0, 0,
							nodeGeo.m_Left.m_Right, width, 1);
						renderer.DrawCurve(color, color, 0, 0,
							nodeGeo.m_Right.m_Left, width, 1);
					}
				}
			}
		}
	}
}
