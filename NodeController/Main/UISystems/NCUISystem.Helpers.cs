namespace NodeController.Main.UISystems {
	using Game.Net;
	using Colossal.UI.Binding;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Extensions;

	/// <summary>
	/// Partial class: getter helpers and data conversion methods.
	/// These feed the GetterValueBindings declared in NCUISystem.cs.
	/// </summary>
	public partial class NCUISystem
	{
		// =================================================================
		// Getter helpers
		// =================================================================

		private int GetEdgeCount()
		{
			if (tool.SelectedNode == Entity.Null) return 0;
			var segEnds = tool.Manager
				.GetSegmentEnds(tool.SelectedNode);
			return segEnds?.Count ?? 0;
		}

		private int GetNodeModeValue()
		{
			if (tool.SelectedNode == Entity.Null) return 0;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return (int)nodeData.Mode;
		}

		private float GetNodeShift()
		{
			if (tool.SelectedNode == Entity.Null) return 0f;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return nodeData.Shift;
		}

		private string GetNodeStyleTypeName()
		{
			if (tool.SelectedNode == Entity.Null) return "";
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return nodeData.StyleType.ToString();
		}

		private bool GetSupportFreeForm()
		{
			if (tool.SelectedNode == Entity.Null) return false;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return nodeData.Style.SupportsFreeForm;
		}

		private bool GetStyleFlag(System.Func<NodeStyle, SupportOption> selector)
		{
			if (tool.SelectedNode == Entity.Null) return false;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return selector(nodeData.Style) != SupportOption.None;
		}

		private bool GetHasRoad()
		{
			if (tool.SelectedNode == Entity.Null) return false;
			var nodeData = tool.Manager
				.GetOrCreateNodeData(tool.SelectedNode);
			return nodeData.HasRoad;
		}

		private SegmentEndUIData[] GetSegmentEndDatas()
		{
			if (tool.SelectedNode == Entity.Null)
				return System.Array.Empty<SegmentEndUIData>();

			var segEnds = tool.Manager
				.GetSegmentEnds(tool.SelectedNode);
			if (segEnds == null || segEnds.Count == 0)
				return System.Array.Empty<SegmentEndUIData>();

			var result = new SegmentEndUIData[segEnds.Count];
			for (int i = 0; i < segEnds.Count; i++)
				result[i] = SegmentEndUIData.From(segEnds[i], i, EntityManager);

			return result;
		}

		/// <summary>
		/// Cheap hash of the current segment end state for change detection.
		/// Covers count, offset, shift, rotate, stretch, mode, crosswalk, and isModified.
		/// </summary>
		private int GetSegmentEndsHash()
		{
			if (tool.SelectedNode == Entity.Null) return 0;
			var segEnds = tool.Manager.GetSegmentEnds(tool.SelectedNode);
			if (segEnds == null || segEnds.Count == 0) return 0;

			var h = new System.HashCode();
			h.Add(segEnds.Count);
			for (int i = 0; i < segEnds.Count; i++)
			{
				var s = segEnds[i];
				h.Add(s.Offset);
				h.Add(s.Shift);
				h.Add(s.RotateAngle);
				h.Add(s.Stretch);
				h.Add((int)s.Mode);
				h.Add((int)s.CrosswalkMode);
				h.Add(s.IsModified);
			}
			return h.ToHashCode();
		}
	}

	/// <summary>
	/// DTO sent to the UI representing one segment end's state.
	/// Implements IJsonWritable (NetworkTools pattern) for explicit,
	/// efficient serialization instead of reflection-based writing.
	/// </summary>
	public class SegmentEndUIData : IJsonWritable
	{
		public int Index { get; set; }
		public int EntityIndex { get; set; }
		public bool IsStartNode { get; set; }

		/// <summary>Longitudinal offset along segment tangent (meters).</summary>
		public float Offset { get; set; }

		/// <summary>Lateral shift perpendicular to segment (meters).</summary>
		public float Shift { get; set; }

		/// <summary>Rotation angle of the control handle (degrees).</summary>
		public float Rotate { get; set; }

		/// <summary>Stretch factor (1 = default, shown as percentage).</summary>
		public float Stretch { get; set; }

		public bool IsModified { get; set; }
		public int CrosswalkMode { get; set; }

		/// <summary>
		/// Explicit JSON serialization (NetworkTools IJsonWritable pattern).
		/// Avoids reflection overhead from GenericUIWriter for this hot-path DTO.
		/// </summary>
		public void Write(IJsonWriter writer)
		{
			writer.TypeBegin(GetType().FullName);

			writer.PropertyName("Index");
			writer.Write(Index);

			writer.PropertyName("EntityIndex");
			writer.Write(EntityIndex);

			writer.PropertyName("IsStartNode");
			writer.Write(IsStartNode);

			writer.PropertyName("Offset");
			writer.Write(Offset);

			writer.PropertyName("Shift");
			writer.Write(Shift);

			writer.PropertyName("Rotate");
			writer.Write(Rotate);

			writer.PropertyName("Stretch");
			writer.Write(Stretch);

			writer.PropertyName("IsModified");
			writer.Write(IsModified);

			writer.PropertyName("CrosswalkMode");
			writer.Write(CrosswalkMode);

			writer.TypeEnd();
		}

		public static SegmentEndUIData From(
			SegmentEndData seg, int index, EntityManager em)
		{
			float offset = 0f, shift = 0f, rotate = 0f;

			if (em.HasComponent<Curve>(seg.SegmentEntity))
			{
				// Tangent from original (unmodified) direction
				float3 origTangent = math.normalizesafe(
					seg.OriginalControlPoint - seg.OriginalEndpoint);
				origTangent.y = 0;
				origTangent = math.normalizesafe(origTangent);
				float3 perp = new float3(-origTangent.z, 0, origTangent.x);

				// Project endpoint delta onto tangent/perp
				offset = math.dot(seg.EndpointDelta, origTangent);
				shift = math.dot(seg.EndpointDelta, perp);

				// Compute rotation angle between original and modified tangent
				float3 baseTan = math.normalizesafe(
					seg.OriginalControlPoint - seg.OriginalEndpoint);
				float3 modTan = math.normalizesafe(
					seg.ControlPoint - seg.Endpoint);

				// Signed angle in XZ plane
				float cross = baseTan.x * modTan.z - baseTan.z * modTan.x;
				float dot = baseTan.x * modTan.x + baseTan.z * modTan.z;
				rotate = math.degrees(math.atan2(cross, dot));
			}

			return new SegmentEndUIData
			{
				Index = index,
				EntityIndex = seg.SegmentEntity.Index,
				IsStartNode = seg.IsStartNode,
				Offset = offset,
				Shift = shift,
				Rotate = rotate,
				Stretch = seg.Stretch,
				IsModified = seg.IsModified,
				CrosswalkMode = (int)seg.CrosswalkMode,
			};
		}
	}
}
