namespace NodeController.Main.UISystems {
	using Game.Net;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;

	public partial class NCUISystem
	{

		private SegmentEndData GetSegEndByIndex(int index)
		{
			if (_tool.SelectedNode == Entity.Null) return null;
			var segEnds = _tool.Manager
				.GetSegmentEnds(_tool.SelectedNode);
			if (segEnds == null || index < 0 || index >= segEnds.Count)
				return null;
			return segEnds[index];
		}

		private void SetSegEndValue(int segIndex, System.Action<SegmentEndData> action)
		{
			if (segIndex == -1)
			{
				if (_tool.SelectedNode == Entity.Null) return;
				var segEnds = _tool.Manager
					.GetSegmentEnds(_tool.SelectedNode);
				if (segEnds == null) return;
				for (int i = 0; i < segEnds.Count; i++)
					action(segEnds[i]);
			}
			else
			{
				var seg = GetSegEndByIndex(segIndex);
				if (seg != null) action(seg);
			}
		}

		private void ResetSegmentEndByIndex(int segIndex)
		{
			var seg = GetSegEndByIndex(segIndex);
			if (seg != null)
				_tool.ResetSegmentEnd(seg.SegmentEntity);
		}

		private void SetSegmentMode(int segIndex, int modeValue)
		{
			var seg = GetSegEndByIndex(segIndex);
			if (seg == null) return;

			seg.Mode = (Mode)modeValue;
			_tool.Manager.RecalculateNode(_tool.SelectedNode);
			_tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode);
		}


		private void SetCrosswalk(int segIndex, int mode)
		{
			var crosswalkMode = (CrosswalkMode)mode;
			if (segIndex == -1)
			{
				SetAllCrosswalks((int)crosswalkMode);
				return;
			}
			var seg = GetSegEndByIndex(segIndex);
			if (seg == null) return;
			seg.CrosswalkMode = crosswalkMode;
			_tool.ApplyCrosswalkToEcs(seg);
		}

		private void SetAllCrosswalks(int mode)
		{
			if (_tool.SelectedNode == Entity.Null) return;
			var crosswalkMode = (CrosswalkMode)mode;
			var segEnds = _tool.Manager
				.GetSegmentEnds(_tool.SelectedNode);
			if (segEnds == null) return;
			foreach (var seg in segEnds)
			{
				seg.CrosswalkMode = crosswalkMode;
				_tool.ApplyCrosswalkToEcs(seg);
			}
		}


		private void SetNodeShift(float value)
		{
			if (_tool.SelectedNode == Entity.Null) return;
			var nodeData = _tool.Manager
				.GetOrCreateNodeData(_tool.SelectedNode);
			nodeData.Shift = math.clamp(value, NodeData.MinShift, NodeData.MaxShift);
			_tool.Manager.RecalculateNode(_tool.SelectedNode);
			_tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode);
		}

		private void SetNodeStyleType(string typeName)
		{
			if (_tool.SelectedNode == Entity.Null) return;
			if (!System.Enum.TryParse<NodeStyleType>(typeName, out var styleType)) return;
			var nodeData = _tool.Manager.GetOrCreateNodeData(_tool.SelectedNode);
			if (!nodeData.IsPossibleType(styleType)) return;
			nodeData.StyleType = styleType;
			_tool.Manager.RecalculateNode(_tool.SelectedNode);
		}

		private void SetNodeMode(int modeValue)
		{
			if (_tool.SelectedNode == Entity.Null) return;
			var newMode = (Mode)modeValue;

			if (newMode == Mode.Slope)
			{
				SlopeNode();
				return;
			}

			if (newMode == Mode.Flat)
			{
				FlattenNode();
				return;
			}

			var nodeData = _tool.Manager
				.GetOrCreateNodeData(_tool.SelectedNode);
			nodeData.Mode = newMode;

			var segEnds = _tool.Manager
				.GetSegmentEnds(_tool.SelectedNode);
			if (segEnds != null)
			{
				foreach (var seg in segEnds)
					seg.Mode = newMode;
			}
		}

		private void SlopeNode()
		{
			var node = _tool.SelectedNode;
			var nodeData = _tool.Manager.GetOrCreateNodeData(node);
			nodeData.Mode = Mode.Slope;

			var segEnds = _tool.Manager.GetSegmentEnds(node);
			if (segEnds == null || segEnds.Count == 0) return;

			float weightedSum = 0f;
			float totalInvLen = 0f;

			foreach (var seg in segEnds)
			{
				var segEntity = seg.SegmentEntity;
				if (!EntityManager.HasComponent<Curve>(segEntity))
					continue;

				var bezier = EntityManager
					.GetComponentData<Curve>(segEntity).m_Bezier;
				var nearEnd = seg.IsStartNode ? bezier.a : bezier.d;
				var neighborPos = _tool.GetNeighborNodePosition(
					segEntity, node);

				var edgeLenXZ = math.distance(
					nearEnd.xz, neighborPos.xz);
				if (edgeLenXZ < 0.01f) continue;

				var w = 1f / edgeLenXZ;
				weightedSum += neighborPos.y * w;
				totalInvLen += w;
			}

			var targetY = totalInvLen > 0f
				? weightedSum / totalInvLen
				: nodeData.Position.y;

			foreach (var seg in segEnds)
			{
				seg.Mode = Mode.Slope;

				var segEntity = seg.SegmentEntity;
				if (!EntityManager.HasComponent<Curve>(segEntity))
					continue;

				var curve = EntityManager
					.GetComponentData<Curve>(segEntity);
				var bezier = curve.m_Bezier;
				bool isStart = seg.IsStartNode;

				var nearEnd = isStart ? bezier.a : bezier.d;
				var ctrlPt = isStart ? bezier.b : bezier.c;
				var farEnd = isStart ? bezier.d : bezier.a;

				var neighborPos = _tool.GetNeighborNodePosition(
					segEntity, node);

				var edgeLenXZ = math.distance(
					nearEnd.xz, farEnd.xz);
				var ctrlDistXZ = math.distance(
					nearEnd.xz, ctrlPt.xz);
				var ratio = edgeLenXZ > 0.01f
					? math.clamp(ctrlDistXZ / edgeLenXZ, 0f, 1f)
					: 1f / 3f;

				if (isStart)
				{
					bezier.a.y = targetY;
					bezier.b.y = math.lerp(
						targetY, neighborPos.y, ratio);
				}
				else
				{
					bezier.d.y = targetY;
					bezier.c.y = math.lerp(
						targetY, neighborPos.y, ratio);
				}

				_tool.WriteCurveAll(seg, bezier);

				seg.Endpoint = isStart ? bezier.a : bezier.d;
				seg.ControlPoint = isStart ? bezier.b : bezier.c;
			}

			_tool.MarkEdgeAndNodeUpdated(node);
		}

		private void FlattenNode()
		{
			var node = _tool.SelectedNode;
			var nodeData = _tool.Manager.GetOrCreateNodeData(node);
			var nodeY = nodeData.Position.y;

			nodeData.Mode = Mode.Flat;

			var segEnds = _tool.Manager.GetSegmentEnds(node);
			if (segEnds == null) return;

			foreach (var segEnd in segEnds)
			{
				segEnd.Mode = Mode.Flat;

				var segEntity = segEnd.SegmentEntity;
				if (!EntityManager.HasComponent<Curve>(segEntity))
					continue;

				var curve = EntityManager
					.GetComponentData<Curve>(segEntity);
				var bezier = curve.m_Bezier;

				if (segEnd.IsStartNode)
				{
					bezier.a.y = nodeY;
					bezier.b.y = nodeY;
				}
				else
				{
					bezier.d.y = nodeY;
					bezier.c.y = nodeY;
				}

				_tool.WriteCurveAll(segEnd, bezier);

				segEnd.Endpoint = segEnd.IsStartNode
					? bezier.a : bezier.d;
				segEnd.ControlPoint = segEnd.IsStartNode
					? bezier.b : bezier.c;
			}

			_tool.MarkEdgeAndNodeUpdated(node);
		}


		private void GetSegmentDirs(
			SegmentEndData seg, out float3 tangent, out float3 perp)
		{
			tangent = float3.zero;
			perp = float3.zero;
			if (!EntityManager.HasComponent<Curve>(seg.SegmentEntity)) return;

			var bezier = EntityManager.GetComponentData<Curve>(
				seg.SegmentEntity).m_Bezier;
			tangent = seg.IsStartNode
				? math.normalizesafe(bezier.b - bezier.a)
				: math.normalizesafe(bezier.c - bezier.d);
			tangent.y = 0;
			tangent = math.normalizesafe(tangent);
			perp = new float3(-tangent.z, 0, tangent.x);
		}

		private void SetOffset(SegmentEndData seg, float value)
		{
			GetSegmentDirs(seg, out var tangent, out var perp);
			float currentShift = math.dot(seg.EndpointDelta, perp);
			float3 newDelta = new float3(
				tangent.x * value + perp.x * currentShift,
				0,
				tangent.z * value + perp.z * currentShift);
			seg.Endpoint = seg.OriginalEndpoint + newDelta;
			seg.RawOffsetValue = value;
			seg.KeepDefaults = false;
			WriteCurveAndMark(seg);
		}

		private void SetShift(SegmentEndData seg, float value)
		{
			GetSegmentDirs(seg, out var tangent, out var perp);
			var currentOffset = math.dot(seg.EndpointDelta, tangent);
			var newDelta = new float3(
				tangent.x * currentOffset + perp.x * value,
				0,
				tangent.z * currentOffset + perp.z * value);
			seg.Endpoint = seg.OriginalEndpoint + newDelta;

			var lateralDelta = perp * value;
			seg.ControlPoint = seg.OriginalControlPoint + lateralDelta;

			seg.RawShiftValue = value;
			seg.KeepDefaults = false;
			WriteCurveAndMark(seg);
		}

		private void SetShiftAll(float value)
		{
			if (_tool.SelectedNode == Entity.Null) return;
			var segEnds = _tool.Manager.GetSegmentEnds(_tool.SelectedNode);
			if (segEnds == null || segEnds.Count == 0) return;

			GetSegmentDirs(segEnds[0], out _, out var canonicalPerp);

			foreach (var seg in segEnds)
			{
				GetSegmentDirs(seg, out var tangent, out var perp);
				var dot = math.dot(perp, canonicalPerp);
				var effectiveValue = dot >= 0f ? value : -value;

				var currentOffset = math.dot(seg.EndpointDelta, tangent);
				var newDelta = new float3(
					tangent.x * currentOffset + perp.x * effectiveValue,
					0,
					tangent.z * currentOffset + perp.z * effectiveValue);
				seg.Endpoint = seg.OriginalEndpoint + newDelta;
				seg.ControlPoint = seg.OriginalControlPoint + perp * effectiveValue;

				seg.RawShiftValue = effectiveValue;
				seg.KeepDefaults = false;
				WriteCurveAndMark(seg);
			}
		}

		private void SetRotate(SegmentEndData seg, float degrees)
		{
			if (!EntityManager.HasComponent<Curve>(seg.SegmentEntity)) return;
			seg.RawRotateValue = degrees;

			var origEndpoint = seg.OriginalEndpoint;
			var origHandle = seg.OriginalControlPoint;

			var baseVec = origHandle - origEndpoint;
			var dist = math.length(baseVec);
			var baseTan = math.normalizesafe(baseVec);

			var rad = math.radians(degrees);
			var cosR = math.cos(rad);
			var sinR = math.sin(rad);
			var rotatedDir = new float3(
				baseTan.x * cosR - baseTan.z * sinR,
				baseTan.y,
				baseTan.x * sinR + baseTan.z * cosR);

			var endDelta = seg.Endpoint - origEndpoint;
			var rotatedDelta = new float3(
				endDelta.x * cosR - endDelta.z * sinR,
				endDelta.y,
				endDelta.x * sinR + endDelta.z * cosR);
			seg.Endpoint = origEndpoint + rotatedDelta;

			seg.ControlPoint = seg.Endpoint + rotatedDir * dist;
			WriteCurveAndMark(seg);
		}

		private void SetStretch(SegmentEndData seg, float value)
		{
			seg.Stretch = math.clamp(value, 0.01f, 5f);
			_tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode);
		}

		private void SetTwist(SegmentEndData seg, float value)
		{
			seg.Twist = math.clamp(value, -60f, 60f);
			_tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode);
		}

		private void SetSlope(SegmentEndData seg, float value)
		{
			seg.SlopeAngle = math.clamp(value, -60f, 60f);
			_tool.Manager.RecalculateNode(_tool.SelectedNode);
			_tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode);
		}

		private void SetFollowSlope(SegmentEndData seg, bool value)
		{
			seg.FollowSlope = value;
			_tool.Manager.RecalculateNode(_tool.SelectedNode);
			_tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode);
		}

		private void SetDeltaHeight(SegmentEndData seg, float value)
		{
			seg.DeltaHeight = math.clamp(value, -10f, 10f);
			_tool.Manager.RecalculateNode(_tool.SelectedNode);
			_tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode);
		}

		private void WriteCurveAndMark(SegmentEndData seg)
		{
			_tool.WriteCurveAndMark(seg);
		}
	}
}
