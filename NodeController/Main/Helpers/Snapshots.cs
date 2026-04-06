namespace NodeController.Main.Helpers {
	using System.Collections.Generic;
	using Game.Net;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;

	/// <summary>
	/// Captures the original ECS state of a single connected edge at a node.
	/// Used to restore vanilla geometry on reset.
	/// </summary>
	public struct EdgeEcsSnapshot
	{
		public Entity EdgeEntity;
		public bool IsStartNode;
		public Curve Curve;
		public EdgeGeometry EdgeGeometry;
		public bool HasStartNodeGeometry;
		public StartNodeGeometry StartNodeGeometry;
		public bool HasEndNodeGeometry;
		public EndNodeGeometry EndNodeGeometry;
		public bool HasUpgraded;
		public Upgraded Upgraded;
	}

	/// <summary>
	/// Captures the original ECS state of a node and all its connected edges.
	/// Taken once when a node is first selected, before any modifications.
	/// </summary>
	public struct NodeEcsSnapshot
	{
		public Entity NodeEntity;
		public Node NodeComponent;
		public List<EdgeEcsSnapshot> Edges;

		public static NodeEcsSnapshot Capture(
			Entity nodeEntity, EntityManager em)
		{
			var snapshot = new NodeEcsSnapshot
			{
				NodeEntity = nodeEntity,
				NodeComponent = em.HasComponent<Node>(nodeEntity)
					? em.GetComponentData<Node>(nodeEntity)
					: default,
				Edges = new List<EdgeEcsSnapshot>(),
			};

			if (!em.HasBuffer<ConnectedEdge>(nodeEntity))
				return snapshot;

			var edges = em.GetBuffer<ConnectedEdge>(nodeEntity);
			for (int i = 0; i < edges.Length; i++)
			{
				var edgeEntity = edges[i].m_Edge;
				var edgeSnap = new EdgeEcsSnapshot
				{
					EdgeEntity = edgeEntity,
				};

				// Determine which end of the edge is at this node
				if (em.HasComponent<Edge>(edgeEntity))
				{
					var edge = em.GetComponentData<Edge>(edgeEntity);
					edgeSnap.IsStartNode = edge.m_Start == nodeEntity;
				}

				if (em.HasComponent<Curve>(edgeEntity))
					edgeSnap.Curve = em.GetComponentData<Curve>(edgeEntity);

				if (em.HasComponent<EdgeGeometry>(edgeEntity))
					edgeSnap.EdgeGeometry =
						em.GetComponentData<EdgeGeometry>(edgeEntity);

				edgeSnap.HasStartNodeGeometry =
					em.HasComponent<StartNodeGeometry>(edgeEntity);
				if (edgeSnap.HasStartNodeGeometry)
					edgeSnap.StartNodeGeometry =
						em.GetComponentData<StartNodeGeometry>(edgeEntity);

				edgeSnap.HasEndNodeGeometry =
					em.HasComponent<EndNodeGeometry>(edgeEntity);
				if (edgeSnap.HasEndNodeGeometry)
					edgeSnap.EndNodeGeometry =
						em.GetComponentData<EndNodeGeometry>(edgeEntity);

				edgeSnap.HasUpgraded =
					em.HasComponent<Upgraded>(edgeEntity);
				if (edgeSnap.HasUpgraded)
					edgeSnap.Upgraded =
						em.GetComponentData<Upgraded>(edgeEntity);

				snapshot.Edges.Add(edgeSnap);
			}

			return snapshot;
		}

		public void Restore(EntityManager em)
		{
			if (em.HasComponent<Node>(NodeEntity))
				em.SetComponentData(NodeEntity, NodeComponent);

			foreach (var edgeSnap in Edges)
			{
				var e = edgeSnap.EdgeEntity;

				if (em.HasComponent<Curve>(e))
					em.SetComponentData(e, edgeSnap.Curve);

				if (em.HasComponent<EdgeGeometry>(e))
					em.SetComponentData(e, edgeSnap.EdgeGeometry);

				if (edgeSnap.HasStartNodeGeometry
					&& em.HasComponent<StartNodeGeometry>(e))
					em.SetComponentData(e, edgeSnap.StartNodeGeometry);

				if (edgeSnap.HasEndNodeGeometry
					&& em.HasComponent<EndNodeGeometry>(e))
					em.SetComponentData(e, edgeSnap.EndNodeGeometry);

				// Restore Upgraded (crosswalk flags etc.)
				if (edgeSnap.HasUpgraded)
				{
					if (em.HasComponent<Upgraded>(e))
						em.SetComponentData(e, edgeSnap.Upgraded);
					else
						em.AddComponentData(e, edgeSnap.Upgraded);
				}
				else if (em.HasComponent<Upgraded>(e))
				{
					// Edge didn't have Upgraded originally; remove it
					em.RemoveComponent<Upgraded>(e);
				}
			}
		}
	}

	/// <summary>
	/// Captures all modifiable state of a single SegmentEndData.
	/// Stores the bezier deltas for undo/redo.
	/// </summary>
	public struct SegmentEndSnapshot
	{
		public Entity SegmentEntity;
		public float3 Endpoint;
		public float3 ControlPoint;
		public float3 OriginalEndpoint;
		public float3 OriginalControlPoint;
		public bool ForceNodeLess;
		public bool FlushMedian;
		public bool ForceStraightEnd;

		public static SegmentEndSnapshot Capture(SegmentEndData segEnd)
		{
			return new SegmentEndSnapshot
			{
				SegmentEntity = segEnd.SegmentEntity,
				Endpoint = segEnd.Endpoint,
				ControlPoint = segEnd.ControlPoint,
				OriginalEndpoint = segEnd.OriginalEndpoint,
				OriginalControlPoint = segEnd.OriginalControlPoint,
				ForceNodeLess = segEnd.ForceNodeLess,
				FlushMedian = segEnd.FlushMedian,
				ForceStraightEnd = segEnd.ForceStraightEnd,
			};
		}

		public void Restore(SegmentEndData segEnd)
		{
			segEnd.Endpoint = Endpoint;
			segEnd.ControlPoint = ControlPoint;
			segEnd.OriginalEndpoint = OriginalEndpoint;
			segEnd.OriginalControlPoint = OriginalControlPoint;
			segEnd.ForceNodeLess = ForceNodeLess;
			segEnd.FlushMedian = FlushMedian;
			segEnd.ForceStraightEnd = ForceStraightEnd;
		}
	}

	/// <summary>
	/// Captures all modifiable state of a node and its segment ends.
	/// </summary>
	public struct NodeSnapshot
	{
		public Entity NodeEntity;
		public Mode Mode;
		public float Shift;
		public Entity FirstMainSegment;
		public Entity SecondMainSegment;
		public List<SegmentEndSnapshot> SegmentEnds;

		public static NodeSnapshot Capture(
			NodeData nodeData, List<SegmentEndData> segEnds)
		{
			var snapshot = new NodeSnapshot
			{
				NodeEntity = nodeData.NodeEntity,
				Mode = nodeData.Mode,
				Shift = nodeData.Shift,
				FirstMainSegment = nodeData.FirstMainSegmentEnd?.SegmentEntity
					?? Entity.Null,
				SecondMainSegment = nodeData.SecondMainSegmentEnd?.SegmentEntity
					?? Entity.Null,
				SegmentEnds = new List<SegmentEndSnapshot>(),
			};

			if (segEnds != null)
			{
				foreach (var segEnd in segEnds)
					snapshot.SegmentEnds.Add(SegmentEndSnapshot.Capture(segEnd));
			}

			return snapshot;
		}

		public void Restore(
			NodeData nodeData, List<SegmentEndData> segEnds)
		{
			nodeData.Mode = Mode;
			nodeData.Shift = Shift;

			if (segEnds != null)
			{
				foreach (var segEndSnap in SegmentEnds)
				{
					foreach (var segEnd in segEnds)
					{
						if (segEnd.SegmentEntity == segEndSnap.SegmentEntity)
						{
							segEndSnap.Restore(segEnd);
							break;
						}
					}
				}
			}

			// Restore main segment end references
			nodeData.FirstMainSegmentEnd = null;
			nodeData.SecondMainSegmentEnd = null;
			if (segEnds != null)
			{
				foreach (var segEnd in segEnds)
				{
					if (segEnd.SegmentEntity == FirstMainSegment)
						nodeData.FirstMainSegmentEnd = segEnd;
					if (segEnd.SegmentEntity == SecondMainSegment)
						nodeData.SecondMainSegmentEnd = segEnd;
				}
			}
		}
	}
}
