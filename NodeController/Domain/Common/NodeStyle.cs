namespace NodeController.Domain.Common {
	public abstract class NodeStyle
	{

		public const float MinOffset = -50f;
		public const float MaxOffset = 100f;
		public const float MinRotate = -80f;
		public const float MaxRotate = 80f;

		public abstract NodeStyleType Type { get; }


		public virtual SupportOption SupportMode => SupportOption.None;
		public virtual SupportOption SupportOffset => SupportOption.None;
		public virtual SupportOption SupportShift => SupportOption.None;
		public virtual SupportOption SupportRotate => SupportOption.None;
		public virtual SupportOption SupportSlope => SupportOption.None;
		public virtual SupportOption SupportStretch => SupportOption.None;
		public virtual SupportOption SupportMarking => SupportOption.None;
		public virtual SupportOption SupportCollision => SupportOption.None;
		public virtual SupportOption SupportForceNodeless => SupportOption.None;
		public virtual SupportOption SupportFollowMainSlope => SupportOption.None;
		public virtual SupportOption SupportDeltaHeight => SupportOption.None;
		public virtual SupportOption SupportCornerDelta => SupportOption.None;
		public virtual SupportOption SupportCornerFlatEnd => SupportOption.None;


		public virtual bool SupportsFlat => true;
		public virtual bool SupportsSlope => true;
		public virtual bool SupportsFreeForm => false;
		public virtual bool IsMoveable => false;
		public virtual bool SupportTrafficLights => false;
		public virtual bool ForceKeepDefault => false;
		public virtual bool NeedFixDirection => true;


		public virtual float DefaultOffset => 0f;
		public virtual float AdditionalOffset => 0f;
		public virtual Mode DefaultMode => Mode.Flat;
		public virtual float DefaultRotate => 0f;
		public virtual float DefaultSlope => 0f;
		public virtual float DefaultShift => 0f;
		public virtual float DefaultStretch => 1f;
		public virtual UnityEngine.Vector3 DefaultPosDelta => UnityEngine.Vector3.zero;
		public virtual UnityEngine.Vector3 DefaultDirDelta => UnityEngine.Vector3.zero;
		public virtual bool DefaultFlatEnd => false;
		public virtual bool DefaultNoMarking => false;
		public virtual bool DefaultForceNodeLess => false;
		public virtual bool DefaultFollowSlope => true;
		public virtual float DefaultDeltaHeight => 0f;

		public virtual bool IsMoveableEnds => IsMoveable;

		public virtual bool GetDefaultCollision(SegmentEndData segEnd) => true;


		public static NodeStyle Create(NodeStyleType type, NodeData data)
		{
			return type switch
			{
				NodeStyleType.End => new EndNodeStyle(data),
				NodeStyleType.Middle => new MiddleNodeStyle(data),
				NodeStyleType.Bend => new BendNodeStyle(data),
				NodeStyleType.Stretch => new StretchNodeStyle(data),
				NodeStyleType.Crossing => new CrossingNodeStyle(data),
				NodeStyleType.UTurn => new UTurnNodeStyle(data),
				NodeStyleType.Custom => new CustomNodeStyle(data),
				_ => new CustomNodeStyle(data),
			};
		}
	}

	public class EndNodeStyle : NodeStyle
	{
		private readonly NodeData _data;
		public EndNodeStyle(NodeData data) { this._data = data; }

		public override NodeStyleType Type => NodeStyleType.End;
		public override bool SupportsFreeForm => true;
		public override SupportOption SupportMode => SupportOption.Full;
		public override SupportOption SupportOffset =>
			_data.Mode == Mode.FreeForm ? SupportOption.Individually : SupportOption.None;
		public override SupportOption SupportRotate =>
			_data.Mode == Mode.FreeForm ? SupportOption.Individually : SupportOption.Full;
		public override SupportOption SupportShift =>
			_data.Mode == Mode.FreeForm ? SupportOption.Individually : SupportOption.Full;
		public override SupportOption SupportSlope => SupportOption.Full;
		public override SupportOption SupportStretch =>
			_data.Mode == Mode.FreeForm ? SupportOption.Individually : SupportOption.Full;
		public override SupportOption SupportDeltaHeight => SupportOption.Full;
		public override SupportOption SupportCornerDelta =>
			_data.Mode == Mode.FreeForm ? SupportOption.Individually : SupportOption.None;
		public override SupportOption SupportCornerFlatEnd =>
			_data.Mode == Mode.FreeForm ? SupportOption.Individually : SupportOption.None;
		public override bool SupportTrafficLights => true;
		public override bool IsMoveable => true;
	}

	public class MiddleNodeStyle : NodeStyle
	{
		private readonly NodeData _data;
		public MiddleNodeStyle(NodeData data) { this._data = data; }

		public override NodeStyleType Type => NodeStyleType.Middle;
		public override bool SupportsFreeForm => true;
		public override SupportOption SupportMode => SupportOption.Full;
		public override SupportOption SupportOffset =>
			_data.Mode == Mode.FreeForm ? SupportOption.Individually : SupportOption.None;
		public override SupportOption SupportRotate =>
			_data.Mode == Mode.FreeForm ? SupportOption.Individually : SupportOption.None;
		public override SupportOption SupportSlope => SupportOption.Full;
		public override SupportOption SupportShift => SupportOption.Full;
		public override SupportOption SupportStretch => SupportOption.Full;
		public override SupportOption SupportDeltaHeight =>
			_data.Mode == Mode.FreeForm ? SupportOption.Full : SupportOption.None;
		public override SupportOption SupportCornerDelta =>
			_data.Mode == Mode.FreeForm ? SupportOption.Individually : SupportOption.None;
		public override SupportOption SupportCornerFlatEnd =>
			_data.Mode == Mode.FreeForm ? SupportOption.Individually : SupportOption.None;
		public override Mode DefaultMode => Mode.Slope;
		public override bool NeedFixDirection => false;
		public override bool IsMoveable => _data.Mode == Mode.FreeForm;
	}

	public class BendNodeStyle : NodeStyle
	{
		public BendNodeStyle(NodeData data) { }

		public override NodeStyleType Type => NodeStyleType.Bend;
		public override float DefaultOffset => 8f;
		public override float AdditionalOffset => 2f;
		public override bool SupportsFreeForm => true;
		public override SupportOption SupportMode => SupportOption.Full;
		public override SupportOption SupportOffset => SupportOption.Full;
		public override SupportOption SupportRotate => SupportOption.Full;
		public override SupportOption SupportSlope => SupportOption.Full;
		public override SupportOption SupportShift => SupportOption.Full;
		public override SupportOption SupportStretch => SupportOption.Full;
		public override SupportOption SupportDeltaHeight => SupportOption.Full;
		public override SupportOption SupportCornerDelta => SupportOption.Individually;
		public override SupportOption SupportCornerFlatEnd => SupportOption.Full;
		public override bool IsMoveable => true;
	}

	public class StretchNodeStyle : NodeStyle
	{
		public StretchNodeStyle(NodeData data) { }

		public override NodeStyleType Type => NodeStyleType.Stretch;
		public override float DefaultOffset => 8f;
		public override float AdditionalOffset => 2f;
		public override bool SupportsFreeForm => true;
		public override SupportOption SupportMode => SupportOption.Full;
		public override SupportOption SupportOffset => SupportOption.Full;
		public override SupportOption SupportRotate => SupportOption.Full;
		public override SupportOption SupportSlope => SupportOption.Full;
		public override SupportOption SupportShift => SupportOption.Full;
		public override SupportOption SupportStretch => SupportOption.Full;
		public override SupportOption SupportDeltaHeight => SupportOption.Full;
		public override SupportOption SupportCornerDelta => SupportOption.Individually;
		public override SupportOption SupportCornerFlatEnd => SupportOption.Full;
		public override bool IsMoveable => true;
	}

	public class CrossingNodeStyle : NodeStyle
	{
		public CrossingNodeStyle(NodeData data) { }

		public override NodeStyleType Type => NodeStyleType.Crossing;
		public override float DefaultOffset => 2f;
		public override SupportOption SupportMode => SupportOption.Full;
		public override SupportOption SupportShift => SupportOption.Full;
		public override SupportOption SupportStretch => SupportOption.Full;
		public override SupportOption SupportMarking => SupportOption.Full;
		public override bool ForceKeepDefault => true;
		public override bool SupportTrafficLights => true;
		public override bool NeedFixDirection => false;
	}

	public class UTurnNodeStyle : NodeStyle
	{
		public UTurnNodeStyle(NodeData data) { }

		public override NodeStyleType Type => NodeStyleType.UTurn;
		public override float DefaultOffset => 8f;
		public override SupportOption SupportShift => SupportOption.Full;
		public override SupportOption SupportStretch => SupportOption.Full;
		public override SupportOption SupportMarking => SupportOption.Full;
		public override SupportOption SupportMode => SupportOption.Full;
		public override bool SupportTrafficLights => true;
		public override bool ForceKeepDefault => true;
		public override bool NeedFixDirection => false;
	}

	public class CustomNodeStyle : NodeStyle
	{
		public CustomNodeStyle(NodeData data) { }

		public override NodeStyleType Type => NodeStyleType.Custom;
		public override float DefaultOffset => 8f;
		public override float AdditionalOffset => 2f;
		public override bool SupportsFreeForm => true;
		public override SupportOption SupportMode => SupportOption.Full;
		public override SupportOption SupportOffset => SupportOption.Full;
		public override SupportOption SupportShift => SupportOption.Full;
		public override SupportOption SupportRotate => SupportOption.Full;
		public override SupportOption SupportSlope => SupportOption.Full;
		public override SupportOption SupportStretch => SupportOption.Full;
		public override SupportOption SupportMarking => SupportOption.Full;
		public override SupportOption SupportCollision => SupportOption.Full;
		public override SupportOption SupportForceNodeless => SupportOption.Full;
		public override SupportOption SupportFollowMainSlope => SupportOption.Full;
		public override SupportOption SupportDeltaHeight => SupportOption.Full;
		public override SupportOption SupportCornerDelta => SupportOption.Individually;
		public override SupportOption SupportCornerFlatEnd => SupportOption.Full;
		public override bool IsMoveable => true;
		public override bool SupportTrafficLights => true;
	}
}
