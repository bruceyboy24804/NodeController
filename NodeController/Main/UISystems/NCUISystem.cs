namespace NodeController.Main.UISystems {
	using Game.Tools;
	using Colossal.UI.Binding;
	using Unity.Entities;
	using NodeController.Extensions;
	using NodeController.Main.Tools;

	public partial class NCUISystem : ExtendedUISystemBase
	{
		private PrefixedLogger m_Log;
		private NodeControllerTool tool;
		private ToolSystem toolSystem;

		private ValueBindingHelper<bool>              isToolActive;
		private ValueBindingHelper<int>               currentModeType;
		private ValueBindingHelper<bool>              hasSelectedNode;
		private ValueBindingHelper<int>               selectedNodeModeValue;
		private ValueBindingHelper<float>             selectedNodeShift;
		private ValueBindingHelper<SegmentEndUIData[]> segmentEndDatas;

		private ValueBindingHelper<string>   nodeStyleType;
		private ValueBindingHelper<string[]>  availableStyleTypes;
		private ValueBindingHelper<bool>      supportFreeForm;
		private ValueBindingHelper<bool>   supportSlope;
		private ValueBindingHelper<bool>   supportStretch;
		private ValueBindingHelper<bool>   supportShift;
		private ValueBindingHelper<bool>   supportDeltaHeight;
		private ValueBindingHelper<bool>   supportFollowSlope;
		private ValueBindingHelper<bool>   supportCornerFlatEnd;
		private ValueBindingHelper<bool>   hasRoad;
		private ValueBindingHelper<bool>   underground;
		private ValueBindingHelper<bool>   isTwoRoads;

		private bool   m_LastIsToolActive;
		private int    m_LastCurrentModeType;
		private bool   m_LastHasSelectedNode;
		private int    m_LastSelectedNodeModeValue;
		private float  m_LastSelectedNodeShift;
		private string   m_LastNodeStyleType;
		private string[] m_LastAvailableStyleTypes;
		private bool     m_LastSupportFreeForm;
		private bool   m_LastSupportSlope;
		private bool   m_LastSupportStretch;
		private bool   m_LastSupportShift;
		private bool   m_LastSupportDeltaHeight;
		private bool   m_LastSupportFollowSlope;
		private bool   m_LastSupportCornerFlatEnd;
		private bool   m_LastHasRoad;
		private bool   m_LastUnderground;
		private bool   m_LastIsTwoRoads;
		private int    m_LastSegmentEndsHash;
		

		protected override bool UseKeyPrefixes => true;

		protected override void OnCreate()
		{
			base.OnCreate();

			m_Log = new PrefixedLogger(nameof(NCUISystem));
			m_Log.Debug("OnCreate()");

			tool = World.GetOrCreateSystemManaged<NodeControllerTool>();
			toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();

			isToolActive          = CreateBinding("isToolActive",          false);
			currentModeType       = CreateBinding("currentModeType",       0);
			hasSelectedNode       = CreateBinding("hasSelectedNode",       false);
			selectedNodeModeValue = CreateBinding("selectedNodeMode",      0);
			selectedNodeShift     = CreateBinding("selectedNodeShift",     0f);
			segmentEndDatas       = CreateBinding("segmentEnds",           System.Array.Empty<SegmentEndUIData>());

			nodeStyleType       = CreateBinding("nodeStyleType",       "");
			availableStyleTypes = CreateBinding("availableStyleTypes", System.Array.Empty<string>());
			supportFreeForm     = CreateBinding("supportFreeForm",     false);
			supportSlope        = CreateBinding("supportSlope",        false);
			supportStretch      = CreateBinding("supportStretch",      false);
			supportShift        = CreateBinding("supportShift",        false);
			supportDeltaHeight  = CreateBinding("supportDeltaHeight",  false);
			supportFollowSlope  = CreateBinding("supportFollowSlope",  false);
			supportCornerFlatEnd = CreateBinding("supportCornerFlatEnd", false);
			hasRoad             = CreateBinding("hasRoad",             false);
			underground      = CreateBinding("underground",      false);
			isTwoRoads       = CreateBinding("isTwoRoads",       false);

			CreateTrigger("selectTool", () =>
			{
				m_Log.Debug("HandleSelectTool()");
				toolSystem.activeTool = tool;
			});

			CreateTrigger("setKeepDefaults", () => tool.SetKeepDefaults());
			CreateTrigger("resetToDefault", () => tool.ResetToDefault());
			CreateTrigger("makeStraight", () =>
			{
				if (tool.SelectedNode == Entity.Null) return;
				tool.MakeStraightAll();
			});
			CreateTrigger<int>("resetSegmentEnd",
				(segIndex) => ResetSegmentEndByIndex(segIndex));

			CreateTrigger<int, float>("setOffset",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetOffset(seg, value)));
			CreateTrigger<int, float>("setShift",
				(segIndex, value) =>
				{
					if (segIndex == -1)
						SetShiftAll(value);
					else
					{
						var seg = GetSegEndByIndex(segIndex);
						if (seg != null) SetShift(seg, value);
					}
				});
			CreateTrigger<int, float>("setRotate",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetRotate(seg, value)));
			CreateTrigger<int, float>("setStretch",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetStretch(seg, value)));
			CreateTrigger<int, float>("setTwist",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetTwist(seg, value)));
			CreateTrigger<int, float>("setSlope",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetSlope(seg, value)));
			CreateTrigger<int, bool>("setFollowSlope",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetFollowSlope(seg, value)));
			CreateTrigger<int, bool>("setLeftFlatEnd",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => { seg.LeftFlatEnd = value; tool.Manager.RecalculateNode(tool.SelectedNode); tool.SyncAllSegmentEndsToECS(tool.SelectedNode); }));
			CreateTrigger<int, bool>("setRightFlatEnd",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => { seg.RightFlatEnd = value; tool.Manager.RecalculateNode(tool.SelectedNode); tool.SyncAllSegmentEndsToECS(tool.SelectedNode); }));
			CreateTrigger<int, float>("setDeltaHeight",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => SetDeltaHeight(seg, value)));
			CreateTrigger<int, int>("setSegmentMode",
				(segIndex, modeValue) => SetSegmentMode(segIndex, modeValue));
			CreateTrigger<int, int>("setCrosswalk",
				(segIndex, mode) => SetCrosswalk(segIndex, mode));

			CreateTrigger<float>("setNodeShift", (value) => SetNodeShift(value));
			CreateTrigger<int>("setNodeMode", (modeValue) => SetNodeMode(modeValue));
			CreateTrigger<string>("setNodeStyleType", (typeName) => SetNodeStyleType(typeName));
			CreateTrigger<int>("setAllCrosswalks",
				(mode) => SetAllCrosswalks(mode));

			CreateTrigger<bool>("setUnderground", (val) => tool.Underground = val);
			CreateTrigger<int>("setHoveredSegment", (segIndex) => tool.HoveredSegmentIndex = segIndex);

			CreateTrigger<int, float, float, float>("setLeftPosDelta",
				(segIndex, x, y, z) => { var seg = GetSegEndByIndex(segIndex); if (seg != null) { seg.LeftPosDelta = new UnityEngine.Vector3(x, y, z); tool.Manager.RecalculateNode(tool.SelectedNode); tool.SyncAllSegmentEndsToECS(tool.SelectedNode); } });
			CreateTrigger<int, float, float, float>("setRightPosDelta",
				(segIndex, x, y, z) => { var seg = GetSegEndByIndex(segIndex); if (seg != null) { seg.RightPosDelta = new UnityEngine.Vector3(x, y, z); tool.Manager.RecalculateNode(tool.SelectedNode); tool.SyncAllSegmentEndsToECS(tool.SelectedNode); } });
			CreateTrigger<int, float, float, float>("setLeftDirDelta",
				(segIndex, x, y, z) => { var seg = GetSegEndByIndex(segIndex); if (seg != null) { seg.LeftDirDelta = new UnityEngine.Vector3(x, y, z); tool.Manager.RecalculateNode(tool.SelectedNode); tool.SyncAllSegmentEndsToECS(tool.SelectedNode); } });
			CreateTrigger<int, float, float, float>("setRightDirDelta",
				(segIndex, x, y, z) => { var seg = GetSegEndByIndex(segIndex); if (seg != null) { seg.RightDirDelta = new UnityEngine.Vector3(x, y, z); tool.Manager.RecalculateNode(tool.SelectedNode); tool.SyncAllSegmentEndsToECS(tool.SelectedNode); } });

			CreateTrigger("calculateShiftByNearby",          () => tool.CalculateShiftByNearby());
			CreateTrigger("calculateShiftByIntersections",   () => tool.CalculateShiftByIntersections());
			CreateTrigger("setShiftBetweenIntersections",    () => tool.SetShiftBetweenIntersections());
			CreateTrigger("calculateTwistByNearby",          () => tool.CalculateTwistByNearby());
			CreateTrigger("calculateTwistByIntersections",   () => tool.CalculateTwistByIntersections());
			CreateTrigger("setTwistBetweenIntersections",    () => tool.SetTwistBetweenIntersections());

			CreateTrigger<string>("setHoveredCorridorButton", (name) => tool.HoveredCorridorButton = name);
			
		}

		protected override void OnUpdate()
		{
			PushChangedBindings();
			base.OnUpdate();
		}

		private void PushChangedBindings()
		{
			var toolActive = toolSystem.activeTool == tool;
			if (toolActive != m_LastIsToolActive)
			{
				m_LastIsToolActive = toolActive;
				isToolActive.Value = toolActive;
			}

			var modeType = (int)tool.CurrentModeType;
			if (modeType != m_LastCurrentModeType)
			{
				m_LastCurrentModeType = modeType;
				currentModeType.Value = modeType;
			}

			var hasNode = tool.SelectedNode != Entity.Null;
			if (hasNode != m_LastHasSelectedNode)
			{
				m_LastHasSelectedNode = hasNode;
				hasSelectedNode.Value = hasNode;
			}

			var ug = tool.Underground;
			if (ug != m_LastUnderground)
			{
				m_LastUnderground  = ug;
				underground.Value  = ug;
			}

			if (!hasNode)
			{
				if (m_LastSelectedNodeModeValue != 0)  { m_LastSelectedNodeModeValue  = 0;  selectedNodeModeValue.Value  = 0; }
				if (m_LastSelectedNodeShift     != 0f) { m_LastSelectedNodeShift      = 0f; selectedNodeShift.Value      = 0f; }
				if (m_LastNodeStyleType         != "") { m_LastNodeStyleType          = ""; nodeStyleType.Value          = ""; }
				if (m_LastAvailableStyleTypes?.Length > 0) { m_LastAvailableStyleTypes = System.Array.Empty<string>(); availableStyleTypes.Value = System.Array.Empty<string>(); }
				if (m_LastSupportFreeForm)   { m_LastSupportFreeForm   = false; supportFreeForm.Value   = false; }
				if (m_LastSupportSlope)         { m_LastSupportSlope         = false; supportSlope.Value         = false; }
				if (m_LastSupportStretch)       { m_LastSupportStretch       = false; supportStretch.Value       = false; }
				if (m_LastSupportShift)         { m_LastSupportShift         = false; supportShift.Value         = false; }
				if (m_LastSupportDeltaHeight)   { m_LastSupportDeltaHeight   = false; supportDeltaHeight.Value   = false; }
				if (m_LastSupportFollowSlope)   { m_LastSupportFollowSlope   = false; supportFollowSlope.Value   = false; }
				if (m_LastSupportCornerFlatEnd) { m_LastSupportCornerFlatEnd = false; supportCornerFlatEnd.Value = false; }
				if (m_LastHasRoad)              { m_LastHasRoad              = false; hasRoad.Value              = false; }
				if (m_LastIsTwoRoads)           { m_LastIsTwoRoads           = false; isTwoRoads.Value           = false; }
				if (m_LastSegmentEndsHash != 0)
				{
					m_LastSegmentEndsHash = 0;
					segmentEndDatas.Value = System.Array.Empty<SegmentEndUIData>();
				}
				return;
			}

			var modeVal = GetNodeModeValue();
			if (modeVal != m_LastSelectedNodeModeValue)
			{
				m_LastSelectedNodeModeValue = modeVal;
				selectedNodeModeValue.Value = modeVal;
			}

			var shift = GetNodeShift();
			if (shift != m_LastSelectedNodeShift)
			{
				m_LastSelectedNodeShift = shift;
				selectedNodeShift.Value = shift;
			}

			var styleType = GetNodeStyleTypeName();
			if (styleType != m_LastNodeStyleType)
			{
				m_LastNodeStyleType = styleType;
				nodeStyleType.Value = styleType;
			}

			var available = GetAvailableStyleTypeNames();
			if (!StringArrayEquals(available, m_LastAvailableStyleTypes))
			{
				m_LastAvailableStyleTypes = available;
				availableStyleTypes.Value = available;
			}

			var freeForm = GetSupportFreeForm();
			if (freeForm != m_LastSupportFreeForm)
			{
				m_LastSupportFreeForm  = freeForm;
				supportFreeForm.Value  = freeForm;
			}

			var slope = GetStyleFlag(s => s.SupportSlope);
			if (slope != m_LastSupportSlope)
			{
				m_LastSupportSlope  = slope;
				supportSlope.Value  = slope;
			}

			var stretch = GetStyleFlag(s => s.SupportStretch);
			if (stretch != m_LastSupportStretch)
			{
				m_LastSupportStretch  = stretch;
				supportStretch.Value  = stretch;
			}

			var sshift = GetStyleFlag(s => s.SupportShift);
			if (sshift != m_LastSupportShift)
			{
				m_LastSupportShift  = sshift;
				supportShift.Value  = sshift;
			}

			var deltaHeight = GetStyleFlag(s => s.SupportDeltaHeight);
			if (deltaHeight != m_LastSupportDeltaHeight)
			{
				m_LastSupportDeltaHeight  = deltaHeight;
				supportDeltaHeight.Value  = deltaHeight;
			}

			var followSlope = GetStyleFlag(s => s.SupportFollowMainSlope);
			if (followSlope != m_LastSupportFollowSlope)
			{
				m_LastSupportFollowSlope  = followSlope;
				supportFollowSlope.Value  = followSlope;
			}

			var cornerFlatEnd = GetStyleFlag(s => s.SupportCornerFlatEnd);
			if (cornerFlatEnd != m_LastSupportCornerFlatEnd)
			{
				m_LastSupportCornerFlatEnd  = cornerFlatEnd;
				supportCornerFlatEnd.Value  = cornerFlatEnd;
			}

			var road = GetHasRoad();
			if (road != m_LastHasRoad)
			{
				m_LastHasRoad  = road;
				hasRoad.Value  = road;
			}

			var twoRoads = tool.SelectedNode != Unity.Entities.Entity.Null
				&& tool.Manager.GetOrCreateNodeData(tool.SelectedNode).IsTwoRoads;
			if (twoRoads != m_LastIsTwoRoads)
			{
				m_LastIsTwoRoads  = twoRoads;
				isTwoRoads.Value  = twoRoads;
			}

			var segHash = GetSegmentEndsHash();
			if (segHash != m_LastSegmentEndsHash)
			{
				m_LastSegmentEndsHash = segHash;
				segmentEndDatas.Value = GetSegmentEndDatas();
			}
		}

		protected override void OnDestroy()
		{
			m_Log.Debug("OnDestroy()");
			base.OnDestroy();
		}
	}
}
