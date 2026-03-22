using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

namespace NodeController.Domain.Common
{
	/// <summary>
	/// Stores per-node modification data. CS2 equivalent of the CS1 NodeData class.
	/// In CS2, nodes are identified by Entity rather than ushort ID.
	/// </summary>
	public class NodeData
	{
		public const float MinShift = -32f;
		public const float MaxShift = 32f;

		public Entity NodeEntity { get; set; }
		public float3 Position { get; set; }

		public NodeStyle Style { get; private set; }
		public Mode Mode { get; set; } = Mode.Flat;

		public NodeStyleType StyleType
		{
			get => Style?.Type ?? NodeStyleType.Custom;
			set => Style = NodeStyle.Create(value, this);
		}

		public bool IsEndNode { get; set; }
		public bool IsMiddleNode { get; set; }
		public bool IsBendNode { get; set; }
		public bool IsTwoRoads { get; set; }
		public bool IsJunction { get; set; }
		public bool HasRoad { get; set; }
		public bool AllowSetMainRoad { get; set; }

		public float Shift { get; set; }

		public SegmentEndData FirstMainSegmentEnd { get; set; }
		public SegmentEndData SecondMainSegmentEnd { get; set; }

		/// <summary>
		/// All segment end data for this node.
		/// </summary>
		public List<SegmentEndData> SegmentEndDatas { get; set; } = new();

		/// <summary>
		/// Main segment end datas (first and second, if set).
		/// </summary>
		public IEnumerable<SegmentEndData> MainSegmentEndDatas
		{
			get
			{
				if (FirstMainSegmentEnd != null)
					yield return FirstMainSegmentEnd;
				if (SecondMainSegmentEnd != null)
					yield return SecondMainSegmentEnd;
			}
		}

		/// <summary>
		/// Bezier trajectory between the two main segment ends.
		/// </summary>
		public BezierTrajectory MainBezier
		{
			get
			{
				if (FirstMainSegmentEnd == null || SecondMainSegmentEnd == null)
					return default;

				var firstCenter = (FirstMainSegmentEnd.LeftSide.StartPos
					+ FirstMainSegmentEnd.RightSide.StartPos) * 0.5f;
				var firstDir = math.normalizesafe(
					FirstMainSegmentEnd.LeftSide.StartDir
					+ FirstMainSegmentEnd.RightSide.StartDir);

				var secondCenter = (SecondMainSegmentEnd.LeftSide.StartPos
					+ SecondMainSegmentEnd.RightSide.StartPos) * 0.5f;
				var secondDir = math.normalizesafe(
					SecondMainSegmentEnd.LeftSide.StartDir
					+ SecondMainSegmentEnd.RightSide.StartDir);

				return new BezierTrajectory(
					firstCenter, -firstDir, secondCenter, -secondDir,
					new BezierTrajectory.Data(true, true, true));
			}
		}

		public NodeData()
		{
			StyleType = NodeStyleType.Custom;
		}

		public NodeData(Entity nodeEntity, float3 position)
		{
			NodeEntity = nodeEntity;
			Position = position;
			StyleType = NodeStyleType.Custom;
		}

		/// <summary>
		/// Sets new main segment end pair.
		/// </summary>
		public void SetMain(Entity firstSegment, Entity secondSegment)
		{
			SegmentEndData newFirst = null;
			SegmentEndData newSecond = null;

			foreach (var segEnd in SegmentEndDatas)
			{
				if (segEnd.SegmentEntity == firstSegment)
					newFirst = segEnd;
				if (segEnd.SegmentEntity == secondSegment)
					newSecond = segEnd;
			}

			if (newFirst != null)
				FirstMainSegmentEnd = newFirst;
			if (newSecond != null)
				SecondMainSegmentEnd = newSecond;
		}
	}
}
