using Game.Common;
using UnityEngine;

namespace NodeController.Main.Tools {
	using System.Collections.Generic;
	using Game.Tools;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Main.Systems;

	public partial class NodeControllerTool
	{
		public SegmentEndData TryCustomSegmentEndRaycast(
			NodeData nodeData,
			float baseRadius,
			out RaycastHit hit)
		{
			hit = default;
			if (nodeData == null)
				return null;

			var searchSystem = World.GetOrCreateSystemManaged<NCSearchSystem>();
			searchSystem.UpdateSegmentEnds(Manager.GetSegmentEnds(nodeData.NodeEntity));

			var cam = Camera.main;
			if (cam == null)
				return null;

			if (searchSystem.TryRaycastMainSegmentEnd(
				nodeData,
				GetMouseRay(),
				baseRadius,
				math.tan(math.radians(cam.fieldOfView) * 0.5f),
				out var segmentEnd,
				out hit))
			{
				return segmentEnd;
			}

			return null;
		}

		public SegmentEndData TryCustomSegmentEndRaycast(
			IReadOnlyList<SegmentEndData> segEnds,
			float baseRadius,
			out RaycastHit hit,
			Entity excludedSegEntity = default)
		{
			hit = default;
			if (segEnds == null || segEnds.Count == 0)
				return null;

			var searchSystem = World.GetOrCreateSystemManaged<NCSearchSystem>();
			searchSystem.UpdateSegmentEnds(segEnds);

			var cam = Camera.main;
			if (cam == null)
				return null;

			if (searchSystem.TryRaycastSegmentEnd(
				GetMouseRay(),
				baseRadius,
				math.tan(math.radians(cam.fieldOfView) * 0.5f),
				excludedSegEntity,
				out var segmentEnd,
				out hit))
			{
				return segmentEnd;
			}

			return null;
		}
	}
}