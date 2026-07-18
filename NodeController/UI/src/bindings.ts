import { getModule } from "cs2/modding";
import { OneWayBinding } from "./utils/oneWayBinding";
import triggerBuilder from "./utils/trigger";
import {bindLocalValue, bindValue, trigger} from "cs2/api";
import mod from "mod.json";

// =====================================================================
// Types
// =====================================================================

export interface SegmentEndUIData {
  Index: number;
  EntityIndex: number;
  IsStartNode: boolean;
  Offset: number;
  MinOffset: number;
  MaxOffset: number;
  Shift: number;
  Rotate: number;
  MinRotate: number;
  MaxRotate: number;
  Stretch: number;
  Twist: number;
  Slope: number;
  DeltaHeight: number;
  IsModified: boolean;
  CrosswalkMode: number;
  IsMainRoad: boolean;
  FollowSlope: boolean;
  LeftFlatEnd: boolean;
  RightFlatEnd: boolean;
  // FreeForm corner deltas
  LeftPosDeltaX: number;
  LeftPosDeltaY: number;
  LeftPosDeltaZ: number;
  LeftDirDeltaX: number;
  LeftDirDeltaY: number;
  LeftDirDeltaZ: number;
  RightPosDeltaX: number;
  RightPosDeltaY: number;
  RightPosDeltaZ: number;
  RightDirDeltaX: number;
  RightDirDeltaY: number;
  RightDirDeltaZ: number;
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
  RotateEnd: 4,
  Align: 6,
  ChangeMain: 7,
} as const;

export enum PanelPosition{
  TopLeft = 0,
  UniversalModMenu = 1,
}

// =====================================================================
// Read bindings (C# → UI) — OneWayBinding
// =====================================================================
export const panelPosition$ = new OneWayBinding<PanelPosition>("panelPosition", PanelPosition.UniversalModMenu);
// --- Tool state ---
export const isToolActive$ = new OneWayBinding<boolean>("isToolActive", false);
export const currentModeType$ = new OneWayBinding<number>("currentModeType", 0);
export const hasSelectedNode$ = new OneWayBinding<boolean>(
  "hasSelectedNode",
  false,
);
export const menuVisibleBinding = bindLocalValue(false);
// --- Selected node state ---
export const selectedNodeEdgeCount$ = new OneWayBinding<number>(
  "selectedNodeEdgeCount",
  0,
);
export const selectedNodeMode$ = new OneWayBinding<number>(
  "selectedNodeMode",
  0,
);
export const selectedNodeShift$ = new OneWayBinding<number>(
  "selectedNodeShift",
  0,
);
export const iconPosition$ = bindValue<number>(mod.id, "IconPosition", 0 )
// --- Segment end data array ---
// NOTE: no array fallback — passing [] to bindValue returns undefined in some CS2 versions.
// The component handles null/undefined via `segmentEnds ?? []`.
export const segmentEnds$ = new OneWayBinding<SegmentEndUIData[]>(
  "segmentEnds",
  [],
);

// --- Node style support flags ---
export const nodeStyleType$ = new OneWayBinding<string>("nodeStyleType", "");
export const availableStyleTypes$ = new OneWayBinding<string[]>(
  "availableStyleTypes",
  [],
);
export const supportFreeForm$ = new OneWayBinding<boolean>(
  "supportFreeForm",
  false,
);
export const supportSlope$ = new OneWayBinding<boolean>("supportSlope", false);
export const supportStretch$ = new OneWayBinding<boolean>(
  "supportStretch",
  false,
);
export const supportShift$ = new OneWayBinding<boolean>("supportShift", false);
export const supportDeltaHeight$ = new OneWayBinding<boolean>(
  "supportDeltaHeight",
  false,
);
export const supportFollowSlope$ = new OneWayBinding<boolean>(
  "supportFollowSlope",
  false,
);
export const supportCornerFlatEnd$ = new OneWayBinding<boolean>(
  "supportCornerFlatEnd",
  false,
);
export const hasRoad$ = new OneWayBinding<boolean>("hasRoad", false);
export const underground$ = new OneWayBinding<boolean>("underground", false);
export const isTwoRoads$ = new OneWayBinding<boolean>("isTwoRoads", false);
export const toggleMenu = () =>
  menuVisibleBinding.update(!menuVisibleBinding.value);
// =====================================================================
// Action triggers (UI → C#)
// =====================================================================

// --- Tool activation ---
export const triggerSelectTool = triggerBuilder.create("selectTool");

export const triggerResetToDefault = triggerBuilder.create("resetToDefault");
export const triggerSetKeepDefaults = triggerBuilder.create("setKeepDefaults");
export const triggerMakeStraight = triggerBuilder.create("makeStraight");
// Per-segment modification triggers (CS1-style): (segIndex, value)
export const triggerSetOffset =
  triggerBuilder.create<[number, number]>("setOffset");
export const triggerSetShift =
  triggerBuilder.create<[number, number]>("setShift");
export const triggerSetRotate =
  triggerBuilder.create<[number, number]>("setRotate");
export const triggerSetStretch =
  triggerBuilder.create<[number, number]>("setStretch");
export const triggerSetTwist =
  triggerBuilder.create<[number, number]>("setTwist");
export const triggerSetSlope =
  triggerBuilder.create<[number, number]>("setSlope");
export const triggerSetFollowSlope =
  triggerBuilder.create<[number, boolean]>("setFollowSlope");
export const triggerSetLeftFlatEnd =
  triggerBuilder.create<[number, boolean]>("setLeftFlatEnd");
export const triggerSetRightFlatEnd =
  triggerBuilder.create<[number, boolean]>("setRightFlatEnd");
export const triggerSetLeftPosDelta =
  triggerBuilder.create<[number, number, number, number]>("setLeftPosDelta");
export const triggerSetRightPosDelta =
  triggerBuilder.create<[number, number, number, number]>("setRightPosDelta");
export const triggerSetLeftDirDelta =
  triggerBuilder.create<[number, number, number, number]>("setLeftDirDelta");
export const triggerSetRightDirDelta =
  triggerBuilder.create<[number, number, number, number]>("setRightDirDelta");
export const triggerSetDeltaHeight =
  triggerBuilder.create<[number, number]>("setDeltaHeight");
export const triggerSetSegmentMode =
  triggerBuilder.create<[number, number]>("setSegmentMode");
export const triggerSetCrosswalk =
  triggerBuilder.create<[number, number]>("setCrosswalk");

// Node-level triggers: (value)
export const triggerSetNodeStyleType =
  triggerBuilder.create<[string]>("setNodeStyleType");
export const triggerSetNodeMode =
  triggerBuilder.create<[number]>("setNodeMode");
export const triggerSetUnderground =
  triggerBuilder.create<[boolean]>("setUnderground");
export const triggerSetHoveredSegment =
  triggerBuilder.create<[number]>("setHoveredSegment");

// Corridor auto-calculation triggers (no args)
export const triggerCalculateShiftByNearby = triggerBuilder.create(
  "calculateShiftByNearby",
);
export const triggerCalculateShiftByIntersections = triggerBuilder.create(
  "calculateShiftByIntersections",
);
export const triggerSetShiftBetweenIntersections = triggerBuilder.create(
  "setShiftBetweenIntersections",
);
export const triggerCalculateTwistByNearby = triggerBuilder.create(
  "calculateTwistByNearby",
);
export const triggerCalculateTwistByIntersections = triggerBuilder.create(
  "calculateTwistByIntersections",
);
export const triggerSetTwistBetweenIntersections = triggerBuilder.create(
  "setTwistBetweenIntersections",
);
export const triggerSetHoveredCorridorButton =
  triggerBuilder.create<[string]>("setHoveredCorridorButton");
export const Divider: any = getModule(
  "game-ui/editor/widgets/divider/divider.tsx",
  "Divider",
);
