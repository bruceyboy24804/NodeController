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
		private readonly EntityManager _entityManager;
		private readonly Dictionary<Entity, NodeData> _nodeDataMap = new();
		private readonly Dictionary<Entity, List<SegmentEndData>> _segmentEndMap = new();
		private readonly Dictionary<Entity, NodeEcsSnapshot> _originalEcsSnapshots = new();


		public IReadOnlyDictionary<Entity, NodeData> Nodes => _nodeDataMap;

		public NodeControllerManager(EntityManager entityManager)
		{
			this._entityManager = entityManager;
		}

		public NodeData GetOrCreateNodeData(Entity nodeEntity)
		{
			if (_nodeDataMap.TryGetValue(nodeEntity, out var existing))
				return existing;

			var nodeData = CreateNodeData(nodeEntity);
			_nodeDataMap[nodeEntity] = nodeData;
			return nodeData;
		}

		public SegmentEndData GetOrCreateSegmentEndData(Entity segmentEntity, Entity nodeEntity)
		{
			if (!_segmentEndMap.TryGetValue(nodeEntity, out var list))
			{
				list = new List<SegmentEndData>();
				_segmentEndMap[nodeEntity] = list;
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
			_nodeDataMap.Remove(nodeEntity);
			_segmentEndMap.Remove(nodeEntity);
			_originalEcsSnapshots.Remove(nodeEntity);
		}

		public void CaptureOriginalEcs(Entity nodeEntity)
		{
			if (_originalEcsSnapshots.ContainsKey(nodeEntity))
				return;

			_originalEcsSnapshots[nodeEntity] =
				NodeEcsSnapshot.Capture(nodeEntity, _entityManager);
		}

		public bool HasOriginalEcs(Entity nodeEntity)
		{
			return _originalEcsSnapshots.ContainsKey(nodeEntity);
		}

		public NodeEcsSnapshot GetOriginalEcs(Entity nodeEntity)
		{
			return _originalEcsSnapshots[nodeEntity];
		}

		public bool HasNodeInMemory(Entity nodeEntity) => _nodeDataMap.ContainsKey(nodeEntity);

		public bool IsModified(Entity nodeEntity)
		{
			return _nodeDataMap.ContainsKey(nodeEntity)
			    || _entityManager.HasComponent<NcNodeData>(nodeEntity);
		}

		public List<SegmentEndData> GetSegmentEnds(Entity nodeEntity)
		{
			return _segmentEndMap.TryGetValue(nodeEntity, out var list) ? list : null;
		}

		private NodeData CreateNodeData(Entity nodeEntity)
		{
			var position = float3.zero;
			if (_entityManager.HasComponent<Game.Net.Node>(nodeEntity))
			{
				var node = _entityManager.GetComponentData<Game.Net.Node>(nodeEntity);
				position = node.m_Position;
			}

			var nodeData = new NodeData(nodeEntity, position);

			var edgeCount = 0;
			bool hasRoad = false;
			bool isRoundabout = false;
			bool hasCrosswalk = false;

			if (_entityManager.HasBuffer<ConnectedEdge>(nodeEntity))
			{
				var edges = _entityManager.GetBuffer<ConnectedEdge>(nodeEntity);
				edgeCount = edges.Length;

				for (int i = 0; i < edges.Length; i++)
				{
					var edgeEntity = edges[i].m_Edge;

					if (_entityManager.HasComponent<Composition>(edgeEntity))
					{
						var comp = _entityManager.GetComponentData<Composition>(edgeEntity);

						if (_entityManager.HasComponent<RoadComposition>(comp.m_Edge))
							hasRoad = true;

						if (_entityManager.HasComponent<PathwayComposition>(comp.m_Edge))
							hasCrosswalk = true;

						var edge = _entityManager.GetComponentData<Edge>(edgeEntity);
						bool isEnd = edge.m_End == nodeEntity;
						var nodeComp = isEnd ? comp.m_EndNode : comp.m_StartNode;
						if (_entityManager.HasComponent<NetCompositionData>(nodeComp))
						{
							var ncd = _entityManager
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
			nodeData.HasCrosswalk = hasCrosswalk;
			nodeData.AllowSetMainRoad = edgeCount >= 3;

			bool isBend = false;
			if (edgeCount == 2 && hasRoad)
			{
				isBend = IsBendNode(nodeEntity);
			}
			nodeData.IsBendNode = isBend;

			nodeData.SetStyleTypeDirect(DetectNodeStyleType(
				edgeCount, isRoundabout, hasRoad, isBend, hasCrosswalk));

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
			if (!_entityManager.HasBuffer<ConnectedEdge>(nodeEntity))
				return false;

			var edges = _entityManager.GetBuffer<ConnectedEdge>(nodeEntity);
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
			if (!_entityManager.HasComponent<Curve>(segEntity)
				|| !_entityManager.HasComponent<Edge>(segEntity))
				return new float3(0, 0, 1);

			var curve = _entityManager.GetComponentData<Curve>(segEntity);
			var edge = _entityManager.GetComponentData<Edge>(segEntity);
			var bezier = curve.m_Bezier;

			if (edge.m_Start == nodeEntity)
				return math.normalizesafe(bezier.b - bezier.a);
			else
				return math.normalizesafe(bezier.c - bezier.d);
		}

		public Bezier4x3 GetSegmentCurve(Entity segmentEntity)
		{
			if (_entityManager.HasComponent<Curve>(segmentEntity))
			{
				var curve = _entityManager.GetComponentData<Curve>(segmentEntity);
				return curve.m_Bezier;
			}
			return default;
		}

		public SegmentEndData GetOpposingSegmentEnd(SegmentEndData segEnd)
		{
			if (!_entityManager.HasComponent<Edge>(segEnd.SegmentEntity))
				return null;

			var edge = _entityManager.GetComponentData<Edge>(segEnd.SegmentEntity);
			var opposingNode = segEnd.NodeEntity == edge.m_Start
				? edge.m_End : edge.m_Start;

			if (!_segmentEndMap.TryGetValue(opposingNode, out var opposingList))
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
			if (!_entityManager.HasComponent<Edge>(segEnd.SegmentEntity))
				return -1f;

			var edge = _entityManager.GetComponentData<Edge>(segEnd.SegmentEntity);
			var opposingNode = segEnd.NodeEntity == edge.m_Start
				? edge.m_End : edge.m_Start;

			if (!_segmentEndMap.TryGetValue(opposingNode, out var opposingList))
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
			if (_entityManager.HasComponent<Composition>(segmentEntity))
			{
				if (_entityManager.HasComponent<EdgeGeometry>(segmentEntity))
				{
					var edgeGeometry = _entityManager.GetComponentData<EdgeGeometry>(segmentEntity);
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
				// Current (possibly modified) ECS values
				float3 ecsEndpoint     = isStartEnd ? curve.a : curve.d;
				float3 ecsControlPoint = isStartEnd ? curve.b : curve.c;

				// Use the original snapshot bezier for the baseline so that
				// re-selecting a previously-modified node still reports the
				// correct offset/shift/rotate in the UI instead of showing 0.
				float3 origEndpoint     = ecsEndpoint;
				float3 origControlPoint = ecsControlPoint;
				if (_originalEcsSnapshots.TryGetValue(segEnd.NodeEntity, out var snapshot))
				{
					foreach (var edgeSnap in snapshot.Edges)
					{
						if (edgeSnap.EdgeEntity == segEnd.SegmentEntity)
						{
							var snapBezier = edgeSnap.Curve.m_Bezier;
							origEndpoint     = isStartEnd ? snapBezier.a : snapBezier.d;
							origControlPoint = isStartEnd ? snapBezier.b : snapBezier.c;
							break;
						}
					}
				}

				segEnd.OriginalEndpoint     = origEndpoint;
				segEnd.OriginalControlPoint = origControlPoint;
				segEnd.Endpoint     = ecsEndpoint;
				segEnd.ControlPoint = ecsControlPoint;
				segEnd.HasBaseline  = true;
			}

			if (_entityManager.HasComponent<EdgeGeometry>(segEnd.SegmentEntity))
			{
				var edgeGeo = _entityManager.GetComponentData<EdgeGeometry>(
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

				// If OriginalEndpoint differs from the ECS endpoint (e.g. after
				// save/load where ECS already reflects prior NC modifications),
				// shift the near-end control points of the side beziers back to the
				// vanilla baseline so CalculateSegmentLimit computes the correct
				// min-offset from scratch rather than treating the saved offset as 0.
				var ecsEndpoint = (float3)(isStartEnd ? curve.a : curve.d);
				var nearShift = segEnd.OriginalEndpoint - ecsEndpoint;
				if (math.lengthsq(nearShift) > 0.0001f)
				{
					leftCurve.a  += nearShift;
					leftCurve.b  += nearShift;
					rightCurve.a += nearShift;
					rightCurve.b += nearShift;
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
			if (_entityManager.HasComponent<Composition>(segEnd.SegmentEntity))
			{
				var comp = _entityManager.GetComponentData<Composition>(segEnd.SegmentEntity);
				segEnd.IsRoad = _entityManager.HasComponent<RoadComposition>(comp.m_Edge);
				segEnd.IsPath = _entityManager.HasComponent<PathwayComposition>(comp.m_Edge);
				var nodeComp = isStartEnd ? comp.m_StartNode : comp.m_EndNode;
				segEnd.IsNodeLessByDefault = nodeComp == Entity.Null
					|| !_entityManager.HasComponent<NetCompositionData>(nodeComp);
			}
		}

		private bool IsStartEnd(Entity segmentEntity, Entity nodeEntity)
		{
			if (_entityManager.HasComponent<Edge>(segmentEntity))
			{
				var edge = _entityManager.GetComponentData<Edge>(segmentEntity);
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

			if (_entityManager.HasComponent<Game.Net.Node>(nodeEntity))
				nodeData.Position = _entityManager.GetComponentData<Game.Net.Node>(nodeEntity).m_Position;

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

		// ─────────────────────────────────────────────────────────────────────
		//  ECS persistence helpers
		// ─────────────────────────────────────────────────────────────────────

		/// <summary>
		/// Writes the current in-memory node + segment-end state into
		/// <see cref="NcNodeData"/> / <see cref="NcSegmentEndData"/> components
		/// on <paramref name="nodeEntity"/> so they survive save/load.
		/// Call on deselect and tool-stop.
		/// </summary>
		public void PersistNodeToEcs(Entity nodeEntity)
		{
			if (nodeEntity == Entity.Null) return;
			if (!_entityManager.Exists(nodeEntity)) return;

			var nodeData = GetOrCreateNodeData(nodeEntity);
			var segEnds  = GetSegmentEnds(nodeEntity);

			// ── NC_NodeData ──────────────────────────────────────────────────
			var nd = new NcNodeData
			{
				StyleType         = (int)nodeData.StyleType,
				Shift             = nodeData.Shift,
				HideNodeMarkings  = nodeData.HideNodeMarkings ? 1 : 0,
				FirstMainSegment  = nodeData.FirstMainSegmentEnd?.SegmentEntity ?? Entity.Null,
				SecondMainSegment = nodeData.SecondMainSegmentEnd?.SegmentEntity ?? Entity.Null,
			};

			if (_entityManager.HasComponent<NcNodeData>(nodeEntity))
				_entityManager.SetComponentData(nodeEntity, nd);
			else
				_entityManager.AddComponentData(nodeEntity, nd);

			// ── NC_SegmentEndData buffer ─────────────────────────────────────
			DynamicBuffer<NcSegmentEndData> buffer;
			if (_entityManager.HasBuffer<NcSegmentEndData>(nodeEntity))
			{
				buffer = _entityManager.GetBuffer<NcSegmentEndData>(nodeEntity);
				buffer.Clear();
			}
			else
			{
				buffer = _entityManager.AddBuffer<NcSegmentEndData>(nodeEntity);
			}

			if (segEnds != null)
			{
				foreach (var seg in segEnds)
				{
					var left  = seg.LeftSide;
					var right = seg.RightSide;
					buffer.Add(new NcSegmentEndData
					{
						SegmentEntity    = seg.SegmentEntity,
						Mode             = (int)seg.Mode,
						CrosswalkMode    = (int)seg.CrosswalkMode,
						Offset           = seg.RawOffsetValue,
						Rotate           = seg.RawRotateValue,
						Slope            = seg.RawSlopeValue,
						Twist            = seg.RawTwistValue,
						Shift            = seg.RawShiftValue,
						Stretch          = seg.RawStretchValue,
						DeltaHeight      = seg.DeltaHeight,
						NoMarkings       = NcSegmentEndData.Encode(seg.NoMarkings),
						Collision        = NcSegmentEndData.Encode(seg.CollisionRaw),
						FollowSlope      = NcSegmentEndData.Encode(seg.FollowSlopeRaw),
						ForceNodeLess    = seg.ForceNodeLess ? 1 : 0,
						KeepDefaults     = seg.KeepDefaults ? 1 : 0,
						FlushMedian      = seg.FlushMedian ? 1 : 0,
						ForceStraightEnd = seg.ForceStraightEnd ? 1 : 0,
						LeftPosDelta     = left?.PosDelta ?? UnityEngine.Vector3.zero,
						RightPosDelta    = right?.PosDelta ?? UnityEngine.Vector3.zero,
						LeftDirDelta     = left?.DirDelta ?? UnityEngine.Vector3.zero,
						RightDirDelta    = right?.DirDelta ?? UnityEngine.Vector3.zero,
						LeftFlatEnd          = (left?.FlatEnd == true) ? 1 : 0,
						RightFlatEnd         = (right?.FlatEnd == true) ? 1 : 0,
						OriginalEndpoint     = seg.OriginalEndpoint,
						OriginalControlPoint = seg.OriginalControlPoint,
					});
				}
			}
		}

		/// <summary>
		/// Reads <see cref="NcNodeData"/> / <see cref="NcSegmentEndData"/> from
		/// <paramref name="nodeEntity"/> and applies the stored values to the
		/// in-memory <see cref="NodeData"/> and <see cref="SegmentEndData"/> objects.
		/// Call AFTER <c>InitializeSegmentEnd</c> (baselines must be set first)
		/// and BEFORE <c>RecalculateNode</c>.
		/// </summary>
		public void TryLoadNodeFromEcs(Entity nodeEntity)
		{
			if (nodeEntity == Entity.Null) return;
			if (!_entityManager.Exists(nodeEntity)) return;

			// ── NC_NodeData ──────────────────────────────────────────────────
			if (_entityManager.HasComponent<NcNodeData>(nodeEntity))
			{
				var nd       = _entityManager.GetComponentData<NcNodeData>(nodeEntity);
				var nodeData = GetOrCreateNodeData(nodeEntity);

				nodeData.SetStyleTypeDirect((NodeStyleType)nd.StyleType);
				nodeData.Shift            = nd.Shift;
				nodeData.HideNodeMarkings = nd.HideNodeMarkings != 0;
			}

			// ── NC_SegmentEndData buffer ─────────────────────────────────────
			if (!_entityManager.HasBuffer<NcSegmentEndData>(nodeEntity)) return;
			var segEnds = GetSegmentEnds(nodeEntity);
			if (segEnds == null) return;

			var buffer = _entityManager.GetBuffer<NcSegmentEndData>(nodeEntity, isReadOnly: true);
			for (int i = 0; i < buffer.Length; i++)
			{
				var stored = buffer[i];
				SegmentEndData seg = null;
				foreach (var s in segEnds)
				{
					if (s.SegmentEntity == stored.SegmentEntity) { seg = s; break; }
				}
				if (seg == null) continue;

				seg.Mode             = (Domain.Common.Mode)stored.Mode;
				seg.CrosswalkMode    = (Domain.Common.CrosswalkMode)stored.CrosswalkMode;
				seg.RawOffsetValue   = stored.Offset;
				seg.RawRotateValue   = stored.Rotate;
				seg.RawSlopeValue    = stored.Slope;
				seg.RawTwistValue    = stored.Twist;
				seg.RawShiftValue    = stored.Shift;
				seg.RawStretchValue  = stored.Stretch;
				seg.NoMarkings       = NcSegmentEndData.DecodeBool(stored.NoMarkings);
				seg.CollisionRaw     = NcSegmentEndData.DecodeBool(stored.Collision);
				seg.FollowSlopeRaw   = NcSegmentEndData.DecodeBool(stored.FollowSlope);
				seg.ForceNodeLess    = stored.ForceNodeLess != 0;
				seg.KeepDefaults     = stored.KeepDefaults != 0;
				seg.FlushMedian      = stored.FlushMedian != 0;
				seg.ForceStraightEnd = stored.ForceStraightEnd != 0;

				// Restore original baseline endpoints so RecalculateNode computes
				// correct limits even when the ECS curve reflects prior modifications.
				if (math.lengthsq(stored.OriginalEndpoint) > 0f)
				{
					seg.OriginalEndpoint     = stored.OriginalEndpoint;
					seg.OriginalControlPoint = stored.OriginalControlPoint;

					// Recompute RawSegmentBezier so OffsetT calculations use the
					// correct original-endpoint baseline (not the post-modification one).
					var curve = GetSegmentCurve(seg.SegmentEntity);
					bool isStart = IsStartEnd(seg.SegmentEntity, seg.NodeEntity);
					Colossal.Mathematics.Bezier4x3 rawBezier = isStart ? curve : MathUtils.Invert(curve);
					rawBezier.a = seg.OriginalEndpoint;
					rawBezier.b = seg.OriginalControlPoint;
					seg.RawSegmentBezier = new Domain.Common.BezierTrajectory(rawBezier);

					// Mark baseline as set so that InitializeSegmentEnd in RecalculateNode
					// does NOT overwrite OriginalEndpoint with the (wrong) snapshot value.
					// Also populate Endpoint/ControlPoint from ECS (the current modified state).
					seg.Endpoint     = isStart ? curve.a : curve.d;
					seg.ControlPoint = isStart ? curve.b : curve.c;
					seg.HasBaseline  = true;

					// Patch originalEcsSnapshots so that "reset to vanilla" restores
					// the true pre-NC curve, not the already-modified one captured by
					// CaptureOriginalEcs (which ran before TryLoadNodeFromECS).
					if (_originalEcsSnapshots.TryGetValue(nodeEntity, out var origSnapshot))
					{
						var edges = origSnapshot.Edges;
						for (int j = 0; j < edges.Count; j++)
						{
							if (edges[j].EdgeEntity != seg.SegmentEntity) continue;
							var edgeSnap = edges[j];
							if (isStart)
							{
								edgeSnap.Curve.m_Bezier.a = seg.OriginalEndpoint;
								edgeSnap.Curve.m_Bezier.b = seg.OriginalControlPoint;
							}
							else
							{
								edgeSnap.Curve.m_Bezier.d = seg.OriginalEndpoint;
								edgeSnap.Curve.m_Bezier.c = seg.OriginalControlPoint;
							}
							edges[j] = edgeSnap;
							break;
						}
					}
				}

				if (seg.LeftSide != null)
				{
					seg.LeftSide.PosDelta  = stored.LeftPosDelta;
					seg.LeftSide.DirDelta  = stored.LeftDirDelta;
					seg.LeftSide.FlatEnd   = stored.LeftFlatEnd != 0;
				}
				if (seg.RightSide != null)
				{
					seg.RightSide.PosDelta = stored.RightPosDelta;
					seg.RightSide.DirDelta = stored.RightDirDelta;
					seg.RightSide.FlatEnd  = stored.RightFlatEnd != 0;
				}

				// Restore main-road assignment if this segment matches either stored entity
				if (!_entityManager.HasComponent<NcNodeData>(nodeEntity)) continue;
				var nd       = _entityManager.GetComponentData<NcNodeData>(nodeEntity);
				var nodeData = GetOrCreateNodeData(nodeEntity);
				if (seg.SegmentEntity == nd.FirstMainSegment)
					nodeData.FirstMainSegmentEnd = seg;
				else if (seg.SegmentEntity == nd.SecondMainSegment)
					nodeData.SecondMainSegmentEnd = seg;
			}
		}
	}
}
