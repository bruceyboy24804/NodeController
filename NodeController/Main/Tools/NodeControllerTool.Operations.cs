namespace NodeController.Main.Tools {
	using Game.Net;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Main.Tools.ToolModes;
	using Node = Game.Net.Node;

	public partial class NodeControllerTool
	{

		public void SetKeepDefaults()
		{
			if (selectedNode == Entity.Null) return;

			var segEnds = manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				segEnd.Endpoint = segEnd.OriginalEndpoint;
				segEnd.ControlPoint = segEnd.OriginalControlPoint;
				segEnd.ForceNodeLess = false;
				segEnd.FlushMedian = false;
				segEnd.ForceStraightEnd = false;
				segEnd.Stretch = 1f;

				if (segEnd.LeftSide != null)
				{
					segEnd.LeftSide.PosDelta = float3.zero;
					segEnd.LeftSide.DirDelta = float3.zero;
				}
				if (segEnd.RightSide != null)
				{
					segEnd.RightSide.PosDelta = float3.zero;
					segEnd.RightSide.DirDelta = float3.zero;
				}
			}

			var nodeData = manager.GetOrCreateNodeData(selectedNode);
			nodeData.Shift = 0f;

			manager.RecalculateNode(selectedNode);
			SyncAllSegmentEndsToECS(selectedNode);
		}

		public void ResetToDefault()
		{
			if (selectedNode == Entity.Null) return;

			if (manager.HasOriginalEcs(selectedNode))
			{
				var ecsSnap = manager.GetOriginalEcs(selectedNode);
				ecsSnap.Restore(EntityManager);
			}

			manager.RemoveNode(selectedNode);

			MarkEdgeAndNodeUpdated(selectedNode);

			manager.GetOrCreateNodeData(selectedNode);

			manager.CaptureOriginalEcs(selectedNode);

			var edgeIter = CreateEdgeIterator(selectedNode);
			EdgeIteratorValue iterVal;
			while (edgeIter.GetNext(out iterVal))
			{
				var segEnd = manager.GetOrCreateSegmentEndData(
					iterVal.m_Edge, selectedNode);
				manager.InitializeSegmentEnd(segEnd);
				segEnd.CrosswalkMode = ReadCrosswalkFromECS(segEnd);
			}

			manager.RecalculateNode(selectedNode);

			SetMode(ToolModeType.Edit);
		}

		public void ResetSegmentEnd(Entity segmentEntity)
		{
			if (selectedNode == Entity.Null) return;

			var segEnd = manager
				.GetOrCreateSegmentEndData(segmentEntity, selectedNode);
			segEnd.Endpoint = segEnd.OriginalEndpoint;
			segEnd.ControlPoint = segEnd.OriginalControlPoint;
			segEnd.ForceNodeLess = false;
			segEnd.FlushMedian = false;
			segEnd.ForceStraightEnd = false;
			segEnd.CrosswalkMode = CrosswalkMode.Default;
			ApplyCrosswalkToECS(segEnd);

			WriteCurveAndMark(segEnd);
		}

		public void SyncAllSegmentEndsToECS(Entity nodeEntity)
		{
			var segEnds = manager.GetSegmentEnds(nodeEntity);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				segEnd.UpdateBezierFromSides();
				WriteCurve(segEnd);
			}

			MarkEdgeAndNodeUpdated(nodeEntity);
		}


		public void MakeStraightAll()
		{
			if (selectedNode == Entity.Null) return;
			var segEnds = manager.GetSegmentEnds(selectedNode);
			if (segEnds == null) return;
			foreach (var segEnd in segEnds)
				segEnd.MakeStraight();
			manager.RecalculateNode(selectedNode);
			SyncAllSegmentEndsToECS(selectedNode);
		}

		public float3 GetNeighborNodePosition(Entity segmentEntity, Entity thisNode)
		{
			if (!EntityManager.HasComponent<Edge>(segmentEntity))
				return float3.zero;

			var edge = EntityManager.GetComponentData<Edge>(segmentEntity);
			var otherNode = edge.m_Start == thisNode ? edge.m_End : edge.m_Start;

			if (EntityManager.HasComponent<Node>(otherNode))
				return EntityManager.GetComponentData<Node>(otherNode).m_Position;

			return float3.zero;
		}


		public void EnqueueOverlays(Rendering.NCOverlayRenderSystem renderer)
		{
			if (currentMode == null) return;

			currentMode.RenderOverlay(renderer);

			if (textRenderer != null && currentMode.GetExtraInfo(
				out var text, out var color, out var size,
				out var position, out var direction))
			{
				textRenderer.DrawText(text, position, size, color);
			}
		}
	}
}
