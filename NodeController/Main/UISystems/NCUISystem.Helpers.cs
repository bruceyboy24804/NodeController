namespace NodeController.Main.UISystems {
	using Game.Net;
	using Colossal.UI.Binding;
	using Unity.Entities;
	using Unity.Mathematics;
	using NodeController.Domain.Common;
	using NodeController.Extensions;

	public partial class NCUISystem
	{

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

		private string[] GetAvailableStyleTypeNames()
		{
			if (tool.SelectedNode == Entity.Null) return System.Array.Empty<string>();
			var nodeData = tool.Manager.GetOrCreateNodeData(tool.SelectedNode);
			var all = (NodeStyleType[])System.Enum.GetValues(typeof(NodeStyleType));
			var result = new System.Collections.Generic.List<string>(all.Length);
			foreach (var t in all)
				if (nodeData.IsPossibleType(t))
					result.Add(t.ToString());
			return result.ToArray();
		}

		private static bool StringArrayEquals(string[] a, string[] b)
		{
			if (a == b) return true;
			if (a == null || b == null || a.Length != b.Length) return false;
			for (int i = 0; i < a.Length; i++)
				if (a[i] != b[i]) return false;
			return true;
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
				result[i] = SegmentEndUIData.From(segEnds[i], i);

			return result;
		}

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
				h.Add(s.RawOffsetValue);
				h.Add(s.MinOffset);
				h.Add(s.MaxOffset);
				h.Add(s.Shift);
				h.Add(s.RotateAngle);
				h.Add(s.MinRotateAngle);
				h.Add(s.MaxRotateAngle);
				h.Add(s.Stretch);
				h.Add(s.Twist);
				h.Add(s.SlopeAngle);
				h.Add(s.DeltaHeight);
				h.Add((int)s.Mode);
				h.Add((int)s.CrosswalkMode);
				h.Add(s.IsMainRoad);
				h.Add(s.FollowSlope);
				h.Add(s.LeftFlatEnd);
				h.Add(s.RightFlatEnd);
				h.Add(s.LeftPosDelta.x); h.Add(s.LeftPosDelta.y); h.Add(s.LeftPosDelta.z);
				h.Add(s.LeftDirDelta.x); h.Add(s.LeftDirDelta.y); h.Add(s.LeftDirDelta.z);
				h.Add(s.RightPosDelta.x); h.Add(s.RightPosDelta.y); h.Add(s.RightPosDelta.z);
				h.Add(s.RightDirDelta.x); h.Add(s.RightDirDelta.y); h.Add(s.RightDirDelta.z);
				h.Add(s.IsModified);
			}
			return h.ToHashCode();
		}
	}

	public class SegmentEndUIData : IJsonWritable
	{
		public int Index { get; set; }
		public int EntityIndex { get; set; }
		public bool IsStartNode { get; set; }

		public float Offset { get; set; }
		public float MinOffset { get; set; }
		public float MaxOffset { get; set; }

		public float Shift { get; set; }

		public float Rotate { get; set; }
		public float MinRotate { get; set; }
		public float MaxRotate { get; set; }

		public float Stretch { get; set; }

		public float Twist { get; set; }

		public float Slope { get; set; }

		public float DeltaHeight { get; set; }

		public bool IsModified { get; set; }
		public int CrosswalkMode { get; set; }
		public bool IsMainRoad { get; set; }
		public bool FollowSlope { get; set; }
		public bool LeftFlatEnd { get; set; }
		public bool RightFlatEnd { get; set; }

		// FreeForm corner deltas — PosDelta: x=forward, z=lateral, y=elevation
		// DirDelta: x=rotate(yaw°), y=slope(pitch°), z=distance multiplier
		public float LeftPosDeltaX { get; set; }
		public float LeftPosDeltaY { get; set; }
		public float LeftPosDeltaZ { get; set; }
		public float LeftDirDeltaX { get; set; }
		public float LeftDirDeltaY { get; set; }
		public float LeftDirDeltaZ { get; set; }
		public float RightPosDeltaX { get; set; }
		public float RightPosDeltaY { get; set; }
		public float RightPosDeltaZ { get; set; }
		public float RightDirDeltaX { get; set; }
		public float RightDirDeltaY { get; set; }
		public float RightDirDeltaZ { get; set; }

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
			writer.PropertyName("MinOffset");
			writer.Write(MinOffset);
			writer.PropertyName("MaxOffset");
			writer.Write(MaxOffset);

			writer.PropertyName("Shift");
			writer.Write(Shift);

			writer.PropertyName("Rotate");
			writer.Write(Rotate);
			writer.PropertyName("MinRotate");
			writer.Write(MinRotate);
			writer.PropertyName("MaxRotate");
			writer.Write(MaxRotate);

			writer.PropertyName("Stretch");
			writer.Write(Stretch);

			writer.PropertyName("Twist");
			writer.Write(Twist);

			writer.PropertyName("Slope");
			writer.Write(Slope);

			writer.PropertyName("DeltaHeight");
			writer.Write(DeltaHeight);

			writer.PropertyName("IsModified");
			writer.Write(IsModified);

			writer.PropertyName("CrosswalkMode");
			writer.Write(CrosswalkMode);

			writer.PropertyName("IsMainRoad");
			writer.Write(IsMainRoad);

			writer.PropertyName("FollowSlope");
			writer.Write(FollowSlope);

			writer.PropertyName("LeftFlatEnd");
			writer.Write(LeftFlatEnd);
			writer.PropertyName("RightFlatEnd");
			writer.Write(RightFlatEnd);

			writer.PropertyName("LeftPosDeltaX"); writer.Write(LeftPosDeltaX);
			writer.PropertyName("LeftPosDeltaY"); writer.Write(LeftPosDeltaY);
			writer.PropertyName("LeftPosDeltaZ"); writer.Write(LeftPosDeltaZ);
			writer.PropertyName("LeftDirDeltaX"); writer.Write(LeftDirDeltaX);
			writer.PropertyName("LeftDirDeltaY"); writer.Write(LeftDirDeltaY);
			writer.PropertyName("LeftDirDeltaZ"); writer.Write(LeftDirDeltaZ);
			writer.PropertyName("RightPosDeltaX"); writer.Write(RightPosDeltaX);
			writer.PropertyName("RightPosDeltaY"); writer.Write(RightPosDeltaY);
			writer.PropertyName("RightPosDeltaZ"); writer.Write(RightPosDeltaZ);
			writer.PropertyName("RightDirDeltaX"); writer.Write(RightDirDeltaX);
			writer.PropertyName("RightDirDeltaY"); writer.Write(RightDirDeltaY);
			writer.PropertyName("RightDirDeltaZ"); writer.Write(RightDirDeltaZ);

			writer.TypeEnd();
		}

		public static SegmentEndUIData From(SegmentEndData seg, int index)
		{
			float offset = seg.RawOffsetValue;
			float shift  = seg.RawShiftValue;
			float rotate = seg.RawRotateValue;

			return new SegmentEndUIData
			{
				Index = index,
				EntityIndex = seg.SegmentEntity.Index,
				IsStartNode = seg.IsStartNode,
				Offset = offset,
				MinOffset = seg.MinOffset,
				MaxOffset = seg.MaxOffset,
				Shift = shift,
				Rotate = rotate,
				MinRotate = seg.MinRotateAngle,
				MaxRotate = seg.MaxRotateAngle,
				Stretch = seg.Stretch,
				Twist = seg.Twist,
				Slope = seg.SlopeAngle,
				DeltaHeight = seg.DeltaHeight,
				IsModified = seg.IsModified,
				CrosswalkMode = (int)seg.CrosswalkMode,
				IsMainRoad = seg.IsMainRoad,
				FollowSlope = seg.FollowSlope ?? true,
				LeftFlatEnd = seg.LeftFlatEnd ?? false,
				RightFlatEnd = seg.RightFlatEnd ?? false,
				LeftPosDeltaX = seg.LeftPosDelta.x,
				LeftPosDeltaY = seg.LeftPosDelta.y,
				LeftPosDeltaZ = seg.LeftPosDelta.z,
				LeftDirDeltaX = seg.LeftDirDelta.x,
				LeftDirDeltaY = seg.LeftDirDelta.y,
				LeftDirDeltaZ = seg.LeftDirDelta.z,
				RightPosDeltaX = seg.RightPosDelta.x,
				RightPosDeltaY = seg.RightPosDelta.y,
				RightPosDeltaZ = seg.RightPosDelta.z,
				RightDirDeltaX = seg.RightDirDelta.x,
				RightDirDeltaY = seg.RightDirDelta.y,
				RightDirDeltaZ = seg.RightDirDelta.z,
			};
		}
	}
}
