namespace NodeController.Main.Tools {
	using Game.Net;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Main.Tools.ToolModes;
	using Node = Game.Net.Node;

	public partial class NodeControllerTool
	{
		// =====================================================================
		// Reset (CS1-style: two levels)
		// =====================================================================

		/// <summary>
		/// Resets all segment end offsets/deltas back to zero, keeping the
		/// current node type and mode. CS1 equivalent: "Keep Default".
		/// The node stays selected and the panel refreshes.
		/// </summary>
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

		/// <summary>
		/// Fully resets the node back to its auto-detected default type and
		/// mode. All modifications are removed. CS1 equivalent: "Reset to Default".
		/// The node stays selected and the panel rebuilds.
		/// </summary>
		public void ResetToDefault()
		{
			if (selectedNode == Entity.Null) return;

			// Restore original ECS components if we have a snapshot
			if (manager.HasOriginalEcs(selectedNode))
			{
				var ecsSnap = manager.GetOriginalEcs(selectedNode);
				ecsSnap.Restore(EntityManager);
			}

			// Remove all managed modification data
			manager.RemoveNode(selectedNode);

			// Trigger game recalculation so geometry updates
			MarkEdgeAndNodeUpdated(selectedNode);

			// Re-create node data with fresh defaults (auto-detected type)
			manager.GetOrCreateNodeData(selectedNode);

			// Re-capture the now-clean ECS state as the new baseline
			manager.CaptureOriginalEcs(selectedNode);

			// Re-initialize segment ends from the restored ECS state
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

			// Stay in edit mode with the node selected
			SetMode(ToolModeType.Edit);
		}

		/// <summary>
		/// Resets a single segment end to defaults.
		/// </summary>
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

		/// <summary>
		/// Syncs all segment end domain data back to ECS for a node.
		/// Used after mode changes to push restored state to the game.
		/// </summary>
		public void SyncAllSegmentEndsToECS(Entity nodeEntity)
		{
			var segEnds = manager.GetSegmentEnds(nodeEntity);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				segEnd.UpdateBezierFromSides();
				WriteCurveAndMark(segEnd);
			}
		}

		// =====================================================================
		// Bulk Operations
		// =====================================================================

		/// <summary>
		/// Applies MakeStraight() to every segment end at the selected node
		/// (the same operation as the "Straighten" UI button).
		/// </summary>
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

		/// <summary>
		/// Sets all segment ends at the node to have straight
		/// (perpendicular) road-edge cuts by computing the perpendicular
		/// corner positions (rotateAngle = 0) via the NC30 pattern.
		/// </summary>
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

		// =====================================================================
		// Overlay Rendering
		// =====================================================================

		/// <summary>
		/// Called by NCOverlayRenderSystem to let the active mode
		/// enqueue draw commands + render extra info text.
		/// </summary>
		public void EnqueueOverlays(Rendering.NCOverlayRenderSystem renderer)
		{
			if (currentMode == null) return;

			currentMode.RenderOverlay(renderer);

			// Draw extra info text (e.g. offset value during drag)
			if (textRenderer != null && currentMode.GetExtraInfo(
				out var text, out var color, out var size,
				out var position, out var direction))
			{
				textRenderer.DrawText(text, position, size, color);
			}
		}
	}
}
