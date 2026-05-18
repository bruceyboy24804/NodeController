namespace NodeController.Main.UISystems {
	using Game.Net;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;

	public partial class NCUISystem
	{

		private SegmentEndData GetSegEndByIndex(int index)
		{
			if (tool.SelectedNode == Entity.Null) return null;
			var segEnds = tool.Manager
				.GetSegmentEnds(tool.SelectedNode);
			if (segEnds == null || index < 0 || index >= segEnds.Count)
				return null;
			return segEnds[index];
		}

		private void SetSegEndValue(int segIndex, System.Action<SegmentEndData> action)
		{
			if (segIndex == -1)
			{
				if (tool.SelectedNode == Entity.Null) return;
				var segEnds = tool.Manager
					.GetSegmentEnds(tool.SelectedNode);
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
				tool.ResetSegmentEnd(seg.SegmentEntity);
		}

		private void SetSegmentMode(int segIndex, int modeValue)
		{
			var seg = GetSegEndByIndex(segIndex);
			if (seg == null) return;

			seg.Mode = (Mode)modeValue;
			tool.Manager.RecalculateNode(tool.SelectedNode);
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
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
			tool.ApplyCrosswalkToECS(seg);
		}

		private void SetAllCrosswalks(int mode)
		{
			if (tool.SelectedNode == Entity.Null) return;
			var crosswalkMode = (CrosswalkMode)mode;
			var segEnds = tool.Manager
				.GetSegmentEnds(tool.SelectedNode);
			if (segEnds == null) return;
			foreach (var seg in segEnds)
			{
				seg.CrosswalkMode = crosswalkMode;
				tool.ApplyCrosswalkToECS(seg);
			}
		}


		private void SetNodeShift(float value)
		{
			if (tool.SelectedNode == Entity.Null) return;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			nodeData.Shift = math.clamp(value, NodeData.MinShift, NodeData.MaxShift);
			tool.Manager.RecalculateNode(tool.SelectedNode);
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
		}

		private void SetNodeStyleType(string typeName)
		{
			if (tool.SelectedNode == Entity.Null) return;
			if (!System.Enum.TryParse<NodeStyleType>(typeName, out var styleType)) return;
			var nodeData = tool.Manager.GetOrCreateNodeData(tool.SelectedNode);
			if (!nodeData.IsPossibleType(styleType)) return;
			nodeData.StyleType = styleType;
			tool.Manager.RecalculateNode(tool.SelectedNode);
		}

		private void SetNodeMode(int modeValue)
		{
			if (tool.SelectedNode == Entity.Null) return;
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

			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			nodeData.Mode = newMode;

			var segEnds = tool.Manager
				.GetSegmentEnds(tool.SelectedNode);
			if (segEnds != null)
			{
				foreach (var seg in segEnds)
					seg.Mode = newMode;
			}
		}

		private void SlopeNode()
		{
			var node = tool.SelectedNode;
			var nodeData = tool.Manager.GetOrCreateNodeData(node);
			nodeData.Mode = Mode.Slope;

			var segEnds = tool.Manager.GetSegmentEnds(node);
			if (segEnds == null || segEnds.Count == 0) return;

			float weightedSum = 0f;
			float totalInvLen = 0f;

			for (int i = 0; i < segEnds.Count; i++)
			{
				var seg = segEnds[i];
				var segEntity = seg.SegmentEntity;
				if (!EntityManager.HasComponent<Curve>(segEntity))
					continue;

				var bezier = EntityManager
					.GetComponentData<Curve>(segEntity).m_Bezier;
				var nearEnd = seg.IsStartNode ? bezier.a : bezier.d;
				var neighborPos = tool.GetNeighborNodePosition(
					segEntity, node);

				var edgeLenXZ = math.distance(
					nearEnd.xz, neighborPos.xz);
				if (edgeLenXZ < 0.01f) continue;

				float w = 1f / edgeLenXZ;
				weightedSum += neighborPos.y * w;
				totalInvLen += w;
			}

			float targetY = totalInvLen > 0f
				? weightedSum / totalInvLen
				: nodeData.Position.y;

			for (int i = 0; i < segEnds.Count; i++)
			{
				var seg = segEnds[i];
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

				var neighborPos = tool.GetNeighborNodePosition(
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

				curve.m_Bezier = bezier;
				EntityManager.SetComponentData(segEntity, curve);

				seg.Endpoint = isStart ? bezier.a : bezier.d;
				seg.ControlPoint = isStart ? bezier.b : bezier.c;
			}

			tool.MarkEdgeAndNodeUpdated(node);
		}

		private void FlattenNode()
		{
			var node = tool.SelectedNode;
			var nodeData = tool.Manager.GetOrCreateNodeData(node);
			float nodeY = nodeData.Position.y;

			nodeData.Mode = Mode.Flat;

			var segEnds = tool.Manager.GetSegmentEnds(node);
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

				curve.m_Bezier = bezier;
				EntityManager.SetComponentData(segEntity, curve);

				segEnd.Endpoint = segEnd.IsStartNode
					? bezier.a : bezier.d;
				segEnd.ControlPoint = segEnd.IsStartNode
					? bezier.b : bezier.c;
			}

			tool.MarkEdgeAndNodeUpdated(node);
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
			float currentOffset = math.dot(seg.EndpointDelta, tangent);
			float3 newDelta = new float3(
				tangent.x * currentOffset + perp.x * value,
				0,
				tangent.z * currentOffset + perp.z * value);
			seg.Endpoint = seg.OriginalEndpoint + newDelta;

			float3 lateralDelta = perp * value;
			seg.ControlPoint = seg.OriginalControlPoint + lateralDelta;

			seg.RawShiftValue = value;
			seg.KeepDefaults = false;
			WriteCurveAndMark(seg);
		}

		private void SetShiftAll(float value)
		{
			if (tool.SelectedNode == Entity.Null) return;
			var segEnds = tool.Manager.GetSegmentEnds(tool.SelectedNode);
			if (segEnds == null || segEnds.Count == 0) return;

			GetSegmentDirs(segEnds[0], out _, out var canonicalPerp);

			foreach (var seg in segEnds)
			{
				GetSegmentDirs(seg, out var tangent, out var perp);
				float dot = math.dot(perp, canonicalPerp);
				float effectiveValue = dot >= 0f ? value : -value;

				float currentOffset = math.dot(seg.EndpointDelta, tangent);
				float3 newDelta = new float3(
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

			float3 origEndpoint = seg.OriginalEndpoint;
			float3 origHandle = seg.OriginalControlPoint;

			float3 baseVec = origHandle - origEndpoint;
			float dist = math.length(baseVec);
			float3 baseTan = math.normalizesafe(baseVec);

			float rad = math.radians(degrees);
			float cosR = math.cos(rad);
			float sinR = math.sin(rad);
			float3 rotatedDir = new float3(
				baseTan.x * cosR - baseTan.z * sinR,
				baseTan.y,
				baseTan.x * sinR + baseTan.z * cosR);

			float3 endDelta = seg.Endpoint - origEndpoint;
			float3 rotatedDelta = new float3(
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
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
		}

		private void SetTwist(SegmentEndData seg, float value)
		{
			seg.Twist = math.clamp(value, -60f, 60f);
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
		}

		private void SetSlope(SegmentEndData seg, float value)
		{
			seg.SlopeAngle = math.clamp(value, -60f, 60f);
			tool.Manager.RecalculateNode(tool.SelectedNode);
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
		}

		private void SetFollowSlope(SegmentEndData seg, bool value)
		{
			seg.FollowSlope = value;
			tool.Manager.RecalculateNode(tool.SelectedNode);
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
		}

		private void SetDeltaHeight(SegmentEndData seg, float value)
		{
			seg.DeltaHeight = math.clamp(value, -10f, 10f);
			tool.Manager.RecalculateNode(tool.SelectedNode);
			tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
		}

		private void WriteCurveAndMark(SegmentEndData seg)
		{
			tool.WriteCurveAndMark(seg);
		}
	}
}
