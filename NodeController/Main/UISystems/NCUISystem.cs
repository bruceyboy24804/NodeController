namespace NodeController.Main.UISystems {
	using Game.Tools;
	using Colossal.UI.Binding;
	using Unity.Entities;
	using UnityEngine.InputSystem;
	using NodeController.Extensions;
	using NodeController.Main.Tools;

	public partial class NCUISystem : ExtendedUISystemBase
	{
		private PrefixedLogger _mLog;
		private NodeControllerTool _tool;
		private ToolSystem _toolSystem;

		private ValueBindingHelper<bool>              _isToolActive;
		private ValueBindingHelper<int>               _currentModeType;
		private ValueBindingHelper<bool>              _hasSelectedNode;
		private ValueBindingHelper<int>               _selectedNodeModeValue;
		private ValueBindingHelper<float>             _selectedNodeShift;
		private ValueBindingHelper<SegmentEndUIData[]> _segmentEndDatas;

		private ValueBindingHelper<string>   _nodeStyleType;
		private ValueBindingHelper<string[]>  _availableStyleTypes;
		private ValueBindingHelper<bool>      _supportFreeForm;
		private ValueBindingHelper<bool>   _supportSlope;
		private ValueBindingHelper<bool>   _supportStretch;
		private ValueBindingHelper<bool>   _supportShift;
		private ValueBindingHelper<bool>   _supportDeltaHeight;
		private ValueBindingHelper<bool>   _supportFollowSlope;
		private ValueBindingHelper<bool>   _supportCornerFlatEnd;
		private ValueBindingHelper<bool>   _hasRoad;
		private ValueBindingHelper<bool>   _underground;
		private ValueBindingHelper<bool>   _isTwoRoads;

		private bool   _mLastIsToolActive;
		private int    _mLastCurrentModeType;
		private bool   _mLastHasSelectedNode;
		private int    _mLastSelectedNodeModeValue;
		private float  _mLastSelectedNodeShift;
		private string   _mLastNodeStyleType;
		private string[] _mLastAvailableStyleTypes;
		private bool     _mLastSupportFreeForm;
		private bool   _mLastSupportSlope;
		private bool   _mLastSupportStretch;
		private bool   _mLastSupportShift;
		private bool   _mLastSupportDeltaHeight;
		private bool   _mLastSupportFollowSlope;
		private bool   _mLastSupportCornerFlatEnd;
		private bool   _mLastHasRoad;
		private bool   _mLastUnderground;
		private bool   _mLastIsTwoRoads;
		private int    _mLastSegmentEndsHash;
		
		private ValueBindingHelper<ButtonPosition> _panelPositionBinding;
		private bool _toggleHotkeyHeld;
		

		protected override bool UseKeyPrefixes => true;

		protected override void OnCreate()
		{
			base.OnCreate();

			_mLog = new PrefixedLogger(nameof(NCUISystem));
			_mLog.Debug("OnCreate()");

			_tool = World.GetOrCreateSystemManaged<NodeControllerTool>();
			_toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();

			_isToolActive          = CreateBinding("isToolActive",          false);
			_currentModeType       = CreateBinding("currentModeType",       0);
			_hasSelectedNode       = CreateBinding("hasSelectedNode",       false);
			_selectedNodeModeValue = CreateBinding("selectedNodeMode",      0);
			_selectedNodeShift     = CreateBinding("selectedNodeShift",     0f);
			_segmentEndDatas       = CreateBinding("segmentEnds",           System.Array.Empty<SegmentEndUIData>());

			_nodeStyleType       = CreateBinding("nodeStyleType",       "");
			_availableStyleTypes = CreateBinding("availableStyleTypes", System.Array.Empty<string>());
			_supportFreeForm     = CreateBinding("supportFreeForm",     false);
			_supportSlope        = CreateBinding("supportSlope",        false);
			_supportStretch      = CreateBinding("supportStretch",      false);
			_supportShift        = CreateBinding("supportShift",        false);
			_supportDeltaHeight  = CreateBinding("supportDeltaHeight",  false);
			_supportFollowSlope  = CreateBinding("supportFollowSlope",  false);
			_supportCornerFlatEnd = CreateBinding("supportCornerFlatEnd", false);
			_hasRoad             = CreateBinding("hasRoad",             false);
			_underground      = CreateBinding("underground",      false);
			_isTwoRoads       = CreateBinding("isTwoRoads",       false);

			CreateTrigger("selectTool", () =>
			{
				_mLog.Debug("HandleSelectTool()");
				_toolSystem.activeTool = _tool;
			});

			CreateTrigger("setKeepDefaults", () => _tool.SetKeepDefaults());
			CreateTrigger("resetToDefault", () => _tool.ResetToDefault());
			CreateTrigger("makeStraight", () =>
			{
				if (_tool.SelectedNode == Entity.Null) return;
				_tool.MakeStraightAll();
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
					(seg) => { seg.LeftFlatEnd = value; _tool.Manager.RecalculateNode(_tool.SelectedNode); _tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode); }));
			CreateTrigger<int, bool>("setRightFlatEnd",
				(segIndex, value) => SetSegEndValue(segIndex,
					(seg) => { seg.RightFlatEnd = value; _tool.Manager.RecalculateNode(_tool.SelectedNode); _tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode); }));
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

			CreateTrigger<bool>("setUnderground", (val) => _tool.Underground = val);
			CreateTrigger<int>("setHoveredSegment", (segIndex) => _tool.HoveredSegmentIndex = segIndex);

			CreateTrigger<int, float, float, float>("setLeftPosDelta",
				(segIndex, x, y, z) => { var seg = GetSegEndByIndex(segIndex); if (seg != null) { seg.LeftPosDelta = new UnityEngine.Vector3(x, y, z); _tool.Manager.RecalculateNode(_tool.SelectedNode); _tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode); } });
			CreateTrigger<int, float, float, float>("setRightPosDelta",
				(segIndex, x, y, z) => { var seg = GetSegEndByIndex(segIndex); if (seg != null) { seg.RightPosDelta = new UnityEngine.Vector3(x, y, z); _tool.Manager.RecalculateNode(_tool.SelectedNode); _tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode); } });
			CreateTrigger<int, float, float, float>("setLeftDirDelta",
				(segIndex, x, y, z) => { var seg = GetSegEndByIndex(segIndex); if (seg != null) { seg.LeftDirDelta = new UnityEngine.Vector3(x, y, z); _tool.Manager.RecalculateNode(_tool.SelectedNode); _tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode); } });
			CreateTrigger<int, float, float, float>("setRightDirDelta",
				(segIndex, x, y, z) => { var seg = GetSegEndByIndex(segIndex); if (seg != null) { seg.RightDirDelta = new UnityEngine.Vector3(x, y, z); _tool.Manager.RecalculateNode(_tool.SelectedNode); _tool.SyncAllSegmentEndsToEcs(_tool.SelectedNode); } });

			CreateTrigger("calculateShiftByNearby",          () => _tool.CalculateShiftByNearby());
			CreateTrigger("calculateShiftByIntersections",   () => _tool.CalculateShiftByIntersections());
			CreateTrigger("setShiftBetweenIntersections",    () => _tool.SetShiftBetweenIntersections());
			CreateTrigger("calculateTwistByNearby",          () => _tool.CalculateTwistByNearby());
			CreateTrigger("calculateTwistByIntersections",   () => _tool.CalculateTwistByIntersections());
			CreateTrigger("setTwistBetweenIntersections",    () => _tool.SetTwistBetweenIntersections());

			CreateTrigger<string>("setHoveredCorridorButton", (name) => _tool.HoveredCorridorButton = name);
			
			_panelPositionBinding = CreateBinding("panelPosition",  Mod.MSetting.ButtonPosition);
			
		}

		protected override void OnUpdate()
		{
			var keyboard = Keyboard.current;
			var isPressed = keyboard != null && keyboard.nKey.isPressed && keyboard.ctrlKey.isPressed;
			if (isPressed && !_toggleHotkeyHeld)
			{
				if (_toolSystem.activeTool == _tool)
					_tool.Disable();
				else
					_toolSystem.activeTool = _tool;
			}
			_toggleHotkeyHeld = isPressed;

			PushChangedBindings();
			base.OnUpdate();
		}

		private void PushChangedBindings()
		{
			_panelPositionBinding.Value = Mod.MSetting.ButtonPosition;
			var toolActive = _toolSystem.activeTool == _tool;
			if (toolActive != _mLastIsToolActive)
			{
				_mLastIsToolActive = toolActive;
				_isToolActive.Value = toolActive;
			}

			var modeType = (int)_tool.CurrentModeType;
			if (modeType != _mLastCurrentModeType)
			{
				_mLastCurrentModeType = modeType;
				_currentModeType.Value = modeType;
			}

			var hasNode = _tool.SelectedNode != Entity.Null;
			if (hasNode != _mLastHasSelectedNode)
			{
				_mLastHasSelectedNode = hasNode;
				_hasSelectedNode.Value = hasNode;
			}

			var ug = _tool.Underground;
			if (ug != _mLastUnderground)
			{
				_mLastUnderground  = ug;
				_underground.Value  = ug;
			}

			if (!hasNode)
			{
				if (_mLastSelectedNodeModeValue != 0)  { _mLastSelectedNodeModeValue  = 0;  _selectedNodeModeValue.Value  = 0; }
				if (_mLastSelectedNodeShift     != 0f) { _mLastSelectedNodeShift      = 0f; _selectedNodeShift.Value      = 0f; }
				if (_mLastNodeStyleType         != "") { _mLastNodeStyleType          = ""; _nodeStyleType.Value          = ""; }
				if (_mLastAvailableStyleTypes?.Length > 0) { _mLastAvailableStyleTypes = System.Array.Empty<string>(); _availableStyleTypes.Value = System.Array.Empty<string>(); }
				if (_mLastSupportFreeForm)   { _mLastSupportFreeForm   = false; _supportFreeForm.Value   = false; }
				if (_mLastSupportSlope)         { _mLastSupportSlope         = false; _supportSlope.Value         = false; }
				if (_mLastSupportStretch)       { _mLastSupportStretch       = false; _supportStretch.Value       = false; }
				if (_mLastSupportShift)         { _mLastSupportShift         = false; _supportShift.Value         = false; }
				if (_mLastSupportDeltaHeight)   { _mLastSupportDeltaHeight   = false; _supportDeltaHeight.Value   = false; }
				if (_mLastSupportFollowSlope)   { _mLastSupportFollowSlope   = false; _supportFollowSlope.Value   = false; }
				if (_mLastSupportCornerFlatEnd) { _mLastSupportCornerFlatEnd = false; _supportCornerFlatEnd.Value = false; }
				if (_mLastHasRoad)              { _mLastHasRoad              = false; _hasRoad.Value              = false; }
				if (_mLastIsTwoRoads)           { _mLastIsTwoRoads           = false; _isTwoRoads.Value           = false; }
				if (_mLastSegmentEndsHash != 0)
				{
					_mLastSegmentEndsHash = 0;
					_segmentEndDatas.Value = System.Array.Empty<SegmentEndUIData>();
				}
				return;
			}

			var modeVal = GetNodeModeValue();
			if (modeVal != _mLastSelectedNodeModeValue)
			{
				_mLastSelectedNodeModeValue = modeVal;
				_selectedNodeModeValue.Value = modeVal;
			}

			var shift = GetNodeShift();
			if (shift != _mLastSelectedNodeShift)
			{
				_mLastSelectedNodeShift = shift;
				_selectedNodeShift.Value = shift;
			}

			var styleType = GetNodeStyleTypeName();
			if (styleType != _mLastNodeStyleType)
			{
				_mLastNodeStyleType = styleType;
				_nodeStyleType.Value = styleType;
			}

			var available = GetAvailableStyleTypeNames();
			if (!StringArrayEquals(available, _mLastAvailableStyleTypes))
			{
				_mLastAvailableStyleTypes = available;
				_availableStyleTypes.Value = available;
			}

			var freeForm = GetSupportFreeForm();
			if (freeForm != _mLastSupportFreeForm)
			{
				_mLastSupportFreeForm  = freeForm;
				_supportFreeForm.Value  = freeForm;
			}

			var slope = GetStyleFlag(s => s.SupportSlope);
			if (slope != _mLastSupportSlope)
			{
				_mLastSupportSlope  = slope;
				_supportSlope.Value  = slope;
			}

			var stretch = GetStyleFlag(s => s.SupportStretch);
			if (stretch != _mLastSupportStretch)
			{
				_mLastSupportStretch  = stretch;
				_supportStretch.Value  = stretch;
			}

			var sshift = GetStyleFlag(s => s.SupportShift);
			if (sshift != _mLastSupportShift)
			{
				_mLastSupportShift  = sshift;
				_supportShift.Value  = sshift;
			}

			var deltaHeight = GetStyleFlag(s => s.SupportDeltaHeight);
			if (deltaHeight != _mLastSupportDeltaHeight)
			{
				_mLastSupportDeltaHeight  = deltaHeight;
				_supportDeltaHeight.Value  = deltaHeight;
			}

			var followSlope = GetStyleFlag(s => s.SupportFollowMainSlope);
			if (followSlope != _mLastSupportFollowSlope)
			{
				_mLastSupportFollowSlope  = followSlope;
				_supportFollowSlope.Value  = followSlope;
			}

			var cornerFlatEnd = GetStyleFlag(s => s.SupportCornerFlatEnd);
			if (cornerFlatEnd != _mLastSupportCornerFlatEnd)
			{
				_mLastSupportCornerFlatEnd  = cornerFlatEnd;
				_supportCornerFlatEnd.Value  = cornerFlatEnd;
			}

			var road = GetHasRoad();
			if (road != _mLastHasRoad)
			{
				_mLastHasRoad  = road;
				_hasRoad.Value  = road;
			}

			var twoRoads = _tool.SelectedNode != Unity.Entities.Entity.Null
				&& _tool.Manager.GetOrCreateNodeData(_tool.SelectedNode).IsTwoRoads;
			if (twoRoads != _mLastIsTwoRoads)
			{
				_mLastIsTwoRoads  = twoRoads;
				_isTwoRoads.Value  = twoRoads;
			}

			var segHash = GetSegmentEndsHash();
			if (segHash != _mLastSegmentEndsHash)
			{
				_mLastSegmentEndsHash = segHash;
				_segmentEndDatas.Value = GetSegmentEndDatas();
			}
		}

		protected override void OnDestroy()
		{
			_mLog.Debug("OnDestroy()");
			base.OnDestroy();
		}
	}
}
