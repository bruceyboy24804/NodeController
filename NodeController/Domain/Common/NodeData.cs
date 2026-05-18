namespace NodeController.Domain.Common {
	using Unity.Entities;
	using Unity.Mathematics;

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
			set
			{
				if (IsPossibleType(value))
					Style = NodeStyle.Create(value, this);
			}
		}

		/// <summary>Forces the style type without IsPossibleType validation. Used by the
		/// manager's auto-detection which has already determined the correct type.</summary>
		internal void SetStyleTypeDirect(NodeStyleType value) =>
			Style = NodeStyle.Create(value, this);

		public bool IsEndNode { get; set; }
		public bool IsMiddleNode { get; set; }
		public bool IsBendNode { get; set; }
		public bool IsTwoRoads { get; set; }
		public bool IsJunction { get; set; }
		public bool HasRoad { get; set; }
		public bool AllowSetMainRoad { get; set; }

		// True when the node's geometry has a pedestrian crossing (detected from PathwayComposition).
		public bool HasCrosswalk { get; set; }

		/// <summary>Returns true when <paramref name="type"/> is a valid choice for this node's
		/// current geometry. Mirrors the CS1 NodeData.IsPossibleType logic.</summary>
		public bool IsPossibleType(NodeStyleType type)
		{
			// The current style is always a valid choice (keeps it selectable as default).
			if (type == (Style?.Type ?? NodeStyleType.Custom))
				return true;

			return type switch
			{
				// End nodes can only use the End style.
				NodeStyleType.End      => IsEndNode,

				// Middle and Stretch require 2 straight (non-bend) roads.
				NodeStyleType.Middle   => IsTwoRoads && !IsBendNode,
				NodeStyleType.Stretch  => IsTwoRoads && !IsBendNode,

				// Bend requires any 2-road node.
				NodeStyleType.Bend     => IsTwoRoads,

				// UTurn requires 2 roads.
				NodeStyleType.UTurn    => IsTwoRoads,

				// Crossing requires 2 straight roads with a pedestrian crossing present.
				NodeStyleType.Crossing => IsTwoRoads && !IsBendNode && HasCrosswalk,

				// Custom is available to any multi-segment node.
				NodeStyleType.Custom   => !IsEndNode,

				_ => false,
			};
		}

		public float Shift { get; set; }

		public bool HideNodeMarkings { get; set; }

		public SegmentEndData FirstMainSegmentEnd { get; set; }
		public SegmentEndData SecondMainSegmentEnd { get; set; }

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

		public NodeData(Entity nodeEntity, float3 position)
		{
			NodeEntity = nodeEntity;
			Position = position;
			StyleType = NodeStyleType.Custom;
		}

		public void SetMain(SegmentEndData first, SegmentEndData second)
		{
			if (first != null)
				FirstMainSegmentEnd = first;
			if (second != null)
				SecondMainSegmentEnd = second;
		}
	}
}
