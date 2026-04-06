import { OneWayBinding } from "./utils/oneWayBinding";
import { TwoWayBinding } from "./utils/bothWayBinding";
import triggerBuilder from "./utils/trigger";

// =====================================================================
// Types
// =====================================================================

export interface SegmentEndUIData {
	Index: number;
	EntityIndex: number;
	IsStartNode: boolean;
	Offset: number;
	Shift: number;
	Rotate: number;
	Stretch: number;
	IsModified: boolean;
	CrosswalkMode: number;
}

// CrosswalkMode enum values matching C# Domain.Common.CrosswalkMode
export const CrosswalkMode = {
	Default: 0,
	ForceAdd: 1,
	ForceRemove: 2,
} as const;

// Mode enum values matching C# Domain.Common.Mode
export const Mode = {
	Flat: 0,
	Slope: 1,
	FreeForm: 2,
} as const;

// ToolModeType enum values matching C# ToolModeType
export const ToolModeType = {
	Select: 0,
	Edit: 1,
	DragEnd: 2,
	DragCorner: 3,
	RotateEnd: 4,
	RotateCorner: 5,
	Align: 6,
	ChangeMain: 7,
} as const;

// =====================================================================
// Read bindings (C# → UI) — OneWayBinding
// =====================================================================

// --- Tool state ---
export const isToolActive$ = new OneWayBinding<boolean>("isToolActive", false);
export const currentModeType$ = new OneWayBinding<number>("currentModeType", 0);
export const hasSelectedNode$ = new OneWayBinding<boolean>("hasSelectedNode", false);

// --- Selected node state ---
export const selectedNodeEdgeCount$ = new OneWayBinding<number>("selectedNodeEdgeCount", 0);
export const selectedNodeMode$ = new OneWayBinding<number>("selectedNodeMode", 0);
export const selectedNodeShift$ = new OneWayBinding<number>("selectedNodeShift", 0);

// --- Segment end data array ---
export const segmentEnds$ = new OneWayBinding<SegmentEndUIData[]>("segmentEnds", []);

// --- Node style support flags ---
export const nodeStyleType$ = new OneWayBinding<string>("nodeStyleType", "");
export const supportFreeForm$ = new OneWayBinding<boolean>("supportFreeForm", false);
export const supportSlope$ = new OneWayBinding<boolean>("supportSlope", false);
export const supportTwist$ = new OneWayBinding<boolean>("supportTwist", false);
export const supportStretch$ = new OneWayBinding<boolean>("supportStretch", false);
export const supportShift$ = new OneWayBinding<boolean>("supportShift", false);
export const supportDeltaHeight$ = new OneWayBinding<boolean>("supportDeltaHeight", false);
export const hasRoad$ = new OneWayBinding<boolean>("hasRoad", false);
export const underground$ = new OneWayBinding<boolean>("underground", false);

// =====================================================================
// Action triggers (UI → C#)
// =====================================================================

// --- Tool activation ---
export const triggerSelectTool = triggerBuilder.create("selectTool");

export const triggerSetKeepDefaults = triggerBuilder.create("setKeepDefaults");
export const triggerResetToDefault = triggerBuilder.create("resetToDefault");
export const triggerMakeStraight = triggerBuilder.create("makeStraight");
export const triggerPreviewStraighten = triggerBuilder.create<[number]>("previewStraighten");
export const triggerCommitStraighten = triggerBuilder.create("commitStraighten");
export const triggerCancelStraighten = triggerBuilder.create("cancelStraighten");
export const triggerResetSegmentEnd = triggerBuilder.create<[number]>("resetSegmentEnd");

// Per-segment modification triggers (CS1-style): (segIndex, value)
export const triggerSetOffset = triggerBuilder.create<[number, number]>("setOffset");
export const triggerSetShift = triggerBuilder.create<[number, number]>("setShift");
export const triggerSetRotate = triggerBuilder.create<[number, number]>("setRotate");
export const triggerSetStretch = triggerBuilder.create<[number, number]>("setStretch");
export const triggerSetSegmentMode = triggerBuilder.create<[number, number]>("setSegmentMode");
export const triggerSetCrosswalk = triggerBuilder.create<[number, number]>("setCrosswalk");

// Node-level triggers: (value)
export const triggerSetNodeShift = triggerBuilder.create<[number]>("setNodeShift");
export const triggerSetNodeMode = triggerBuilder.create<[number]>("setNodeMode");
export const triggerSetAllCrosswalks = triggerBuilder.create<[number]>("setAllCrosswalks");
export const triggerSetUnderground = triggerBuilder.create<[boolean]>("setUnderground");
