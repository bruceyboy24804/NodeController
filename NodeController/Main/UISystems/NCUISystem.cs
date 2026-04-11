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

		private ValueBindingHelper<string> nodeStyleType;
		private ValueBindingHelper<bool>   supportFreeForm;
		private ValueBindingHelper<bool>   supportSlope;
		private ValueBindingHelper<bool>   supportStretch;
		private ValueBindingHelper<bool>   supportShift;
		private ValueBindingHelper<bool>   hasRoad;
		private ValueBindingHelper<bool>   underground;

		private bool   m_LastIsToolActive;
		private int    m_LastCurrentModeType;
		private bool   m_LastHasSelectedNode;
		private int    m_LastSelectedNodeModeValue;
		private float  m_LastSelectedNodeShift;
		private string m_LastNodeStyleType;
		private bool   m_LastSupportFreeForm;
		private bool   m_LastSupportSlope;
		private bool   m_LastSupportStretch;
		private bool   m_LastSupportShift;
		private bool   m_LastHasRoad;
		private bool   m_LastUnderground;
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

			nodeStyleType    = CreateBinding("nodeStyleType",    "");
			supportFreeForm  = CreateBinding("supportFreeForm",  false);
			supportSlope     = CreateBinding("supportSlope",     false);
			supportStretch   = CreateBinding("supportStretch",   false);
			supportShift     = CreateBinding("supportShift",     false);
			hasRoad          = CreateBinding("hasRoad",          false);
			underground      = CreateBinding("underground",      false);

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
				SetSegEndValue(-1, (seg) => seg.MakeStraight());
				tool.Manager.RecalculateNode(tool.SelectedNode);
				tool.SyncAllSegmentEndsToECS(tool.SelectedNode);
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
			CreateTrigger<int, int>("setSegmentMode",
				(segIndex, modeValue) => SetSegmentMode(segIndex, modeValue));
			CreateTrigger<int, int>("setCrosswalk",
				(segIndex, mode) => SetCrosswalk(segIndex, mode));

			CreateTrigger<float>("setNodeShift", (value) => SetNodeShift(value));
			CreateTrigger<int>("setNodeMode", (modeValue) => SetNodeMode(modeValue));
			CreateTrigger<int>("setAllCrosswalks",
				(mode) => SetAllCrosswalks(mode));

			CreateTrigger<bool>("setUnderground", (val) => tool.Underground = val);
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
				if (m_LastSupportFreeForm)   { m_LastSupportFreeForm   = false; supportFreeForm.Value   = false; }
				if (m_LastSupportSlope)      { m_LastSupportSlope      = false; supportSlope.Value      = false; }
				if (m_LastSupportStretch)    { m_LastSupportStretch    = false; supportStretch.Value    = false; }
				if (m_LastSupportShift)      { m_LastSupportShift      = false; supportShift.Value      = false; }
				if (m_LastHasRoad)           { m_LastHasRoad           = false; hasRoad.Value           = false; }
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

			var road = GetHasRoad();
			if (road != m_LastHasRoad)
			{
				m_LastHasRoad  = road;
				hasRoad.Value  = road;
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
