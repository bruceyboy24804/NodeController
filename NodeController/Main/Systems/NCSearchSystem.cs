using System.Collections.Generic;
using Colossal.Collections;
using Colossal.Mathematics;
using Game.Common;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace NodeController.Main.Systems {
	public partial class NCSearchSystem : SystemBase
	{
		private NativeQuadTree<Entity, QuadTreeBoundsXZ> _searchTree;
		private readonly Dictionary<Entity, Domain.Common.SegmentEndData> _segmentEnds = new();
		private bool _mDirty;

		protected override void OnCreate()
		{
			base.OnCreate();
			_searchTree = new NativeQuadTree<Entity, QuadTreeBoundsXZ>(4f, Allocator.Persistent);
			Enabled = false;
		}

		protected override void OnDestroy()
		{
			if (_searchTree.IsCreated)
				_searchTree.Dispose();
			_segmentEnds.Clear();
			base.OnDestroy();
		}

		protected override void OnUpdate()
		{
			RebuildSearchTree();
		}

		private void RebuildSearchTree()
		{
			if (!_mDirty)
				return;

			_searchTree.Clear();
			foreach (var seg in _segmentEnds.Values)
			{
				if (seg == null || !seg.HasOverlayData)
					continue;

				var radius = new float3(
					Domain.Common.SegmentEndData.CircleRadius,
					Domain.Common.SegmentEndData.CircleRadius,
					Domain.Common.SegmentEndData.CircleRadius);
				var bounds = new Bounds3(seg.Position - radius, seg.Position + radius);
				_searchTree.Add(seg.SegmentEntity, new QuadTreeBoundsXZ(bounds));
			}

			_mDirty = false;
		}

		public void UpdateSegmentEnds(IReadOnlyList<Domain.Common.SegmentEndData> segEnds)
		{
			_segmentEnds.Clear();

			if (segEnds == null)
			{
				_mDirty = true;
				Enabled = true;
				return;
			}

			for (int i = 0; i < segEnds.Count; i++)
			{
				var seg = segEnds[i];
				if (seg == null || !seg.HasOverlayData)
					continue;

				_segmentEnds[seg.SegmentEntity] = seg;
			}

			_mDirty = true;
			Enabled = true;
			RebuildSearchTree();
		}

		public NativeQuadTree<Entity, QuadTreeBoundsXZ> GetSearchTree()
		{
			RebuildSearchTree();
			return _searchTree;
		}

		public bool TryRaycastSegmentEnd(
			Line3.Segment line,
			float baseRadius,
			float fovTan,
			Entity excludedSegEntity,
			out Domain.Common.SegmentEndData segmentEnd,
			out RaycastHit hit)
		{
			segmentEnd = null;
			hit = default;

			if (_segmentEnds.Count == 0)
				return false;

			RebuildSearchTree();

			float lineLength = math.distance(line.a, line.b);
			if (lineLength < 0.001f)
				return false;

			using var entityList = new NativeList<Entity>(_segmentEnds.Count, Allocator.Temp);
			var iterator = new FindSegmentEndIterator
			{
				Line = line,
				Radius = math.max(baseRadius, 0.001f),
				Offset = new float3(baseRadius, 0f, baseRadius),
				EntityList = entityList,
			};

			_searchTree.Iterate(ref iterator, 0);

			float bestNormalizedDistance = float.MaxValue;
			float bestDistanceSq = float.MaxValue;
			RaycastHit bestHit = default;
			Domain.Common.SegmentEndData bestSegmentEnd = null;

			for (int i = 0; i < entityList.Length; i++)
			{
				if (!_segmentEnds.TryGetValue(entityList[i], out var candidate))
					continue;
				if (candidate == null || candidate.SegmentEntity == excludedSegEntity)
					continue;

				if (!TryBuildRaycastResult(candidate, line, fovTan, baseRadius, lineLength, out var result))
					continue;

				float normalizedDistance = result.m_NormalizedDistance;
				float distanceSq = math.distancesq(candidate.Position, result.m_Position);
				if (bestSegmentEnd == null
					|| normalizedDistance < bestNormalizedDistance
					|| (math.abs(normalizedDistance - bestNormalizedDistance) < 0.0001f && distanceSq < bestDistanceSq))
				{
					bestSegmentEnd = candidate;
					bestHit = result;
					bestNormalizedDistance = normalizedDistance;
					bestDistanceSq = distanceSq;
				}
			}

			if (bestSegmentEnd == null)
				return false;

			segmentEnd = bestSegmentEnd;
			hit = bestHit;
			return true;
		}

		public bool TryRaycastMainSegmentEnd(
			Domain.Common.NodeData nodeData,
			Line3.Segment line,
			float baseRadius,
			float fovTan,
			out Domain.Common.SegmentEndData segmentEnd,
			out RaycastHit hit)
		{
			segmentEnd = null;
			hit = default;

			if (nodeData == null)
				return false;

			Domain.Common.SegmentEndData bestSegmentEnd = null;
			RaycastHit bestHit = default;
			float bestNormalizedDistance = float.MaxValue;
			float bestDistanceSq = float.MaxValue;

			TryPromoteCandidate(nodeData.FirstMainSegmentEnd, line, baseRadius, fovTan, ref bestSegmentEnd, ref bestHit, ref bestNormalizedDistance, ref bestDistanceSq);
			TryPromoteCandidate(nodeData.SecondMainSegmentEnd, line, baseRadius, fovTan, ref bestSegmentEnd, ref bestHit, ref bestNormalizedDistance, ref bestDistanceSq);

			if (bestSegmentEnd == null)
				return false;

			segmentEnd = bestSegmentEnd;
			hit = bestHit;
			return true;
		}

		private void TryPromoteCandidate(
			Domain.Common.SegmentEndData candidate,
			Line3.Segment line,
			float baseRadius,
			float fovTan,
			ref Domain.Common.SegmentEndData bestSegmentEnd,
			ref RaycastHit bestHit,
			ref float bestNormalizedDistance,
			ref float bestDistanceSq)
		{
			if (candidate == null || candidate.SegmentEntity == Entity.Null)
				return;

			float lineLength = math.distance(line.a, line.b);
			if (lineLength < 0.001f)
				return;

			if (!TryBuildRaycastResult(candidate, line, fovTan, baseRadius, lineLength, out var result))
				return;

			float normalizedDistance = result.m_NormalizedDistance;
			float distanceSq = math.distancesq(candidate.Position, result.m_Position);
			if (bestSegmentEnd == null
				|| normalizedDistance < bestNormalizedDistance
				|| (math.abs(normalizedDistance - bestNormalizedDistance) < 0.0001f && distanceSq < bestDistanceSq))
			{
				bestSegmentEnd = candidate;
				bestHit = result;
				bestNormalizedDistance = normalizedDistance;
				bestDistanceSq = distanceSq;
			}
		}

		private static bool TryBuildRaycastResult(
			Domain.Common.SegmentEndData segEnd,
			Line3.Segment line,
			float fovTan,
			float baseRadius,
			float lineLength,
			out RaycastHit hit)
		{
			hit = default;

			float3 lineDir = math.normalizesafe(line.b - line.a);
			if (math.lengthsq(lineDir) < 0.0001f)
				return false;

			float3 toPoint = segEnd.Position - line.a;
			float rayT = math.max(0f, math.dot(toPoint, lineDir));
			float3 hitPosition = line.a + lineDir * rayT;
			float distanceSq = math.distancesq(segEnd.Position, hitPosition);

			float cameraDistance = math.distance(hitPosition, line.a);
			float scaledRadius = math.max(baseRadius, cameraDistance * fovTan * 0.045f);
			if (distanceSq > scaledRadius * scaledRadius)
				return false;

			hit = new RaycastHit
			{
				m_HitEntity = segEnd.SegmentEntity,
				m_Position = segEnd.Position,
				m_HitPosition = hitPosition,
				m_NormalizedDistance = rayT - (scaledRadius - math.sqrt(distanceSq)) / math.max(1f, lineLength),
			};
			return true;
		}

		private struct FindSegmentEndIterator : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>, IUnsafeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
		{
			public float Radius;
			public float3 Offset;
			public Line3.Segment Line;
			public NativeList<Entity> EntityList;

			public bool Intersect(QuadTreeBoundsXZ bounds)
			{
				bounds.m_Bounds.min += -Offset;
				bounds.m_Bounds.max += Offset;
				return MathUtils.Intersect(bounds.m_Bounds, Line, out float2 _);
			}

			public void Iterate(QuadTreeBoundsXZ bounds, Entity item)
			{
				float3 center = (bounds.m_Bounds.min + bounds.m_Bounds.max) * 0.5f;
				if (MathUtils.Intersect(new Sphere3(Radius, center), Line, out float2 _))
				{
					EntityList.Add(in item);
				}
			}
		}

		public bool TryGetSegmentEnd(Entity segmentEntity, out Domain.Common.SegmentEndData segmentEnd)
		{
			return _segmentEnds.TryGetValue(segmentEntity, out segmentEnd);
		}
	}
}