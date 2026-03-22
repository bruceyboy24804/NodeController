using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using NodeController.Domain.Common;
using Unity.Entities;
using Unity.Mathematics;

namespace NodeController.Main.Helpers
{
	/// <summary>
	/// Central manager that tracks modified nodes and segment ends.
	/// Reads game ECS state to build NodeData/SegmentEndData/SegmentSide structures,
	/// applies user modifications, and writes back modified geometry.
	/// </summary>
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

		/// <summary>
		/// Gets or creates NodeData for the given node entity.
		/// </summary>
		public NodeData GetOrCreateNodeData(Entity nodeEntity)
		{
			if (nodeDataMap.TryGetValue(nodeEntity, out var existing))
				return existing;

			var nodeData = CreateNodeData(nodeEntity);
			nodeDataMap[nodeEntity] = nodeData;
			return nodeData;
		}

		/// <summary>
		/// Gets or creates SegmentEndData for the given segment at a node.
		/// </summary>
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

		/// <summary>
		/// Removes all modification data for a node.
		/// </summary>
		public void RemoveNode(Entity nodeEntity)
		{
			nodeDataMap.Remove(nodeEntity);
			segmentEndMap.Remove(nodeEntity);
			originalEcsSnapshots.Remove(nodeEntity);
		}

		/// <summary>
		/// Captures the original ECS state of a node and its connected edges.
		/// Only captures once — subsequent calls for the same node are no-ops.
		/// </summary>
		public void CaptureOriginalEcs(Entity nodeEntity)
		{
			if (originalEcsSnapshots.ContainsKey(nodeEntity))
				return;

			originalEcsSnapshots[nodeEntity] =
				NodeEcsSnapshot.Capture(nodeEntity, entityManager);
		}

		/// <summary>
		/// Returns true if we have an original ECS snapshot for this node.
		/// </summary>
		public bool HasOriginalEcs(Entity nodeEntity)
		{
			return originalEcsSnapshots.ContainsKey(nodeEntity);
		}

		/// <summary>
		/// Gets the original ECS snapshot for this node.
		/// </summary>
		public NodeEcsSnapshot GetOriginalEcs(Entity nodeEntity)
		{
			return originalEcsSnapshots[nodeEntity];
		}

		/// <summary>
		/// Checks if a node has any modifications.
		/// </summary>
		public bool IsModified(Entity nodeEntity)
		{
			return nodeDataMap.ContainsKey(nodeEntity);
		}

		/// <summary>
		/// Gets all segment end data for a given node.
		/// </summary>
		public List<SegmentEndData> GetSegmentEnds(Entity nodeEntity)
		{
			return segmentEndMap.TryGetValue(nodeEntity, out var list) ? list : null;
		}

		/// <summary>
		/// Reads game ECS data and builds a NodeData instance.
		/// </summary>
		private NodeData CreateNodeData(Entity nodeEntity)
		{
			var position = float3.zero;
			if (entityManager.HasComponent<Game.Net.Node>(nodeEntity))
			{
				var node = entityManager.GetComponentData<Game.Net.Node>(nodeEntity);
				position = node.m_Position;
			}

			var nodeData = new NodeData(nodeEntity, position);

			// Determine node type by counting connected edges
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

						// Check if any connected edge has a road composition
						if (entityManager.HasComponent<RoadComposition>(comp.m_Edge))
							hasRoad = true;

						// Check if any connected edge is a pavement path
						if (entityManager.HasComponent<PathwayComposition>(comp.m_Edge))
							hasCrosswalk = true;

						// Detect roundabout from node composition flags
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

			// Detect bend: 2 roads where segments are not straight-through
			bool isBend = false;
			if (edgeCount == 2 && hasRoad)
			{
				isBend = IsBendNode(nodeEntity);
			}
			nodeData.IsBendNode = isBend;

			// Determine style type based on node geometry
			nodeData.StyleType = DetectNodeStyleType(
				edgeCount, isRoundabout, hasRoad, isBend, hasCrosswalk);

			return nodeData;
		}

		/// <summary>
		/// Determines the NodeStyleType based on edge count and flags.
		/// </summary>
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

			// 3+ edges: crossing if crosswalk present, otherwise Custom
			if (hasCrosswalk)
				return NodeStyleType.Crossing;

			return NodeStyleType.Custom;
		}

		/// <summary>
		/// Checks whether a 2-edge node is a bend (angled) vs straight-through.
		/// Uses the dot product of the two segment directions at the node.
		/// </summary>
		private bool IsBendNode(Entity nodeEntity)
		{
			if (!entityManager.HasBuffer<ConnectedEdge>(nodeEntity))
				return false;

			var edges = entityManager.GetBuffer<ConnectedEdge>(nodeEntity);
			if (edges.Length != 2) return false;

			var dir0 = GetSegmentDirectionAtNode(edges[0].m_Edge, nodeEntity);
			var dir1 = GetSegmentDirectionAtNode(edges[1].m_Edge, nodeEntity);

			// Segments point away from the node, so for a straight-through
			// road, the two directions are roughly opposite (dot ≈ -1).
			// If the dot product is above the threshold, it's a bend.
			var dot = math.dot(
				math.normalizesafe(new float3(dir0.x, 0, dir0.z)),
				math.normalizesafe(new float3(dir1.x, 0, dir1.z)));
			return dot > -0.995f;
		}

		/// <summary>
		/// Gets the tangent direction of a segment at the given node.
		/// Points away from the node.
		/// </summary>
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

		/// <summary>
		/// Reads the current bezier curve for a segment from game state.
		/// </summary>
		public Bezier4x3 GetSegmentCurve(Entity segmentEntity)
		{
			if (entityManager.HasComponent<Curve>(segmentEntity))
			{
				var curve = entityManager.GetComponentData<Curve>(segmentEntity);
				return curve.m_Bezier;
			}
			return default;
		}

		/// <summary>
		/// Reads the half-width for a segment from its prefab data.
		/// </summary>
		public float GetSegmentHalfWidth(Entity segmentEntity)
		{
			if (entityManager.HasComponent<Composition>(segmentEntity))
			{
				var composition = entityManager.GetComponentData<Composition>(segmentEntity);
				// Try to get width from edge geometry
				if (entityManager.HasComponent<EdgeGeometry>(segmentEntity))
				{
					var edgeGeometry = entityManager.GetComponentData<EdgeGeometry>(segmentEntity);
					var start = edgeGeometry.m_Start;
					var leftDist = math.distance(start.m_Left.a, start.m_Right.a);
					return leftDist * 0.5f;
				}
			}
			return 8f; // Default half-width
		}

		/// <summary>
		/// Initializes segment end data from the current game state curve.
		/// </summary>
		public void InitializeSegmentEnd(SegmentEndData segEnd)
		{
			var curve = GetSegmentCurve(segEnd.SegmentEntity);
			var halfWidth = GetSegmentHalfWidth(segEnd.SegmentEntity);

			segEnd.HalfWidth = halfWidth;
			segEnd.Width = halfWidth * 2f;

			// Determine if this end is at node A (start) or node D (end) of the curve
			bool isStartEnd = IsStartEnd(segEnd.SegmentEntity, segEnd.NodeEntity);
			segEnd.IsStartNode = isStartEnd;

			// Preserve existing bezier deltas through re-initialization.
			// The ECS Curve may still have our modifications baked in
			// (WriteCurveAndMark writes without Updated), so we subtract
			// the known delta to recover the true baseline.
			var savedEndDelta = segEnd.EndpointDelta;
			var savedCtrlDelta = segEnd.ControlPointDelta;

			// Read current ECS curve points (may include our modifications)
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

			// Compute true baseline by removing our known delta
			segEnd.OriginalEndpoint = ecsEndpoint - savedEndDelta;
			segEnd.OriginalControlPoint = ecsControlPoint - savedCtrlDelta;

			// Current modified position = ECS value (preserves modifications)
			segEnd.Endpoint = ecsEndpoint;
			segEnd.ControlPoint = ecsControlPoint;

			// Set up SegmentSide trajectories from EdgeGeometry left/right curves.
			// CS1 uses CalculateSegmentBeziers; CS2 reads EdgeGeometry directly.
			if (entityManager.HasComponent<EdgeGeometry>(segEnd.SegmentEntity))
			{
				var edgeGeo = entityManager.GetComponentData<EdgeGeometry>(
					segEnd.SegmentEntity);

				// Use the half nearest to our node
				Segment half = isStartEnd ? edgeGeo.m_Start : edgeGeo.m_End;

				// Orient curves so they point away from the node (start→far).
				// For start node: curve already goes a→d (away from node).
				// For end node: curve goes a→d (away from node in the End half),
				//   but we need to invert so the trajectory starts at the node.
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
				// Fallback: use center curve for both sides
				Bezier4x3 orientedCurve = isStartEnd
					? curve : MathUtils.Invert(curve);
				var trajectory = new BezierTrajectory(orientedCurve);
				segEnd.LeftSide.SetTrajectory(trajectory);
				segEnd.RightSide.SetTrajectory(trajectory);
			}

			// Center bezier oriented t=0 at node (used by CS1 calculation pipeline)
			Bezier4x3 rawBezier = isStartEnd
				? curve : MathUtils.Invert(curve);
			segEnd.RawSegmentBezier = new BezierTrajectory(rawBezier);
		}

		/// <summary>
		/// Checks if the segment's start node matches the given node entity.
		/// </summary>
		private bool IsStartEnd(Entity segmentEntity, Entity nodeEntity)
		{
			if (entityManager.HasComponent<Edge>(segmentEntity))
			{
				var edge = entityManager.GetComponentData<Edge>(segmentEntity);
				return edge.m_Start == nodeEntity;
			}
			return true;
		}

		/// <summary>
		/// Recalculates the modified geometry for all segment ends at a node.
		/// </summary>
		public void RecalculateNode(Entity nodeEntity)
		{
			var segEnds = GetSegmentEnds(nodeEntity);
			if (segEnds == null || segEnds.Count == 0)
				return;

			var nodeData = GetOrCreateNodeData(nodeEntity);

			// Phase 1: Initialize trajectories from game state
			// Skip for segment ends being actively dragged (SkipInitialize)
			// to prevent feedback loop: Curve write → GeometrySystem recalc
			// → stale EdgeGeometry re-read
			foreach (var segEnd in segEnds)
			{
				if (!segEnd.SkipInitialize)
					InitializeSegmentEnd(segEnd);
			}

			// Phase 2: Compute raw T values from offset/rotate modifications.
			// CalculateSegmentLimit sets min/max offset bounds from side extremes.
			// CalculateOffset converts OffsetValue → RawT on each side
			// (or resets to default when KeepDefaults is true).
			foreach (var segEnd in segEnds)
			{
				segEnd.CalculateSegmentLimit();
				segEnd.CalculateOffset();
			}

			// Phase 3: Calculate main sides
			if (segEnds.Count >= 1)
			{
				var firstEnd = segEnds[0];
				nodeData.FirstMainSegmentEnd = firstEnd;

				firstEnd.LeftSide.CalculateMain();
				firstEnd.RightSide.CalculateMain();
			}

			if (segEnds.Count >= 2)
			{
				var secondEnd = segEnds[1];
				nodeData.SecondMainSegmentEnd = secondEnd;

				secondEnd.LeftSide.CalculateMain();
				secondEnd.RightSide.CalculateMain();

				// Fix middle node alignment
				if (nodeData.IsMiddleNode)
				{
					SegmentSide.FixMiddle(
						segEnds[0].LeftSide, segEnds[1].LeftSide);
					SegmentSide.FixMiddle(
						segEnds[0].RightSide, segEnds[1].RightSide);
				}
			}

			// Phase 4: Calculate non-main sides and fix bends
			for (int i = 2; i < segEnds.Count; i++)
			{
				var segEnd = segEnds[i];
				if (segEnds.Count >= 2)
				{
					segEnd.LeftSide.CalculateNotMain(
						new BezierTrajectory(GetSegmentCurve(segEnds[0].SegmentEntity)),
						new BezierTrajectory(GetSegmentCurve(segEnds[1].SegmentEntity)));
					segEnd.RightSide.CalculateNotMain(
						new BezierTrajectory(GetSegmentCurve(segEnds[0].SegmentEntity)),
						new BezierTrajectory(GetSegmentCurve(segEnds[1].SegmentEntity)));
				}
			}

			// Phase 5: Commit calculations
			foreach (var segEnd in segEnds)
			{
				segEnd.LeftSide.AfterCalculate();
				segEnd.RightSide.AfterCalculate();
			}
		}
	}
}
