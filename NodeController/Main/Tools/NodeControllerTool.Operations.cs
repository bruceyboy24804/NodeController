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
			if (_selectedNode == Entity.Null) return;

			var segEnds = _manager.GetSegmentEnds(_selectedNode);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				segEnd.Endpoint = segEnd.OriginalEndpoint;
				segEnd.ControlPoint = segEnd.OriginalControlPoint;
				segEnd.RawOffsetValue = 0f;
				segEnd.RawShiftValue  = 0f;
				segEnd.RawRotateValue = 0f;
				segEnd.KeepDefaults   = true;
				segEnd.ForceNodeLess = false;
				segEnd.FlushMedian = false;
				segEnd.ForceStraightEnd = false;
				segEnd.Stretch = 1f;
				segEnd.Twist = 0f;
				segEnd.SlopeAngle = 0f;
				segEnd.CrosswalkMode = Domain.Common.CrosswalkMode.Default;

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

			var nodeData = _manager.GetOrCreateNodeData(_selectedNode);
			nodeData.Shift = 0f;

			_manager.RecalculateNode(_selectedNode);
			SyncAllSegmentEndsToEcs(_selectedNode);
		}

		/// <summary>
		/// Writes the stored <see cref="Domain.Common.SegmentEndData.OriginalEndpoint"/> /
		/// <see cref="Domain.Common.SegmentEndData.OriginalControlPoint"/> back into the
		/// ECS <see cref="Game.Net.Curve"/> components for every segment connected to
		/// <paramref name="nodeEntity"/>.
		/// Returns <c>true</c> if at least one segment was restored this way;
		/// <c>false</c> when no stored originals exist (fresh road, never saved).
		/// </summary>
		private bool RestoreOriginalCurvesToEcs(Entity nodeEntity)
		{
			var segEnds = _manager.GetSegmentEnds(nodeEntity);
			if (segEnds == null || segEnds.Count == 0) return false;

			bool anyRestored = false;
			foreach (var seg in segEnds)
			{
				// Only restore if we have a valid stored original (non-zero position).
				if (Unity.Mathematics.math.lengthsq(seg.OriginalEndpoint) <= 0f) continue;

				if (!EntityManager.HasComponent<Game.Net.Curve>(seg.SegmentEntity)) continue;

				var curve = EntityManager.GetComponentData<Game.Net.Curve>(seg.SegmentEntity);
				if (seg.IsStartNode)
				{
					curve.m_Bezier.a = seg.OriginalEndpoint;
					curve.m_Bezier.b = seg.OriginalControlPoint;
				}
				else
				{
					curve.m_Bezier.d = seg.OriginalEndpoint;
					curve.m_Bezier.c = seg.OriginalControlPoint;
				}
				WriteCurveAll(seg, curve.m_Bezier);
				anyRestored = true;
			}
			return anyRestored;
		}

		public void ResetToDefault()
		{
			if (_selectedNode == Entity.Null) return;

			RemoveStretchComponents(_selectedNode);
			ClearCornerOffsets(_selectedNode);

			// Prefer restoring from the stored OriginalEndpoint/OriginalControlPoint
			// (correct even after save/load). Fall back to the ECS snapshot only when
			// no persisted originals are available (fresh road, never saved).
			bool restoredFromOriginals = RestoreOriginalCurvesToEcs(_selectedNode);
			if (!restoredFromOriginals && _manager.HasOriginalEcs(_selectedNode))
			{
				var ecsSnap = _manager.GetOriginalEcs(_selectedNode);
				ecsSnap.Restore(EntityManager);
			}

			// Remove persisted serialization components so the reset survives save/load
			if (EntityManager.HasComponent<Domain.Components.NcNodeData>(_selectedNode))
				EntityManager.RemoveComponent<Domain.Components.NcNodeData>(_selectedNode);
			if (EntityManager.HasBuffer<Domain.Components.NcSegmentEndData>(_selectedNode))
				EntityManager.RemoveComponent<Domain.Components.NcSegmentEndData>(_selectedNode);

			// Suppress the next PersistNodeToECS call so deselect/stop doesn't re-save defaults
			_mSuppressPersist = true;

			_manager.RemoveNode(_selectedNode);

			MarkEdgeAndNodeUpdated(_selectedNode);

			_manager.GetOrCreateNodeData(_selectedNode);

			_manager.CaptureOriginalEcs(_selectedNode);

			var edgeIter = CreateEdgeIterator(_selectedNode);
			EdgeIteratorValue iterVal;
			while (edgeIter.GetNext(out iterVal))
			{
				var segEnd = _manager.GetOrCreateSegmentEndData(
					iterVal.m_Edge, _selectedNode);
				_manager.InitializeSegmentEnd(segEnd);
				segEnd.CrosswalkMode = ReadCrosswalkFromEcs(segEnd);
			}

			_manager.RecalculateNode(_selectedNode);

			SetMode(ToolModeType.Edit);
		}

		/// <summary>Clears corner offsets at this node, keeping those at each edge's other end.</summary>
		private void ClearCornerOffsets(Entity nodeEntity)
		{
			var edgeIter = CreateEdgeIterator(nodeEntity);
			EdgeIteratorValue iterVal;
			while (edgeIter.GetNext(out iterVal))
			{
				ClearCornerOffset(iterVal.m_Edge, iterVal.m_End);
			}
		}

		private void ClearCornerOffset(Entity edge, bool isEnd)
		{
			if (!EntityManager.HasComponent<Domain.Components.NcCornerOffset>(edge)) return;

			var offset = EntityManager.GetComponentData<Domain.Components.NcCornerOffset>(edge);
			if (isEnd)
			{
				offset.EndLeft = default;
				offset.EndRight = default;
				offset.EndLeftSlide = 0f;
				offset.EndRightSlide = 0f;
			}
			else
			{
				offset.StartLeft = default;
				offset.StartRight = default;
				offset.StartLeftSlide = 0f;
				offset.StartRightSlide = 0f;
			}

			if (offset.IsZero)
				EntityManager.RemoveComponent<Domain.Components.NcCornerOffset>(edge);
			else
				EntityManager.SetComponentData(edge, offset);
		}

		public void ResetSegmentEnd(Entity segmentEntity)
		{
			if (_selectedNode == Entity.Null) return;

			var segEnd = _manager
				.GetOrCreateSegmentEndData(segmentEntity, _selectedNode);
			segEnd.Endpoint = segEnd.OriginalEndpoint;
			segEnd.ControlPoint = segEnd.OriginalControlPoint;
			segEnd.RawOffsetValue = 0f;
			segEnd.RawShiftValue  = 0f;
			segEnd.RawRotateValue = 0f;
			segEnd.KeepDefaults   = true;
			segEnd.ForceNodeLess = false;
			segEnd.FlushMedian = false;
			segEnd.ForceStraightEnd = false;
			segEnd.Stretch = 1f;
			segEnd.Twist = 0f;
			segEnd.CrosswalkMode = CrosswalkMode.Default;

			ClearCornerOffset(segmentEntity, !segEnd.IsStartNode);

			// Reset stretch component for this edge only
			WriteStretch(segEnd);
			ApplyCrosswalkToEcs(segEnd);

			WriteCurveAndMark(segEnd);
		}

		public void SyncAllSegmentEndsToEcs(Entity nodeEntity)
		{
			var segEnds = _manager.GetSegmentEnds(nodeEntity);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				segEnd.UpdateBezierFromSides();
				WriteCurve(segEnd);
				WriteStretch(segEnd);
			}

			MarkEdgeAndNodeUpdated(nodeEntity);
		}


		public void MakeStraightAll()
		{
			if (_selectedNode == Entity.Null) return;
			var segEnds = _manager.GetSegmentEnds(_selectedNode);
			if (segEnds == null) return;

			float targetAngle = Mod.MSetting.StraightenAngle;

			if (Mod.MSetting.StraightenMode == StraightenMode.NodeAngle)
			{
				// Compute the average outgoing tangent direction of all segment ends
				// at this node, then compute the angle each segment end deviates from
				// that average — target that deviation as the "straight" angle.
				var avgDir = Unity.Mathematics.float3.zero;
				foreach (var se in segEnds)
				{
					if (!EntityManager.HasComponent<Curve>(se.SegmentEntity)) continue;
					var bezier = EntityManager.GetComponentData<Curve>(se.SegmentEntity).m_Bezier;
					var dir = se.IsStartNode
						? Unity.Mathematics.math.normalizesafe(bezier.b - bezier.a)
						: Unity.Mathematics.math.normalizesafe(bezier.c - bezier.d);
					dir.y = 0;
					avgDir += Unity.Mathematics.math.normalizesafe(dir);
				}
				avgDir = Unity.Mathematics.math.normalizesafe(avgDir);
				var avgPerp = new Unity.Mathematics.float3(-avgDir.z, 0f, avgDir.x);

				foreach (var segEnd in segEnds)
				{
					if (!EntityManager.HasComponent<Curve>(segEnd.SegmentEntity)) continue;
					var bezier = EntityManager.GetComponentData<Curve>(segEnd.SegmentEntity).m_Bezier;
					var dir = segEnd.IsStartNode
						? Unity.Mathematics.math.normalizesafe(bezier.b - bezier.a)
						: Unity.Mathematics.math.normalizesafe(bezier.c - bezier.d);
					dir.y = 0;
					dir = Unity.Mathematics.math.normalizesafe(dir);
					// Signed angle from avgPerp to this segment's perp (cross-product z component)
					var segPerp = new Unity.Mathematics.float3(-dir.z, 0f, dir.x);
					float cross = avgPerp.x * segPerp.z - avgPerp.z * segPerp.x;
					float dot   = avgPerp.x * segPerp.x + avgPerp.z * segPerp.z;
					float angle = Unity.Mathematics.math.degrees(Unity.Mathematics.math.atan2(cross, dot));
					segEnd.MakeStraight(targetAngle + angle);
				}
			}
			else
			{
				foreach (var segEnd in segEnds)
					segEnd.MakeStraight(targetAngle);
			}

			_manager.RecalculateNode(_selectedNode);
			SyncAllSegmentEndsToEcs(_selectedNode);
		}

		// ----------------------------------------------------------------
		// Shift corridor operations
		// ----------------------------------------------------------------

		public void CalculateShiftByNearby()
			=> CalculateCorridorValue(
				s => GetGeometricShift(s),
				(s, v) => ApplyShiftToSegEnd(s, v),
				maxHops: 1,
				perNodeAction: null);

		public void CalculateShiftByIntersections()
			=> CalculateCorridorValue(
				s => GetGeometricShift(s),
				(s, v) => ApplyShiftToSegEnd(s, v),
				maxHops: int.MaxValue,
				perNodeAction: null);

		public void SetShiftBetweenIntersections()
			=> SetCorridorBetweenIntersections(
				s => GetGeometricShift(s),
				(s, v) => ApplyShiftToSegEnd(s, v),
				perNodeAction: null);

		// ----------------------------------------------------------------
		// Twist corridor operations
		// ----------------------------------------------------------------

		public void CalculateTwistByNearby()
			=> CalculateCorridorValue(
				s => s.Twist,
				(s, v) => s.Twist = v,
				maxHops: 1,
				perNodeAction: n => { _manager.RecalculateNode(n); SyncAllSegmentEndsToEcs(n); });

		public void CalculateTwistByIntersections()
			=> CalculateCorridorValue(
				s => s.Twist,
				(s, v) => s.Twist = v,
				maxHops: int.MaxValue,
				perNodeAction: n => { _manager.RecalculateNode(n); SyncAllSegmentEndsToEcs(n); });

		public void SetTwistBetweenIntersections()
			=> SetCorridorBetweenIntersections(
				s => s.Twist,
				(s, v) => s.Twist = v,
				perNodeAction: n => { _manager.RecalculateNode(n); SyncAllSegmentEndsToEcs(n); });

		// ----------------------------------------------------------------
		// Corridor helpers
		// ----------------------------------------------------------------

		/// <summary>
		/// Walks along the main road in both directions up to <paramref name="maxHops"/>
		/// intersections. Reads the value of the end segment ends at each discovered
		/// boundary node and linearly interpolates the value across all intermediate
		/// nodes, updating both segment end entries of every node along the corridor.
		/// </summary>
		private void CalculateCorridorValue(
			System.Func<SegmentEndData, float>   getter,
			System.Action<SegmentEndData, float> setter,
			int maxHops,
			System.Action<Entity> perNodeAction)
		{
			if (_selectedNode == Entity.Null) return;
			var nodeData = _manager.GetOrCreateNodeData(_selectedNode);
			if (!nodeData.IsTwoRoads) return;

			if (!GetCorridorNodes(maxHops, out var nodes, out var segments)) return;

			// Read boundary values (the already-set values at the outermost nodes)
			float startValue = ReadCorridorEndValue(nodes[0],       segments[0],           getter, isFirst: true);
			float endValue   = ReadCorridorEndValue(nodes[^1], segments[^1], getter, isFirst: false);

			SetCorridorValues(nodes, segments, startValue, endValue,
				includeEnds: false, setter, perNodeAction);

			FinalizeCorridorNodes(nodes, perNodeAction);
		}

		/// <summary>
		/// Reads the value from the selected node's first main segment end,
		/// negates it, and distributes that value uniformly across the full corridor.
		/// </summary>
		private void SetCorridorBetweenIntersections(
			System.Func<SegmentEndData, float>   segGetter,
			System.Action<SegmentEndData, float> setter,
			System.Action<Entity> perNodeAction)
		{
			if (_selectedNode == Entity.Null) return;
			var nodeData = _manager.GetOrCreateNodeData(_selectedNode);
			if (!nodeData.IsTwoRoads) return;

			// Ensure the selected node is initialized so we can read its segment ends.
			EnsureNodeInitialized(_selectedNode);

			// Read the value from whichever main segment end is available.
			var refSegEnd = nodeData.FirstMainSegmentEnd
				?? nodeData.SecondMainSegmentEnd
				?? _manager.GetSegmentEnds(_selectedNode)?[0];
			if (refSegEnd == null) return;

			if (!GetCorridorNodes(int.MaxValue, out var nodes, out var segments)) return;

			float value = -segGetter(refSegEnd);
			SetCorridorValues(nodes, segments, value, value,
				includeEnds: true, setter, perNodeAction);

			FinalizeCorridorNodes(nodes, perNodeAction);
		}

		/// <summary>
		/// Builds the ordered list of nodes along the main road corridor.
		/// Returns false if the corridor cannot be determined.
		/// </summary>
		private bool GetCorridorNodes(int maxHops,
			out System.Collections.Generic.List<Entity> nodes,
			out System.Collections.Generic.List<Entity> segments)
		{
			nodes    = new System.Collections.Generic.List<Entity>();
			segments = new System.Collections.Generic.List<Entity>();

			var nodeData = _manager.GetOrCreateNodeData(_selectedNode);
			var firstSeg  = nodeData.FirstMainSegmentEnd?.SegmentEntity  ?? Entity.Null;
			var secondSeg = nodeData.SecondMainSegmentEnd?.SegmentEntity ?? Entity.Null;
			if (firstSeg == Entity.Null || secondSeg == Entity.Null) return false;

			// Walk backward (toward firstSeg direction) then forward (toward secondSeg)
			var backward = WalkCorridor(_selectedNode, firstSeg,  maxHops);
			var forward  = WalkCorridor(_selectedNode, secondSeg, maxHops);

			// backward is [furthestNode ... prevNode, selectedNode], reverse it
			backward.Reverse();

			// Stitch: backward nodes + selected + forward nodes
			// The segment connecting backward[^1] → selectedNode is firstSeg (or the
			// last walk segment).  We rebuild the flat segment list accordingly.
			nodes.AddRange(backward);
			nodes.Add(_selectedNode);
			nodes.AddRange(forward);

			// Build the segment list (one shorter than nodes)
			for (int i = 0; i < nodes.Count - 1; i++)
			{
				var seg = FindSharedSegment(nodes[i], nodes[i + 1]);
				if (seg == Entity.Null) return false;
				segments.Add(seg);
			}

			return nodes.Count >= 2 && segments.Count == nodes.Count - 1;
		}

		/// <summary>
		/// Walks the two-road corridor from <paramref name="startNode"/> along
		/// <paramref name="entrySegment"/>, stopping when the road forks (junction)
		/// or after <paramref name="maxHops"/> steps.
		/// Returns the visited nodes in order (not including startNode itself).
		/// </summary>
		private System.Collections.Generic.List<Entity> WalkCorridor(
			Entity startNode, Entity entrySegment, int maxHops)
		{
			var result  = new System.Collections.Generic.List<Entity>();
			var visited = new System.Collections.Generic.HashSet<Entity> { startNode };
			var prevNode       = startNode;
			var currentSegment = entrySegment;

			for (int hops = 0; hops < maxHops; hops++)
			{
				if (!EntityManager.HasComponent<Edge>(currentSegment)) break;
				var edge = EntityManager.GetComponentData<Edge>(currentSegment);
				var nextNode = edge.m_Start == prevNode ? edge.m_End : edge.m_Start;

				// Circular road — would loop forever without this guard
				if (!visited.Add(nextNode)) break;

				result.Add(nextNode);

				// Stop if it's a junction (not a two-road pass-through)
				var nextNodeData = _manager.GetOrCreateNodeData(nextNode);
				if (!nextNodeData.IsTwoRoads) break;

				// Find the continuing main-road segment at nextNode
				var nextSeg = FindOtherMainSegment(nextNode, currentSegment);
				if (nextSeg == Entity.Null) break;

				prevNode       = nextNode;
				currentSegment = nextSeg;
			}

			return result;
		}

		/// <summary>
		/// Finds the "other" main-road segment at a two-road node
		/// that is not <paramref name="incomingSegment"/>.
		/// </summary>
		private Entity FindOtherMainSegment(Entity nodeEntity, Entity incomingSegment)
		{
			// Prefer using NodeData's known main segment ends so we stay on the main road.
			var nodeData = _manager.GetOrCreateNodeData(nodeEntity);
			if (nodeData != null)
			{
				var first  = nodeData.FirstMainSegmentEnd?.SegmentEntity  ?? Entity.Null;
				var second = nodeData.SecondMainSegmentEnd?.SegmentEntity ?? Entity.Null;
				if (first  != Entity.Null && first  != incomingSegment) return first;
				if (second != Entity.Null && second != incomingSegment) return second;
			}
			// Fallback: any connected edge that isn't the incoming one
			if (!EntityManager.HasBuffer<ConnectedEdge>(nodeEntity)) return Entity.Null;
			var edges = EntityManager.GetBuffer<ConnectedEdge>(nodeEntity);
			foreach (var edgeBuf in edges)
			{
				if (edgeBuf.m_Edge != incomingSegment
				    && EntityManager.HasComponent<Edge>(edgeBuf.m_Edge))
					return edgeBuf.m_Edge;
			}
			return Entity.Null;
		}

		/// <summary>
		/// Returns the segment entity shared between two adjacent nodes.
		/// </summary>
		private Entity FindSharedSegment(Entity nodeA, Entity nodeB)
		{
			if (!EntityManager.HasBuffer<ConnectedEdge>(nodeA)) return Entity.Null;
			var edges = EntityManager.GetBuffer<ConnectedEdge>(nodeA);
			foreach (var edgeBuf in edges)
			{
				var seg = edgeBuf.m_Edge;
				if (!EntityManager.HasComponent<Edge>(seg)) continue;
				var edge = EntityManager.GetComponentData<Edge>(seg);
				if ((edge.m_Start == nodeA && edge.m_End == nodeB)
				 || (edge.m_Start == nodeB && edge.m_End == nodeA))
					return seg;
			}
			return Entity.Null;
		}

		private float ReadCorridorEndValue(
			Entity nodeEntity, Entity segmentEntity,
			System.Func<SegmentEndData, float> getter,
			bool isFirst)
		{
			var segEnd = _manager.GetSegmentEnds(nodeEntity)
				?.Find(s => s.SegmentEntity == segmentEntity);
			if (segEnd != null) return getter(segEnd);
			return 0f;
		}

		/// <summary>
		/// Linearly interpolates startValue→endValue across all corridor nodes and
		/// sets both segment-end entries of each intermediate node.
		/// </summary>
		private void SetCorridorValues(
			System.Collections.Generic.List<Entity> nodes,
			System.Collections.Generic.List<Entity> segments,
			float startValue,
			float endValue,
			bool includeEnds,
			System.Action<SegmentEndData, float> setter,
			System.Action<Entity> perNodeAction)
		{
			// Pre-calculate cumulative lengths so we can lerp by real distance
			var lengths = new float[segments.Count];
			float totalLength = 0f;
			for (int i = 0; i < segments.Count; i++)
			{
				var seg = segments[i];
				float len = 1f;
				if (EntityManager.HasComponent<Curve>(seg))
				{
					var bezier = EntityManager.GetComponentData<Curve>(seg).m_Bezier;
					len = BezierArcLength(bezier);
					if (len < 0.001f) len = 1f;
				}
				lengths[i] = len;
				totalLength += len;
			}

			float cumulative = 0f;
			for (int i = 0; i < nodes.Count; i++)
			{
				var nodeEntity = nodes[i];

				// Ensure this node's segment ends are initialized even if it was never
				// manually selected by the user (corridor nodes are often unvisited).
				EnsureNodeInitialized(nodeEntity);

				if (i == 0)
				{
					if (includeEnds)
					{
						var segEnd = _manager.GetSegmentEnds(nodeEntity)
							?.Find(s => s.SegmentEntity == segments[0]);
						if (segEnd != null) setter(segEnd, startValue);
					}
					continue;
				}

				if (i == nodes.Count - 1)
				{
					if (includeEnds)
					{
						var segEnd = _manager.GetSegmentEnds(nodeEntity)
							?.Find(s => s.SegmentEntity == segments[^1]);
						if (segEnd != null) setter(segEnd, -endValue);
					}
					continue;
				}

				cumulative += lengths[i - 1];
				float t     = totalLength > 0f ? cumulative / totalLength : 0.5f;
				float value = math.lerp(startValue, endValue, t);

				// Each intermediate node has two segment ends: set both
				var prevSeg = segments[i - 1];
				var nextSeg = segments[i];

				var segEnds = _manager.GetSegmentEnds(nodeEntity);
				if (segEnds != null)
				{
					foreach (var se in segEnds)
					{
						if (se.SegmentEntity == prevSeg) setter(se, -value);
						else if (se.SegmentEntity == nextSeg) setter(se,  value);
					}
				}

				// Apply per-node finalization (e.g. RecalculateNode for twist; null for shift).
				perNodeAction?.Invoke(nodeEntity);
			}
		}

		private void FinalizeCorridorNodes(
			System.Collections.Generic.List<Entity> nodes,
			System.Action<Entity> perNodeAction)
		{
			// Intermediate nodes are already finalized inline.
			// Only the boundary nodes (first/last) still need finalization.
			if (nodes.Count == 0) return;
			var boundaries = new[] { nodes[0], nodes[^1] };
			foreach (var n in boundaries)
				perNodeAction?.Invoke(n);
		}

		/// <summary>
		/// Ensures a corridor node's segment ends are loaded into NC's data map,
		/// even if the user has never manually selected it.
		/// Safe to call multiple times — skips nodes already initialized.
		/// </summary>
		private void EnsureNodeInitialized(Entity nodeEntity)
		{
			if (_manager.GetSegmentEnds(nodeEntity) != null) return;

			_manager.CaptureOriginalEcs(nodeEntity);

			var edgeIter = CreateEdgeIterator(nodeEntity);
			EdgeIteratorValue iterVal;
			while (edgeIter.GetNext(out iterVal))
			{
				var segEnd = _manager.GetOrCreateSegmentEndData(iterVal.m_Edge, nodeEntity);
				_manager.InitializeSegmentEnd(segEnd);
			}

			_manager.RecalculateNode(nodeEntity);
		}

		/// <summary>
		/// Reads the current lateral shift from geometry (EndpointDelta · perp),
		/// matching exactly what the UI displays. Unlike <c>seg.Shift</c> (which
		/// is only set by corridor operations), this works even when the user set
		/// the shift via the normal slider.
		/// </summary>
		private float GetGeometricShift(SegmentEndData seg)
		{
			if (!EntityManager.HasComponent<Curve>(seg.SegmentEntity)) return 0f;

			float3 origTangent = math.normalizesafe(
				seg.OriginalControlPoint - seg.OriginalEndpoint);
			origTangent.y = 0;
			origTangent = math.normalizesafe(origTangent);
			float3 perp = new float3(-origTangent.z, 0, origTangent.x);
			return math.dot(seg.EndpointDelta, perp);
		}

		/// <summary>
		/// Applies a lateral shift to a segment end by directly setting
		/// <see cref="SegmentEndData.Endpoint"/> and
		/// <see cref="SegmentEndData.ControlPoint"/>, then writing the result
		/// to ECS. Mirrors <c>NCUISystem.SetShift</c> so the geometry actually
		/// moves instead of just storing the float value.
		/// </summary>
		private void ApplyShiftToSegEnd(SegmentEndData seg, float value)
		{
			seg.Shift = value;

			if (!EntityManager.HasComponent<Curve>(seg.SegmentEntity)) return;

			var bezier = EntityManager.GetComponentData<Curve>(seg.SegmentEntity).m_Bezier;

			float3 tangent = seg.IsStartNode
				? math.normalizesafe(bezier.b - bezier.a)
				: math.normalizesafe(bezier.c - bezier.d);
			tangent.y = 0;
			tangent = math.normalizesafe(tangent);
			float3 perp = new float3(-tangent.z, 0, tangent.x);

			float currentOffset = math.dot(seg.EndpointDelta, tangent);
			float3 newDelta = new float3(
				tangent.x * currentOffset + perp.x * value,
				0,
				tangent.z * currentOffset + perp.z * value);
			seg.Endpoint = seg.OriginalEndpoint + newDelta;
			seg.ControlPoint = seg.OriginalControlPoint + perp * value;

			WriteCurveAndMark(seg);
		}

		/// <summary>
		/// Computes the arc length of a cubic Bezier curve using 5-point
		/// Gauss-Legendre quadrature — the same approach used by Mac's
		/// CS1 BezierTrajectory.Length.
		/// </summary>
		private static float BezierArcLength(Colossal.Mathematics.Bezier4x3 b)
		{
			// 5-point Gauss-Legendre nodes and weights on [0,1]
			// t_i = (1 + x_i) / 2,  w_i = w_i / 2
			// x: 0, ±0.538469310, ±0.90617985
			// w: 0.568889,        0.478629,     0.236927
			const float t1 = 0.5f;
			const float t2 = 0.2307653449f; // (1 - 0.538469310) / 2
			const float t3 = 0.7692346551f; // (1 + 0.538469310) / 2
			const float t4 = 0.0469100770f; // (1 - 0.90617985)  / 2
			const float t5 = 0.9530899230f; // (1 + 0.90617985)  / 2

			const float w1 = 0.2844444f;   // 0.568889 / 2
			const float w2 = 0.2393143f;   // 0.478629 / 2
			const float w3 = 0.1184634f;   // 0.236927 / 2

			return (w1 * BezierSpeed(b, t1)
			      + w2 * (BezierSpeed(b, t2) + BezierSpeed(b, t3))
			      + w3 * (BezierSpeed(b, t4) + BezierSpeed(b, t5)));
		}

		// Returns |B'(t)| — the speed (derivative magnitude) of the bezier at t
		private static float BezierSpeed(Colossal.Mathematics.Bezier4x3 b, float t)
		{
			float s = 1f - t;
			// Cubic bezier derivative: 3[(1-t)^2(P1-P0) + 2t(1-t)(P2-P1) + t^2(P3-P2)]
			float3 deriv = 3f * (s * s * (b.b - b.a)
			             + 2f * s * t * (b.c - b.b)
			             +      t * t * (b.d - b.c));
			return math.length(deriv);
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


		// ----------------------------------------------------------------
		// Corridor button hover highlight
		// ----------------------------------------------------------------

		/// <summary>Set by UI when the user hovers a corridor menu button.
		/// Value matches the trigger name: "calculateShiftByNearby", etc.
		/// Null/empty when no button is hovered.</summary>
		public string HoveredCorridorButton { get; set; }

		/// <summary>Returns two lists of world positions for corridor hover highlight:
		/// sourcePositions = boundary nodes being read from (filled circle),
		/// targetPositions = intermediate nodes that will be written (outline only).</summary>
		public void GetCorridorNodePositions(string buttonName,
			out System.Collections.Generic.List<float3> sourcePositions,
			out System.Collections.Generic.List<float3> targetPositions)
		{
			sourcePositions = new System.Collections.Generic.List<float3>();
			targetPositions = new System.Collections.Generic.List<float3>();
			if (_selectedNode == Entity.Null || string.IsNullOrEmpty(buttonName)) return;

			var nodeData = _manager.GetOrCreateNodeData(_selectedNode);
			if (nodeData == null || !nodeData.IsTwoRoads) return;

			bool isNearby = buttonName == "calculateShiftByNearby"
			             || buttonName == "calculateTwistByNearby";
			int maxHops = isNearby ? 1 : int.MaxValue;

			if (!GetCorridorNodes(maxHops, out var nodes, out _)) return;

			float3 NodePos(Entity e) =>
				EntityManager.HasComponent<Game.Net.Node>(e)
					? EntityManager.GetComponentData<Game.Net.Node>(e).m_Position
					: float3.zero;

			if (isNearby)
			{
				// Boundary nodes (first + last) = sources (filled) — used to read from
				if (nodes.Count > 0) sourcePositions.Add(NodePos(nodes[0]));
				if (nodes.Count > 1) sourcePositions.Add(NodePos(nodes[^1]));
				// Intermediate nodes = targets (outline only) — will be written to
				for (int i = 1; i < nodes.Count - 1; i++)
					targetPositions.Add(NodePos(nodes[i]));
			}
			else
			{
				// Boundary nodes = sources (filled)
				if (nodes.Count > 0) sourcePositions.Add(NodePos(nodes[0]));
				if (nodes.Count > 1) sourcePositions.Add(NodePos(nodes[^1]));
				// All intermediate nodes = targets (outline only)
				for (int i = 1; i < nodes.Count - 1; i++)
					targetPositions.Add(NodePos(nodes[i]));
			}
		}

		public void EnqueueOverlays(Rendering.NcOverlayRenderSystem renderer)
		{
			if (_currentMode == null) return;

			// Draw corridor preview circles when a menu button is hovered
			if (!string.IsNullOrEmpty(HoveredCorridorButton))
			{
				GetCorridorNodePositions(HoveredCorridorButton,
					out var sourcePositions, out var targetPositions);

				// Draw bezier curves along actual road geometry for each corridor segment
				bool isNearby = HoveredCorridorButton == "calculateShiftByNearby"
				             || HoveredCorridorButton == "calculateTwistByNearby";
				int maxHops = isNearby ? 1 : int.MaxValue;
				var lineColor = new UnityEngine.Color(1f, 0.8f, 0f, 0.6f);

				if (GetCorridorNodes(maxHops, out var corridorNodes, out var corridorSegments))
				{
					for (int si = 0; si < corridorSegments.Count; si++)
					{
						var seg = corridorSegments[si];

						if (!EntityManager.HasComponent<Game.Net.Curve>(seg)) continue;
						var mid = EntityManager.GetComponentData<Game.Net.Curve>(seg).m_Bezier;
						renderer.DrawCurve(lineColor, lineColor, 0, 0, mid, 0.5f, 1);
					}
				}

				// Source nodes (boundary, read from) — filled yellow circle
				foreach (var pos in sourcePositions)
				{
					renderer.CircleCommands.Add(new Rendering.CircleDrawCommand
					{
						Position     = pos,
						OutlineColor = new UnityEngine.Color(1f, 0.8f, 0f, 0.9f),
						FillColor    = new UnityEngine.Color(1f, 0.8f, 0f, 0.9f),
						OutlineWidth = 0.3f,
						Diameter     = 8f,
						Style        = Game.Rendering.OverlayRenderSystem.StyleFlags.Projected,
					});
				}

				// Target nodes (will be written to) — outline only, no fill
				foreach (var pos in targetPositions)
				{
					renderer.CircleCommands.Add(new Rendering.CircleDrawCommand
					{
						Position     = pos,
						OutlineColor = new UnityEngine.Color(1f, 0.8f, 0f, 0.9f),
						FillColor    = new UnityEngine.Color(0f, 0f, 0f, 0f),
						OutlineWidth = 0.3f,
						Diameter     = 8f,
						Style        = Game.Rendering.OverlayRenderSystem.StyleFlags.Projected,
					});
				}
			}

			_currentMode.RenderOverlay(renderer);

			if (_textRenderer != null && _currentMode.GetExtraInfo(
				out var text, out var color, out var size,
				out var position, out var direction))
			{
				_textRenderer.DrawText(text, position, size, color);
			}
		}
	}
}
