using Colossal.Mathematics;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Rendering;
using NodeController.Domain.Common;
using NodeController.Extensions;
using NodeController.Main.Rendering;
using Unity.Entities;
using Unity.Mathematics;

namespace NodeController.Main.Tools.ToolModes
{
	/// <summary>
	/// Select mode: hover over nodes/segments and click to select a node for editing.
	/// Ctrl+Click on a segment to insert a new node.
	/// Ported from CS1 SelectNodeToolMode with NT-inspired insert.
	/// </summary>
	public class SelectNodeToolMode : NodeControllerToolMode
	{
		public override ToolModeType Type => ToolModeType.Select;
		public override bool ShowPanel => false;

		/// <summary>Minimum curve-t distance from edge endpoints for insert.</summary>
		private const float MinInsertT = 0.1f;
		private const float MaxInsertT = 0.9f;

		private Entity hoveredEntity;
		private RaycastHit lastHit;
		private Entity hoveredNode;

		// Segment hover state (for insert node)
		private Entity hoveredEdge;
		private float3 insertPosition;
		private float insertT;
		private bool canInsert;

		// Pending insert: wait for game to create the node
		private float3 pendingInsertPos;
		private Entity pendingStartNode;
		private Entity pendingEndNode;
		private int pendingInsertFrames;
		private const int MaxPendingFrames = 30;
		private const float InsertDetectRadiusSq = 16f; // 4m squared

		protected override void Reset(NodeControllerToolMode prevMode)
		{
			hoveredEntity = Entity.Null;
			lastHit = default;
			hoveredNode = Entity.Null;
			hoveredEdge = Entity.Null;
			canInsert = false;
			pendingInsertFrames = 0;
			pendingStartNode = Entity.Null;
			pendingEndNode = Entity.Null;
		}

		public override void OnToolUpdate()
		{
			// Check for pending insert — search for new node near insert pos
			if (pendingInsertFrames > 0)
			{
				pendingInsertFrames--;
				var newNode = FindInsertedNode();
				if (newNode != Entity.Null)
				{
					pendingInsertFrames = 0;
					Tool.SelectNode(newNode);
					Tool.PlaySelectSound();
					Tool.SetMode(ToolModeType.Edit);
					return;
				}
			}

			hoveredEntity = TryGetRaycast(out lastHit);
			hoveredNode = Entity.Null;
			hoveredEdge = Entity.Null;
			canInsert = false;

			if (hoveredEntity == Entity.Null) return;

			// Direct node hit
			if (EntityManager.HasComponent<Node>(hoveredEntity))
			{
				hoveredNode = hoveredEntity;
				return;
			}

			// Edge hit — resolve to nearest node, and compute insert state
			if (EntityManager.HasComponent<Edge>(hoveredEntity))
			{
				hoveredNode = ResolveNodeFromHit(hoveredEntity, lastHit);
				hoveredEdge = hoveredEntity;

				if (EntityManager.HasComponent<Curve>(hoveredEntity))
				{
					var curve = EntityManager.GetComponentData<Curve>(
						hoveredEntity).m_Bezier;
					MathUtils.Distance(
						curve.xz, lastHit.m_Position.xz, out insertT);
					insertPosition = MathUtils.Position(curve, insertT);

					// Can insert if not too close to endpoints
					canInsert = insertT >= MinInsertT
						&& insertT <= MaxInsertT;
				}
			}
		}

		public override string GetToolInfo()
		{
			if (hoveredNode != Entity.Null)
			{
				return string.Format(LocaleHelper.GetTooltip("SelectNodeInfo"),
					hoveredNode.Index) + "\n" + LocaleHelper.GetTooltip("SelectClickEdit");
			}
			return LocaleHelper.GetTooltip("SelectHover");
		}

		public override string[] GetModifierHints()
		{
			if (hoveredNode != Entity.Null && hoveredEdge != Entity.Null && canInsert)
				return new[] { LocaleHelper.GetTooltip("SelectCtrlInsert") };
			return null;
		}

		public override void OnPrimaryMouseClicked()
		{
			// Ctrl+Click on segment → insert node
			if (CtrlHeld && hoveredEdge != Entity.Null && canInsert)
			{
				// Store edge endpoints before the edge gets destroyed
				var edgeData = EntityManager.GetComponentData<Edge>(hoveredEdge);
				pendingStartNode = edgeData.m_Start;
				pendingEndNode = edgeData.m_End;
				pendingInsertPos = insertPosition;
				pendingInsertFrames = MaxPendingFrames;

				Tool.EmitInsertNodeDefinition(
					hoveredEdge, insertPosition, insertT);
				return;
			}

			// Normal click on node → select for editing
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
			// Segment hover: show nearby nodes (dim) + insert preview
			if (hoveredEdge != Entity.Null
				&& EntityManager.HasComponent<Edge>(hoveredEdge))
			{
				var edge = EntityManager.GetComponentData<Edge>(hoveredEdge);

				// Dim nearby node outlines
				var dimColor = new UnityEngine.Color(1f, 1f, 1f, 0.25f);
				if (EntityManager.HasBuffer<ConnectedEdge>(edge.m_Start))
					RenderNodeBoundary(renderer, edge.m_Start, dimColor, 0.3f);
				if (EntityManager.HasBuffer<ConnectedEdge>(edge.m_End))
					RenderNodeBoundary(renderer, edge.m_End, dimColor, 0.3f);

				// Insert preview crossbar (green if valid, red if too close)
				if (CtrlHeld
					&& EntityManager.HasComponent<EdgeGeometry>(hoveredEdge))
				{
					RenderInsertPreview(renderer, hoveredEdge);
				}
			}

			if (hoveredNode == Entity.Null) return;
			if (!EntityManager.HasComponent<Node>(hoveredNode)) return;
			if (!EntityManager.HasBuffer<ConnectedEdge>(hoveredNode)) return;

			var color = (UnityEngine.Color)Colors.Yellow;

			// Outline pass — node intersection boundary only
			RenderNodeIntersection(renderer, hoveredNode, color, 0.5f);

			// If node already has modifications, show green boundary
			if (Manager.IsModified(hoveredNode))
			{
				var green = (UnityEngine.Color)Colors.Green;
				RenderNodeIntersection(renderer, hoveredNode, green, 0.3f);
			}
		}

		/// <summary>
		/// Renders a crossbar at the insert position on the hovered segment.
		/// Green if insert is possible, red if too close to endpoints.
		/// </summary>
		private void RenderInsertPreview(
			NCOverlayRenderSystem renderer, Entity edgeEntity)
		{
			var edgeGeo = EntityManager.GetComponentData<EdgeGeometry>(
				edgeEntity);
			var edge = EntityManager.GetComponentData<Edge>(edgeEntity);

			// Compute left/right positions at insertT via EdgeGeometry
			var startHalf = edgeGeo.m_Start;
			var endHalf = edgeGeo.m_End;

			// Full edge left/right beziers (start half .a→.d, end half .a→.d)
			// We need to sample at insertT across the full edge
			// Start half covers t=0..0.5, End half covers t=0.5..1.0
			float3 leftPos, rightPos;
			if (insertT <= 0.5f)
			{
				var localT = insertT * 2f;
				leftPos = MathUtils.Position(startHalf.m_Left, localT);
				rightPos = MathUtils.Position(startHalf.m_Right, localT);
			}
			else
			{
				var localT = (insertT - 0.5f) * 2f;
				leftPos = MathUtils.Position(endHalf.m_Left, localT);
				rightPos = MathUtils.Position(endHalf.m_Right, localT);
			}

			var crossColor = canInsert
				? (UnityEngine.Color)Colors.Green
				: new UnityEngine.Color(1f, 0.2f, 0.2f, 1f);

			renderer.DrawLine(crossColor, crossColor, 0, 0,
				new Line3.Segment(leftPos, rightPos), 0.5f, 1);
		}

		/// <summary>
		/// After inserting a node, the original edge is split. The new node
		/// will appear as a neighbor of the original start/end nodes.
		/// Searches their ConnectedEdge buffers for a node near the insert pos.
		/// </summary>
		private Entity FindInsertedNode()
		{
			Entity best = Entity.Null;
			float bestDistSq = InsertDetectRadiusSq;

			CheckNeighborNodes(pendingStartNode, ref best, ref bestDistSq);
			CheckNeighborNodes(pendingEndNode, ref best, ref bestDistSq);

			return best;
		}

		private void CheckNeighborNodes(
			Entity sourceNode, ref Entity best, ref float bestDistSq)
		{
			if (sourceNode == Entity.Null) return;
			if (!EntityManager.HasBuffer<ConnectedEdge>(sourceNode)) return;

			var edges = EntityManager.GetBuffer<ConnectedEdge>(sourceNode);
			for (int i = 0; i < edges.Length; i++)
			{
				var edgeEntity = edges[i].m_Edge;
				if (!EntityManager.HasComponent<Edge>(edgeEntity)) continue;

				var edge = EntityManager.GetComponentData<Edge>(edgeEntity);

				// Check both endpoints of each connected edge
				CheckCandidate(edge.m_Start, ref best, ref bestDistSq);
				CheckCandidate(edge.m_End, ref best, ref bestDistSq);
			}
		}

		private void CheckCandidate(
			Entity nodeEntity, ref Entity best, ref float bestDistSq)
		{
			// Skip the original endpoints — we want the NEW node
			if (nodeEntity == pendingStartNode
				|| nodeEntity == pendingEndNode)
				return;
			if (!EntityManager.HasComponent<Node>(nodeEntity)) return;

			var pos = EntityManager.GetComponentData<Node>(nodeEntity).m_Position;
			var distSq = math.distancesq(pos, pendingInsertPos);
			if (distSq < bestDistSq)
			{
				bestDistSq = distSq;
				best = nodeEntity;
			}
		}

		/// <summary>
		/// Fills the road area near the node with a translucent color
		/// by drawing wide curves along each edge's left/right road beziers.
		/// </summary>
		private void RenderNodeFill(
			NCOverlayRenderSystem renderer,
			Entity nodeEntity,
			UnityEngine.Color fillColor)
		{
			var edges = EntityManager.GetBuffer<ConnectedEdge>(nodeEntity);
			var transparent = new UnityEngine.Color(0f, 0f, 0f, 0f);

			for (int i = 0; i < edges.Length; i++)
			{
				var edgeEntity = edges[i].m_Edge;
				if (!EntityManager.HasComponent<Edge>(edgeEntity)) continue;
				if (!EntityManager.HasComponent<EdgeGeometry>(edgeEntity)) continue;

				var edge = EntityManager.GetComponentData<Edge>(edgeEntity);
				bool isNearEnd = edge.m_End == nodeEntity;

				var edgeGeo = EntityManager.GetComponentData<EdgeGeometry>(edgeEntity);
				var seg = !isNearEnd ? edgeGeo.m_Start : edgeGeo.m_End;

				// Compute road width from left-right corner distance
				var leftPos = math.select(seg.m_Left.a, seg.m_Left.d, isNearEnd);
				var rightPos = math.select(seg.m_Right.a, seg.m_Right.d, isNearEnd);
				var roadWidth = math.distance(leftPos, rightPos);

				// Draw a wide filled center curve between left and right
				var center = MathUtils.Lerp(seg.m_Left, seg.m_Right, 0.5f);
				renderer.DrawCurve(transparent, fillColor, 0, 0,
					center, roadWidth, 1);
			}
		}

		/// <summary>
		/// Renders only the node's intersection boundary — cross-lines at
		/// the node face and NodeGeometry intersection curves.
		/// Does NOT draw road-edge curves extending along connected edges.
		/// </summary>
		private void RenderNodeIntersection(
			NCOverlayRenderSystem renderer,
			Entity nodeEntity,
			UnityEngine.Color color,
			float width)
		{
			var edges = EntityManager.GetBuffer<ConnectedEdge>(nodeEntity);

			for (int i = 0; i < edges.Length; i++)
			{
				var edgeEntity = edges[i].m_Edge;
				if (!EntityManager.HasComponent<Edge>(edgeEntity)) continue;

				var edge = EntityManager.GetComponentData<Edge>(edgeEntity);

				// Cross-line at node side (from EdgeGeometry)
				if (EntityManager.HasComponent<EdgeGeometry>(edgeEntity))
				{
					bool isNearEnd = edge.m_End == nodeEntity;
					var edgeGeo = EntityManager
						.GetComponentData<EdgeGeometry>(edgeEntity);
					var seg = !isNearEnd ? edgeGeo.m_Start : edgeGeo.m_End;

					var leftPos = math.select(
						seg.m_Left.a, seg.m_Left.d, isNearEnd);
					var rightPos = math.select(
						seg.m_Right.a, seg.m_Right.d, isNearEnd);
					renderer.DrawLine(color, color, 0, 0,
						new Line3.Segment(leftPos, rightPos), width, 1);
				}

				// Node geometry intersection curves
				bool isStart = edge.m_Start == nodeEntity;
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

		/// <summary>
		/// Renders the full node boundary outline, matching NetworkTools' DrawNodeOutline.
		/// Draws edge road curves (from EdgeGeometry) + intersection curves (from NodeGeometry).
		/// </summary>
		private void RenderNodeBoundary(
			NCOverlayRenderSystem renderer,
			Entity nodeEntity,
			UnityEngine.Color color,
			float width,
			float offsetLength = 0f)
		{
			var edges = EntityManager.GetBuffer<ConnectedEdge>(nodeEntity);

			for (int i = 0; i < edges.Length; i++)
			{
				var edgeEntity = edges[i].m_Edge;
				if (!EntityManager.HasComponent<Edge>(edgeEntity)) continue;
				if (!EntityManager.HasComponent<EdgeGeometry>(edgeEntity)) continue;

				var edge = EntityManager.GetComponentData<Edge>(edgeEntity);
				bool isNearEnd = edge.m_End == nodeEntity;

				// Edge road curves
				var edgeGeo = EntityManager.GetComponentData<EdgeGeometry>(edgeEntity);
				var seg = !isNearEnd ? edgeGeo.m_Start : edgeGeo.m_End;

				if (offsetLength > 0f && math.all(seg.m_Length > 0f))
				{
					var offsetFrac = math.clamp(
						offsetLength / seg.m_Length, float2.zero, new float2(1f));
					var cut = new float4(
						math.select(new float2(0f, offsetFrac.x),
							new float2(1f - offsetFrac.x, 1f), isNearEnd),
						math.select(new float2(0f, offsetFrac.y),
							new float2(1f - offsetFrac.y, 1f), isNearEnd));

					var leftCut = MathUtils.Cut(seg.m_Left, cut.xy);
					var rightCut = MathUtils.Cut(seg.m_Right, cut.zw);
					var leftCorner = math.select(leftCut.a, leftCut.d, !isNearEnd);
					var rightCorner = math.select(rightCut.a, rightCut.d, !isNearEnd);

					renderer.DrawLine(color, color, 0, 0,
						new Line3.Segment(leftCorner, rightCorner), width, 1);
					renderer.DrawCurve(color, color, 0, 0, leftCut, width, 1);
					renderer.DrawCurve(color, color, 0, 0, rightCut, width, 1);
				}
				else
				{
					// Cross-line at node side
					var leftPos = math.select(seg.m_Left.a, seg.m_Left.d, isNearEnd);
					var rightPos = math.select(seg.m_Right.a, seg.m_Right.d, isNearEnd);
					renderer.DrawLine(color, color, 0, 0,
						new Line3.Segment(leftPos, rightPos), width, 1);
				}

				// Node geometry (intersection boundary curves)
				bool isStart = edge.m_Start == nodeEntity;
				if (isStart && EntityManager.HasComponent<StartNodeGeometry>(edgeEntity))
				{
					var nodeGeo = EntityManager.GetComponentData<StartNodeGeometry>(
						edgeEntity).m_Geometry;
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
				else if (!isStart && EntityManager.HasComponent<EndNodeGeometry>(edgeEntity))
				{
					var nodeGeo = EntityManager.GetComponentData<EndNodeGeometry>(
						edgeEntity).m_Geometry;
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
