namespace NodeController.Main.Helpers {
	using System.Collections.Generic;
	using Game.Net;
	using Game.Prefabs;
	using Colossal.Mathematics;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Domain.Components;

	public class NodeControllerManager
	{
		private readonly EntityManager entityManager;
		private readonly Dictionary<Entity, NodeData> nodeDataMap = new();
		private readonly Dictionary<Entity, List<SegmentEndData>> segmentEndMap = new();
		private readonly Dictionary<Entity, NodeEcsSnapshot> originalEcsSnapshots = new();


		public IReadOnlyDictionary<Entity, NodeData> Nodes => nodeDataMap;

		public NodeControllerManager(EntityManager entityManager)
		{
			this.entityManager = entityManager;
		}

		public NodeData GetOrCreateNodeData(Entity nodeEntity)
		{
			if (nodeDataMap.TryGetValue(nodeEntity, out var existing))
				return existing;

			var nodeData = CreateNodeData(nodeEntity);
			nodeDataMap[nodeEntity] = nodeData;
			return nodeData;
		}

		public SegmentEndData GetOrCreateSegmentEndData(Entity segmentEntity, Entity nodeEntity)
		{
			if (!segmentEndMap.TryGetValue(nodeEntity, out var list))
			{
				list = new List<SegmentEndData>();
				segmentEndMap[nodeEntity] = list;
			}

			foreach (var existing in list)
			{
				if (existing.SegmentEntity == segmentEntity)
					return existing;
			}

			var nodeData = GetOrCreateNodeData(nodeEntity);
			var segEnd = new SegmentEndData(segmentEntity, nodeEntity)
			{
				NodeData = nodeData
			};
			segEnd.InitSides();
			list.Add(segEnd);
			return segEnd;
		}

		public void RemoveNode(Entity nodeEntity)
		{
			nodeDataMap.Remove(nodeEntity);
			segmentEndMap.Remove(nodeEntity);
			originalEcsSnapshots.Remove(nodeEntity);
		}

		public void CaptureOriginalEcs(Entity nodeEntity)
		{
			if (originalEcsSnapshots.ContainsKey(nodeEntity))
				return;

			originalEcsSnapshots[nodeEntity] =
				NodeEcsSnapshot.Capture(nodeEntity, entityManager);
		}

		public bool HasOriginalEcs(Entity nodeEntity)
		{
			return originalEcsSnapshots.ContainsKey(nodeEntity);
		}

		public NodeEcsSnapshot GetOriginalEcs(Entity nodeEntity)
		{
			return originalEcsSnapshots[nodeEntity];
		}

		public bool IsModified(Entity nodeEntity)
		{
			return nodeDataMap.ContainsKey(nodeEntity);
		}

		public List<SegmentEndData> GetSegmentEnds(Entity nodeEntity)
		{
			return segmentEndMap.TryGetValue(nodeEntity, out var list) ? list : null;
		}

		private NodeData CreateNodeData(Entity nodeEntity)
		{
			var position = float3.zero;
			if (entityManager.HasComponent<Game.Net.Node>(nodeEntity))
			{
				var node = entityManager.GetComponentData<Game.Net.Node>(nodeEntity);
				position = node.m_Position;
			}

			var nodeData = new NodeData(nodeEntity, position);

			var edgeCount = 0;
			bool hasRoad = false;
			bool isRoundabout = false;
			bool hasCrosswalk = false;

			if (entityManager.HasBuffer<ConnectedEdge>(nodeEntity))
			{
				var edges = entityManager.GetBuffer<ConnectedEdge>(nodeEntity);
				edgeCount = edges.Length;

				for (int i = 0; i < edges.Length; i++)
				{
					var edgeEntity = edges[i].m_Edge;

					if (entityManager.HasComponent<Composition>(edgeEntity))
					{
						var comp = entityManager.GetComponentData<Composition>(edgeEntity);

						if (entityManager.HasComponent<RoadComposition>(comp.m_Edge))
							hasRoad = true;

						if (entityManager.HasComponent<PathwayComposition>(comp.m_Edge))
							hasCrosswalk = true;

						var edge = entityManager.GetComponentData<Edge>(edgeEntity);
						bool isEnd = edge.m_End == nodeEntity;
						var nodeComp = isEnd ? comp.m_EndNode : comp.m_StartNode;
						if (entityManager.HasComponent<NetCompositionData>(nodeComp))
						{
							var ncd = entityManager
								.GetComponentData<NetCompositionData>(nodeComp);
							if ((ncd.m_Flags.m_General
								& CompositionFlags.General.Roundabout) != 0)
							{
								isRoundabout = true;
							}
						}
					}
				}
			}


			nodeData.IsEndNode = edgeCount == 1;
			nodeData.IsMiddleNode = edgeCount == 2;
			nodeData.IsTwoRoads = edgeCount == 2 && hasRoad;
			nodeData.IsJunction = edgeCount >= 3;
			nodeData.HasRoad = hasRoad;
			nodeData.AllowSetMainRoad = edgeCount >= 3;

			bool isBend = false;
			if (edgeCount == 2 && hasRoad)
			{
				isBend = IsBendNode(nodeEntity);
			}
			nodeData.IsBendNode = isBend;

			nodeData.StyleType = DetectNodeStyleType(
				edgeCount, isRoundabout, hasRoad, isBend, hasCrosswalk);

			return nodeData;
		}

		private static NodeStyleType DetectNodeStyleType(
			int edgeCount, bool isRoundabout, bool hasRoad,
			bool isBend, bool hasCrosswalk)
		{
			if (isRoundabout)
				return NodeStyleType.Custom;

			if (edgeCount == 1)
				return NodeStyleType.End;

			if (edgeCount == 2)
			{
				if (hasCrosswalk)
					return NodeStyleType.Crossing;
				return isBend ? NodeStyleType.Bend : NodeStyleType.Middle;
			}

			if (hasCrosswalk)
				return NodeStyleType.Crossing;

			return NodeStyleType.Custom;
		}

		private bool IsBendNode(Entity nodeEntity)
		{
			if (!entityManager.HasBuffer<ConnectedEdge>(nodeEntity))
				return false;

			var edges = entityManager.GetBuffer<ConnectedEdge>(nodeEntity);
			if (edges.Length != 2) return false;

			var dir0 = GetSegmentDirectionAtNode(edges[0].m_Edge, nodeEntity);
			var dir1 = GetSegmentDirectionAtNode(edges[1].m_Edge, nodeEntity);

			var dot = math.dot(
				math.normalizesafe(new float3(dir0.x, 0, dir0.z)),
				math.normalizesafe(new float3(dir1.x, 0, dir1.z)));
			return dot > -0.995f;
		}

		private float3 GetSegmentDirectionAtNode(
			Entity segEntity, Entity nodeEntity)
		{
			if (!entityManager.HasComponent<Curve>(segEntity)
				|| !entityManager.HasComponent<Edge>(segEntity))
				return new float3(0, 0, 1);

			var curve = entityManager.GetComponentData<Curve>(segEntity);
			var edge = entityManager.GetComponentData<Edge>(segEntity);
			var bezier = curve.m_Bezier;

			if (edge.m_Start == nodeEntity)
				return math.normalizesafe(bezier.b - bezier.a);
			else
				return math.normalizesafe(bezier.c - bezier.d);
		}

		public Bezier4x3 GetSegmentCurve(Entity segmentEntity)
		{
			if (entityManager.HasComponent<Curve>(segmentEntity))
			{
				var curve = entityManager.GetComponentData<Curve>(segmentEntity);
				return curve.m_Bezier;
			}
			return default;
		}

		public SegmentEndData GetOpposingSegmentEnd(SegmentEndData segEnd)
		{
			if (!entityManager.HasComponent<Edge>(segEnd.SegmentEntity))
				return null;

			var edge = entityManager.GetComponentData<Edge>(segEnd.SegmentEntity);
			var opposingNode = segEnd.NodeEntity == edge.m_Start
				? edge.m_End : edge.m_Start;

			if (!segmentEndMap.TryGetValue(opposingNode, out var opposingList))
				return null;

			foreach (var end in opposingList)
			{
				if (end.SegmentEntity == segEnd.SegmentEntity)
					return end;
			}

			return null;
		}

		public float GetOpposingOffset(SegmentEndData segEnd)
		{
			if (!entityManager.HasComponent<Edge>(segEnd.SegmentEntity))
				return -1f;

			var edge = entityManager.GetComponentData<Edge>(segEnd.SegmentEntity);
			var opposingNode = segEnd.NodeEntity == edge.m_Start
				? edge.m_End : edge.m_Start;

			if (!segmentEndMap.TryGetValue(opposingNode, out var opposingList))
				return -1f;

			foreach (var end in opposingList)
			{
				if (end.SegmentEntity == segEnd.SegmentEntity)
					return end.OffsetValue;
			}

			return -1f;
		}

		public float GetMaxAllowedOffset(SegmentEndData segEnd)
		{
			var opposing = GetOpposingOffset(segEnd);
			if (opposing < 0f) return segEnd.MaxOffset;
			const float clearance = 1f;
			var maxFromOpposing = segEnd.RawSegmentBezier.Length - opposing - clearance;
			return UnityEngine.Mathf.Min(segEnd.MaxOffset,
				UnityEngine.Mathf.Max(0f, maxFromOpposing));
		}

		public float GetSegmentHalfWidth(Entity segmentEntity)
		{
			if (entityManager.HasComponent<Composition>(segmentEntity))
			{
				if (entityManager.HasComponent<EdgeGeometry>(segmentEntity))
				{
					var edgeGeometry = entityManager.GetComponentData<EdgeGeometry>(segmentEntity);
					var start = edgeGeometry.m_Start;
					var leftDist = math.distance(start.m_Left.a, start.m_Right.a);
					return leftDist * 0.5f;
				}
			}
			return 8f;
		}

		public void InitializeSegmentEnd(SegmentEndData segEnd)
		{
			var curve = GetSegmentCurve(segEnd.SegmentEntity);
			var halfWidth = GetSegmentHalfWidth(segEnd.SegmentEntity);

			segEnd.HalfWidth = halfWidth;
			segEnd.Width = halfWidth * 2f;

			bool isStartEnd = IsStartEnd(segEnd.SegmentEntity, segEnd.NodeEntity);
			segEnd.IsStartNode = isStartEnd;

			if (!segEnd.HasBaseline)
			{
				float3 ecsEndpoint, ecsControlPoint;
				if (isStartEnd)
				{
					ecsEndpoint = curve.a;
					ecsControlPoint = curve.b;
				}
				else
				{
					ecsEndpoint = curve.d;
					ecsControlPoint = curve.c;
				}

				segEnd.OriginalEndpoint = ecsEndpoint;
				segEnd.OriginalControlPoint = ecsControlPoint;
				segEnd.Endpoint = ecsEndpoint;
				segEnd.ControlPoint = ecsControlPoint;
				segEnd.HasBaseline = true;
			}

			if (entityManager.HasComponent<EdgeGeometry>(segEnd.SegmentEntity))
			{
				var edgeGeo = entityManager.GetComponentData<EdgeGeometry>(
					segEnd.SegmentEntity);

				Segment half = isStartEnd ? edgeGeo.m_Start : edgeGeo.m_End;

				Bezier4x3 leftCurve, rightCurve;
				if (isStartEnd)
				{
					leftCurve = half.m_Left;
					rightCurve = half.m_Right;
				}
				else
				{
					leftCurve = MathUtils.Invert(half.m_Right);
					rightCurve = MathUtils.Invert(half.m_Left);
				}

				segEnd.LeftSide.SetTrajectory(new BezierTrajectory(leftCurve));
				segEnd.RightSide.SetTrajectory(new BezierTrajectory(rightCurve));
			}
			else
			{
				Bezier4x3 orientedCurve = isStartEnd
					? curve : MathUtils.Invert(curve);
				var trajectory = new BezierTrajectory(orientedCurve);
				segEnd.LeftSide.SetTrajectory(trajectory);
				segEnd.RightSide.SetTrajectory(trajectory);
			}

			Bezier4x3 rawBezier = isStartEnd
				? curve : MathUtils.Invert(curve);
			rawBezier.a = segEnd.OriginalEndpoint;
			rawBezier.b = segEnd.OriginalControlPoint;
			segEnd.RawSegmentBezier = new BezierTrajectory(rawBezier);

			var segDir = isStartEnd
				? math.normalizesafe(curve.b - curve.a)
				: math.normalizesafe(curve.c - curve.d);
			segEnd.AbsoluteAngle = math.atan2(segDir.x, segDir.z);

			segEnd.Weight = halfWidth * 2f;

			segEnd.IsRoad = false;
			segEnd.IsPath = false;
			segEnd.IsTrack = false;
			segEnd.IsTunnel = false;
			segEnd.IsDecoration = false;
			segEnd.IsNodeLessByDefault = false;
			if (entityManager.HasComponent<Composition>(segEnd.SegmentEntity))
			{
				var comp = entityManager.GetComponentData<Composition>(segEnd.SegmentEntity);
				segEnd.IsRoad = entityManager.HasComponent<RoadComposition>(comp.m_Edge);
				segEnd.IsPath = entityManager.HasComponent<PathwayComposition>(comp.m_Edge);
				var nodeComp = isStartEnd ? comp.m_StartNode : comp.m_EndNode;
				segEnd.IsNodeLessByDefault = nodeComp == Entity.Null
					|| !entityManager.HasComponent<NetCompositionData>(nodeComp);
			}
		}

		private bool IsStartEnd(Entity segmentEntity, Entity nodeEntity)
		{
			if (entityManager.HasComponent<Edge>(segmentEntity))
			{
				var edge = entityManager.GetComponentData<Edge>(segmentEntity);
				return edge.m_Start == nodeEntity;
			}
			return true;
		}

		public void RecalculateNode(Entity nodeEntity)
		{
			var segEnds = GetSegmentEnds(nodeEntity);
			if (segEnds == null || segEnds.Count == 0)
				return;

			var nodeData = GetOrCreateNodeData(nodeEntity);

			if (entityManager.HasComponent<Game.Net.Node>(nodeEntity))
				nodeData.Position = entityManager.GetComponentData<Game.Net.Node>(nodeEntity).m_Position;

			foreach (var segEnd in segEnds)
			{
				if (!segEnd.SkipInitialize)
					InitializeSegmentEnd(segEnd);
			}

			SegmentEndData.UpdateMinLimits(nodeData, segEnds);
			foreach (var segEnd in segEnds)
			{
				var opposingEnd = GetOpposingSegmentEnd(segEnd);
				SegmentEndData.UpdateMaxLimits(segEnd, opposingEnd);
			}

			foreach (var segEnd in segEnds)
			{
				segEnd.OpposingOffset = GetOpposingOffset(segEnd);

				segEnd.CalculateSegmentLimit();
				segEnd.CalculateOffset();
			}

			SegmentEndData autoFirst = null, autoSecond = null;
			foreach (var s in segEnds)
			{
				if (autoFirst == null || s.Weight > autoFirst.Weight)
				{
					autoSecond = autoFirst;
					autoFirst = s;
				}
				else if (autoSecond == null || s.Weight > autoSecond.Weight)
					autoSecond = s;
			}

			if (segEnds.Count >= 1)
			{
				var firstEnd = nodeData.FirstMainSegmentEnd != null
					&& segEnds.Contains(nodeData.FirstMainSegmentEnd)
					? nodeData.FirstMainSegmentEnd : autoFirst;
				nodeData.FirstMainSegmentEnd = firstEnd;

				firstEnd.LeftSide.CalculateMain();
				firstEnd.RightSide.CalculateMain();
			}

			if (segEnds.Count >= 2)
			{
				var secondEnd = nodeData.SecondMainSegmentEnd != null
					&& segEnds.Contains(nodeData.SecondMainSegmentEnd)
					&& nodeData.SecondMainSegmentEnd != nodeData.FirstMainSegmentEnd
					? nodeData.SecondMainSegmentEnd : autoSecond;
				if (secondEnd == nodeData.FirstMainSegmentEnd)
					secondEnd = autoSecond == nodeData.FirstMainSegmentEnd ? autoFirst : autoSecond;
				nodeData.SecondMainSegmentEnd = secondEnd;

				secondEnd.LeftSide.CalculateMain();
				secondEnd.RightSide.CalculateMain();

				if (nodeData.IsMiddleNode)
				{
					SegmentEndData.FixMiddle(
						nodeData.FirstMainSegmentEnd,
						nodeData.SecondMainSegmentEnd);
				}
			}

			var firstMain = nodeData.FirstMainSegmentEnd;
			var secondMain = nodeData.SecondMainSegmentEnd;
			if (segEnds.Count >= 2 && firstMain != null && secondMain != null)
			{
				var firstMainBezier = new BezierTrajectory(
					GetSegmentCurve(firstMain.SegmentEntity));
				var secondMainBezier = new BezierTrajectory(
					GetSegmentCurve(secondMain.SegmentEntity));
				foreach (var segEnd in segEnds)
				{
					if (segEnd == firstMain || segEnd == secondMain)
						continue;
					segEnd.LeftSide.CalculateNotMain(firstMainBezier, secondMainBezier);
					segEnd.RightSide.CalculateNotMain(firstMainBezier, secondMainBezier);
				}
			}

			foreach (var segEnd in segEnds)
			{
				segEnd.LeftSide.AfterCalculate();
				segEnd.RightSide.AfterCalculate();
				segEnd.AfterCalculate();
			}

			foreach (var segEnd in segEnds)
			{
				if (!segEnd.IsStartNode) continue;
				var opposingEnd = GetOpposingSegmentEnd(segEnd);
				if (opposingEnd != null)
					SegmentEndData.AfterCalculateStatic(segEnd, opposingEnd);
			}
		}
	}
}
