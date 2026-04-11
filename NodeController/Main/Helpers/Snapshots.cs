namespace NodeController.Main.Helpers {
	using System.Collections.Generic;
	using Game.Net;
	using Unity.Entities;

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

				if (edgeSnap.HasUpgraded)
				{
					if (em.HasComponent<Upgraded>(e))
						em.SetComponentData(e, edgeSnap.Upgraded);
					else
						em.AddComponentData(e, edgeSnap.Upgraded);
				}
				else if (em.HasComponent<Upgraded>(e))
				{
					em.RemoveComponent<Upgraded>(e);
				}
			}
		}
	}
}
