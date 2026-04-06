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

	/// <summary>
	/// Select mode: hover over nodes and click to select a node for editing.
	/// </summary>
	public class SelectNodeToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Select;
		public override bool ShowPanel => false;

		private Entity hoveredEntity;
		private RaycastHit lastHit;
		private Entity hoveredNode;

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			hoveredEntity = Entity.Null;
			lastHit = default;
			hoveredNode = Entity.Null;
		}

		public override void OnToolUpdate()
		{
			hoveredEntity = TryGetRaycast(out lastHit);
			hoveredNode = Entity.Null;

			if (hoveredEntity == Entity.Null) return;

			if (EntityManager.HasComponent<Node>(hoveredEntity))
			{
				hoveredNode = hoveredEntity;
				return;
			}

			if (EntityManager.HasComponent<Edge>(hoveredEntity))
				hoveredNode = ResolveNodeFromHit(hoveredEntity, lastHit);
		}

		public override string GetToolInfo()
		{
			if (hoveredNode != Entity.Null)
			{
				return string.Format(LocaleHelper.GetTooltip("SelectNodeInfo"),
					hoveredNode.Index) + "\n" + LocaleHelper.GetTooltip("SelectClickEdit");
			}
			return LocaleHelper.GetTooltip("SelectHover")
				+ "\n" + LocaleHelper.GetTooltip("RightClickExit");
		}

		public override void OnPrimaryMouseClicked()
		{
			if (hoveredNode != Entity.Null
				&& EntityManager.HasComponent<Node>(hoveredNode))
			{
				Tool.SelectNode(hoveredNode);
				Tool.PlaySelectSound();
				Tool.SetMode(ToolModeType.Edit);
			}
		}

		public override void OnSecondaryMouseClicked()
		{
			Tool.PlayCancelSound();
			Tool.Disable();
		}

		public override void RenderOverlay(NCOverlayRenderSystem renderer)
		{
			if (hoveredNode == Entity.Null) return;
			if (!EntityManager.HasComponent<Node>(hoveredNode)) return;
			if (!EntityManager.HasBuffer<ConnectedEdge>(hoveredNode)) return;

			var color = (UnityEngine.Color)Colors.Yellow;

			RenderNodeIntersection(renderer, hoveredNode, color, 0.5f);

			if (Manager.IsModified(hoveredNode))
			{
				var green = (UnityEngine.Color)Colors.Green;
				RenderNodeIntersection(renderer, hoveredNode, green, 0.3f);
			}
		}

		private void RenderNodeIntersection(
			NCOverlayRenderSystem renderer,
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
