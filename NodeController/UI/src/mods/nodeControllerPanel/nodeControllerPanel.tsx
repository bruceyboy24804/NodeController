import { useState, useCallback, useRef, useEffect, Fragment } from "react";
import classNames from "classnames";
import { useValue } from "cs2/api";
import { useLocalization } from "cs2/l10n";
import {
  Button,
  Tooltip,
  Scrollable,
  Icon,
  FormattedParagraphs,
  Dropdown,
  DropdownToggle,
} from "cs2/ui";
import {
  SegmentEndUIData,
  Mode,
  isToolActive$,
  hasSelectedNode$,
  selectedNodeMode$,
  segmentEnds$,
  nodeStyleType$,
  availableStyleTypes$,
  triggerSetNodeStyleType,
  supportFreeForm$,
  supportSlope$,
  supportStretch$,
  supportShift$,
  triggerResetToDefault,
  triggerSetKeepDefaults,
  triggerMakeStraight,
  triggerSetNodeMode,
  triggerSetOffset,
  triggerSetShift,
  triggerSetRotate,
  triggerSetStretch,
  triggerSetTwist,
  triggerSetSlope,
  triggerSetFollowSlope,
  triggerSetLeftFlatEnd,
  triggerSetRightFlatEnd,
  triggerSetLeftPosDelta,
  triggerSetRightPosDelta,
  triggerSetLeftDirDelta,
  triggerSetRightDirDelta,
  triggerSetDeltaHeight,
  triggerSetCrosswalk,
  CrosswalkMode,
  hasRoad$,
  underground$,
  triggerSetUnderground,
  triggerSetHoveredSegment,
  supportDeltaHeight$,
  supportFollowSlope$,
  supportCornerFlatEnd$,
  isTwoRoads$,
  triggerCalculateShiftByNearby,
  triggerCalculateShiftByIntersections,
  triggerSetShiftBetweenIntersections,
  triggerCalculateTwistByNearby,
  triggerCalculateTwistByIntersections,
  triggerSetTwistBetweenIntersections,
  toggleMenu,
  Divider,
  menuVisibleBinding,
} from "bindings";
import styles from "./nodeControllerPanel.module.scss";
import { FocusDisabled } from "cs2/input";
import EndsStraightSvg from "../../images/EndsStraight.svg";
import MenuSvg from "../../images/Menu.svg";
import { VC, VF, VT } from "utils/vanillaComponents";
import { getModule } from "cs2/modding";
const DropdownItemType = getModule(
  "game-ui/common/input/dropdown/items/dropdown-item.tsx",
  "DropdownItem",
);
const DropdownTheme = getModule(
  "game-ui/menu/themes/dropdown.module.scss",
  "classes",
);
import { NodeControllerMenu } from "../nodeControllerMenu/nodeControllerMenu";
// Overlay colors matching C# Colors.OverlayColors exactly
const OVERLAY_COLORS = [
  "#da2128", // Red
  "#48b85e", // Green
  "#0078bf", // Blue
  "#f58220", // Orange
  "#8e479b", // Purple
  "#b4d445", // Lime
  "#35c99f", // Turquoise
  "#ffc61a", // Yellow
  "#e66ac0", // Pink
  "#00c1f3", // SkyBlue
];

export const NodeControllerPanel = () => {
  const isActive = useValue(isToolActive$.binding);
  const hasSelected = useValue(hasSelectedNode$.binding);
  const nodeMode = useValue(selectedNodeMode$.binding);
  const segmentEnds = useValue(segmentEnds$.binding);
  const nodeStyleName = useValue(nodeStyleType$.binding);
  const availableStyleTypes = useValue(availableStyleTypes$.binding);
  const supportsFreeForm = useValue(supportFreeForm$.binding);
  const supportsSlope = useValue(supportSlope$.binding);
  const supportsStretch = useValue(supportStretch$.binding);
  const supportsShift = useValue(supportShift$.binding);
  const supportsDeltaHeight = useValue(supportDeltaHeight$.binding);
  const supportsFollowSlope = useValue(supportFollowSlope$.binding);
  const supportsCornerFlatEnd = useValue(supportCornerFlatEnd$.binding);
  const hasRoad = useValue(hasRoad$.binding);
  const underground = useValue(underground$.binding);
  const isTwoRoads = useValue(isTwoRoads$.binding);
  const menuVisible = useValue(menuVisibleBinding);

  const { translate } = useLocalization();
  const [activeTab, setActiveTab] = useState<number>(-1);

  if (!isActive) return null;
  return (
    <div className={styles.panel}>
      {/* Header */}
      <div className={styles.headerRow}>
        <span className={styles.headerTitle}>Node Controller</span>
        <div className={styles.headerActions}>
          <FocusDisabled>
            <Tooltip
              tooltip={
                translate("Tooltip.LABEL[NodeController.Panel.Underground]") ??
                "Toggle underground view"
              }
            >
              <Button
                variant="flat"
                className={classNames(styles.headerBtn, {
                  [styles.active]: underground,
                })}
                onSelect={() => triggerSetUnderground(!underground)}
              >
                <Icon src="Media/Tools/Net Tool/Underground.svg" />
              </Button>
            </Tooltip>
            {hasSelected && (
              <>
              {/*Tooltip
                  tooltip={
                    translate(
                      "Tooltip.LABEL[NodeController.Panel.KeepDefault]",
                    ) ?? "Reset offset to default positions"
                  }
                >
                  <Button
                    variant="flat"
                    className={classNames(styles.headerBtn)}
                    onSelect={triggerSetKeepDefaults}
                  >
                    <Icon
                      tinted
                      src="Media/Game/Icons/NewUI/Reset_Button.svg"
                    />
                  </Button>
                </Tooltip>*/}
                <Tooltip
                  tooltip={
                    translate("Tooltip.LABEL[NodeController.Panel.Reset]") ??
                    "Reset node to vanilla defaults"
                  }
                >
                  <Button
                    variant="flat"
                    className={classNames(styles.headerBtn, styles.danger)}
                    onSelect={triggerResetToDefault}
                  >
                    <Icon tinted src="Media/Glyphs/Trash.svg" />
                  </Button>
                </Tooltip>

                {isTwoRoads && (
                  <Tooltip
                    tooltip={
                      translate("Tooltip.LABEL[NodeController.Panel.Menu]") ??
                      "Open menu"
                    }
                  >
                    <Button
                      variant="flat"
                      className={classNames(styles.headerBtn)}
                      onSelect={() => toggleMenu()}
                    >
                      <Icon tinted src={MenuSvg} />
                    </Button>
                  </Tooltip>
                )}
                {!isTwoRoads && (
                  <Tooltip
                    tooltip={
                      translate(
                        "Tooltip.LABEL[NodeController.Panel.MakeStraight]",
                      ) ?? "Make the ends of each road straight"
                    }
                  >
                    <Button
                      variant="flat"
                      className={classNames(styles.headerBtn2)}
                      onSelect={() => triggerMakeStraight()}
                    >
                      <Icon tinted src={EndsStraightSvg} />
                    </Button>
                  </Tooltip>
                )}
              </>
            )}
          </FocusDisabled>
        </div>
      </div>

      {!hasSelected && (
        <div className={styles.col}>
          <span className={styles.helper}>Click a node to select it</span>
        </div>
      )}

      {hasSelected && (
        <>
          <Divider noMargin={1} />

          {/* Node type + Mode toggle */}

          <div className={styles.dataGrid}>
            {nodeStyleName && (
              <div className={styles.typeAndModeRow}>
                <span className={styles.dataLabel}>{translate("NodeController.Row[NodeController.Type]", "Type")}</span>
                {availableStyleTypes && availableStyleTypes.length > 1 ? (
                  <Dropdown
                    theme={DropdownTheme}
                    content={
                      <>
                        {availableStyleTypes.map((t) => (
                          <DropdownItemType
                            key={t}
                            value={t}
                            selected={t === nodeStyleName}
                            closeOnSelect
                            onChange={() => triggerSetNodeStyleType(t)}
                          >
                            {translate(
                              `NodeController.TYPE[NodeController.${t}]`,
                            ) ?? t}
                          </DropdownItemType>
                        ))}
                      </>
                    }
                  >
                    <DropdownToggle>
                      {translate(
                        `NodeController.TYPE[NodeController.${nodeStyleName}]`,
                      ) ?? nodeStyleName}
                    </DropdownToggle>
                  </Dropdown>
                ) : (
                  <span className={styles.styleLabel}>
                    {translate(
                      `NodeController.TYPE[NodeController.${nodeStyleName}]`,
                    ) ?? nodeStyleName}
                  </span>
                )}
              </div>
            )}
            <div className={styles.typeAndModeRow}>
              <span className={styles.dataLabel}>{translate("NodeController.Row[NodeController.Mode]", "Mode")}</span>
                <FocusDisabled>
                  <Button
                    variant="flat"
                    className={classNames(styles.styleBtn, {
                      [styles.active]: nodeMode === Mode.Flat,
                    })}
                    onSelect={() => triggerSetNodeMode(Mode.Flat)}
                  >
                    {translate("NodeController.MODE[NodeController.Flat]") ??
                      "Flat"}
                  </Button>
                  {supportsSlope && (
                    <Button
                      variant="flat"
                      className={classNames(styles.styleBtn, {
                        [styles.active]: nodeMode === Mode.Slope,
                      })}
                      onSelect={() => triggerSetNodeMode(Mode.Slope)}
                    >
                      {translate("NodeController.MODE[NodeController.Slope]") ??
                        "Slope"}
                    </Button>
                  )}
                  {supportsFreeForm && (
                    <Button
                      variant="flat"
                      className={classNames(styles.styleBtn, {
                        [styles.active]: nodeMode === Mode.FreeForm,
                      })}
                      onSelect={() => triggerSetNodeMode(Mode.FreeForm)}
                    >
                      {translate(
                        "NodeController.MODE[NodeController.FreeForm]",
                      ) ?? "FreeForm"}
                    </Button>
                  )}
                </FocusDisabled>
              </div>
          </div>

          <Divider noMargin={1} />

          {/* Modification grid */}
          <div className={styles.dataGrid}>
            <div className={styles.cellsCol}>
              {segmentEnds.length > 1 && (
                <div className={styles.dataRow}>
                  <span className={styles.dataLabelSpacer} />
                  <div className={styles.segmentTabs}>
                    <span
                      className={classNames(styles.segTab, styles.allTab, {
                        [styles.active]: activeTab === -1,
                      })}
                      onClick={() => setActiveTab(-1)}
                    >
                      {translate("NodeController.Column[NodeController.All]") ??
                        "All"}
                    </span>
                    {segmentEnds.map((seg, i) => (
                      <span
                        key={i}
                        className={classNames(styles.segTab, {
                          [styles.active]: activeTab === i,
                        })}
                        style={{
                          backgroundColor:
                            OVERLAY_COLORS[i % OVERLAY_COLORS.length],
                        }}
                        onClick={() => setActiveTab(i)}
                      >
                        {`#${seg.EntityIndex}`}
                      </span>
                    ))}
                  </div>
                </div>
              )}
              <div className={styles.dataRow}>
                <span className={styles.dataLabel}>
                  {translate(
                    "NodeController.Parameters[NodeController.Offset]",
                  ) ?? "Offset"}
                </span>
                <DataCells
                  ends={segmentEnds}
                  activeTab={activeTab}
                  getRaw={(seg) => seg.Offset}
                  decimals={2}
                  getMin={(seg) => seg.MinOffset}
                  getMax={(seg) => seg.MaxOffset}
                  onCommit={(segIdx, val) => triggerSetOffset(segIdx, val)}
                  onHover={triggerSetHoveredSegment}
                />
              </div>
              {supportsShift && (
                <div className={styles.dataRow}>
                  <span className={styles.dataLabel}>
                    {translate(
                      "NodeController.Parameters[NodeController.Shift]",
                    ) ?? "Shift"}
                  </span>
                  <DataCells
                    ends={segmentEnds}
                    activeTab={activeTab}
                    getRaw={(seg) => seg.Shift}
                    decimals={2}
                    allValue={
                      segmentEnds.length > 0 ? segmentEnds[0].Shift : undefined
                    }
                    min={-64}
                    max={64}
                    onCommit={(segIdx, val) => triggerSetShift(segIdx, val)}
                    onHover={triggerSetHoveredSegment}
                  />
                </div>
              )}

              <div className={styles.dataRow}>
                <span className={styles.dataLabel}>
                  {translate(
                    "NodeController.Parameters[NodeController.Rotate]",
                  ) ?? "Rotate"}
                </span>
                <DataCells
                  ends={segmentEnds}
                  activeTab={activeTab}
                  decimals={2}
                  min={-80}
                  max={80}
                  getRaw={(seg) => seg.Rotate}
                  onCommit={(segIdx, val) => triggerSetRotate(segIdx, val)}
                  onHover={triggerSetHoveredSegment}
                />
              </div>
              {/*{supportsStretch && (
                <div className={styles.dataRow}>
                  <span className={styles.dataLabel}>
                    {translate(
                      "NodeController.Parameters[NodeController.Stretch]",
                    ) ?? "Stretch"}
                  </span>
                  <DataCells
                    ends={segmentEnds}
                    activeTab={activeTab}
                    getRaw={(seg) => seg.Stretch * 100}
                    decimals={0}
                    defaultValue={100}
                    isInt
                    min={1}
                    max={500}
                    onCommit={(segIdx, val) =>
                      triggerSetStretch(segIdx, val / 100)
                    }
                    onHover={triggerSetHoveredSegment}
                  />
                </div>
              )}

              <div className={styles.dataRow}>
                <span className={styles.dataLabel}>
                  {translate(
                    "NodeController.Parameters[NodeController.Twist]",
                  ) ?? "Twist"}
                </span>
                <DataCells
                  ends={segmentEnds}
                  activeTab={activeTab}
                  getRaw={(seg) => seg.Twist}
                  decimals={2}
                  defaultValue={0}
                  min={-60}
                  max={60}
                  onCommit={(segIdx, val) => triggerSetTwist(segIdx, val)}
                  onHover={triggerSetHoveredSegment}
                />
              </div>*/}
              {supportsSlope && nodeMode === Mode.Slope && (
                <div className={styles.dataRow}>
                  <span className={styles.dataLabel}>
                    {translate(
                      "NodeController.Parameters[NodeController.Slope]",
                    ) ?? "Slope"}
                  </span>
                  <DataCells
                    ends={segmentEnds}
                    activeTab={activeTab}
                    getRaw={(seg) => seg.Slope}
                    decimals={2}
                    defaultValue={0}
                    min={-60}
                    max={60}
                    onCommit={(segIdx, val) => triggerSetSlope(segIdx, val)}
                    onHover={triggerSetHoveredSegment}
                  />
                </div>
              )}
              {supportsDeltaHeight && (
                <div className={styles.dataRow}>
                  <span className={styles.dataLabel}>
                    {translate(
                      "NodeController.Parameters[NodeController.DeltaHeight]",
                    ) ?? "Height"}
                  </span>
                  <DataCells
                    ends={segmentEnds}
                    activeTab={activeTab}
                    getRaw={(seg) => seg.DeltaHeight}
                    decimals={2}
                    min={-10}
                    max={10}
                    onCommit={(segIdx, val) =>
                      triggerSetDeltaHeight(segIdx, val)
                    }
                    onHover={triggerSetHoveredSegment}
                  />
                </div>
              )}
              {hasRoad && (
                <div className={styles.dataRow}>
                  <span className={styles.dataLabel}>
                    {translate(
                      "NodeController.Parameters[NodeController.Crosswalk]",
                    ) ?? "Crosswalk"}
                  </span>
                  <CrosswalkCells ends={segmentEnds} activeTab={activeTab} />
                </div>
              )}
              {/*{supportsFollowSlope && nodeMode === Mode.Slope && (
                <div className={styles.dataRow}>
                  <span className={styles.dataLabel}>
                    {translate(
                      "NodeController.Parameters[NodeController.FollowSlope]",
                    ) ?? "Follow Slope"}
                  </span>
                  <div className={styles.dataCells}>
                    {(activeTab === -1
                      ? segmentEnds
                      : segmentEnds.filter((_, i) => i === activeTab)
                    ).map((seg) => (
                      <FocusDisabled key={seg.Index}>
                        <Button
                          variant="flat"
                          className={classNames(styles.dataCell, {
                            [styles.active]: seg.FollowSlope,
                            [styles.toggleOff]: !seg.FollowSlope,
                          })}
                          disabled={seg.IsMainRoad}
                          onSelect={() =>
                            triggerSetFollowSlope(seg.Index, !seg.FollowSlope)
                          }
                        >
                          {seg.IsMainRoad
                            ? "—"
                            : seg.FollowSlope
                              ? "On"
                              : "Off"}
                        </Button>
                      </FocusDisabled>
                    ))}
                  </div>
                </div>
              )}*/}
              {/*{supportsFreeForm && nodeMode === Mode.FreeForm && (
                <>
                  {supportsCornerFlatEnd &&
                    (activeTab === -1
                      ? segmentEnds
                      : segmentEnds.filter((_, i) => i === activeTab)
                    ).map((seg) => (
                      <Fragment key={seg.Index}>
                        <FlatEndToggleRow
                          seg={seg}
                          side="left"
                          label={
                            translate(
                              "NodeController.Parameters[NodeController.LeftFlatEnd]",
                            ) ?? "L Flat End"
                          }
                        />
                        <FlatEndToggleRow
                          seg={seg}
                          side="right"
                          label={
                            translate(
                              "NodeController.Parameters[NodeController.RightFlatEnd]",
                            ) ?? "R Flat End"
                          }
                        />
                      </Fragment>
                    ))}
                  {(activeTab === -1
                    ? segmentEnds
                    : segmentEnds.filter((_, i) => i === activeTab)
                  ).map((seg) => (
                    <CornerDeltaRows key={seg.Index} seg={seg} />
                  ))}
                </>
              )}*/}
            </div>
          </div>

          <Divider noMargin={1} />
          <NodeControllerMenu />
        </>
      )}
    </div>
  );
};

// =====================================================================
// FlatEndToggleRow sub-component (FreeForm mode)
// =====================================================================

interface FlatEndToggleRowProps {
  seg: SegmentEndUIData;
  side: "left" | "right";
  label: string;
}

const FlatEndToggleRow = ({ seg, side, label }: FlatEndToggleRowProps) => {
  const isOn = side === "left" ? seg.LeftFlatEnd : seg.RightFlatEnd;
  const trigger = side === "left" ? triggerSetLeftFlatEnd : triggerSetRightFlatEnd;

  return (
    <div className={styles.dataRow}>
      <span className={styles.dataLabel}>
        {`#${seg.EntityIndex} `}
        {label}
      </span>
      <div className={styles.dataCells}>
        <FocusDisabled>
          <Button
            variant="flat"
            className={classNames(styles.dataCell, {
              [styles.active]: isOn,
              [styles.toggleOff]: !isOn,
            })}
            onSelect={() => trigger(seg.Index, !isOn)}
          >
            {isOn ? "On" : "Off"}
          </Button>
        </FocusDisabled>
      </div>
    </div>
  );
};

// =====================================================================
// CornerDeltaRows sub-component (FreeForm mode)
// =====================================================================

interface CornerDeltaRowsProps {
  seg: SegmentEndUIData;
}

const CornerDeltaRows = ({ seg }: CornerDeltaRowsProps) => {
  const { translate } = useLocalization();
  const i = seg.Index;
  const segLabel = `#${seg.EntityIndex}`;

  const makeRow = (
    label: string,
    ax: number,
    ay: number,
    az: number,
    xLabel: string,
    yLabel: string,
    zLabel: string,
    onCommit: (x: number, y: number, z: number) => void,
  ) => (
    <div className={styles.dataRow}>
      <span className={styles.dataLabel}>
        {segLabel} {label}
      </span>
      <div className={styles.dataCells} style={{ gap: 2 }}>
        {([ax, ay, az] as number[]).map((val, idx) => (
          <DataCells
            key={idx}
            ends={[seg]}
            activeTab={0}
            getRaw={() => val}
            decimals={2}
            defaultValue={idx === 2 && label.includes("Dir") ? 1 : 0}
            min={-100}
            max={100}
            onCommit={(_, v) => {
              const vals: [number, number, number] = [ax, ay, az];
              vals[idx] = v;
              onCommit(vals[0], vals[1], vals[2]);
            }}
          />
        ))}
      </div>
    </div>
  );

  return (
    <>
      {makeRow(
        translate("NodeController.Parameters[NodeController.LeftCornerPos]") ??
          "L Pos",
        seg.LeftPosDeltaX,
        seg.LeftPosDeltaY,
        seg.LeftPosDeltaZ,
        "fwd",
        "elev",
        "lat",
        (x, y, z) => triggerSetLeftPosDelta(i, x, y, z),
      )}
      {makeRow(
        translate("NodeController.Parameters[NodeController.LeftCornerDir]") ??
          "L Dir",
        seg.LeftDirDeltaX,
        seg.LeftDirDeltaY,
        seg.LeftDirDeltaZ,
        "rot",
        "slope",
        "dist",
        (x, y, z) => triggerSetLeftDirDelta(i, x, y, z),
      )}
      {makeRow(
        translate("NodeController.Parameters[NodeController.RightCornerPos]") ??
          "R Pos",
        seg.RightPosDeltaX,
        seg.RightPosDeltaY,
        seg.RightPosDeltaZ,
        "fwd",
        "elev",
        "lat",
        (x, y, z) => triggerSetRightPosDelta(i, x, y, z),
      )}
      {makeRow(
        translate("NodeController.Parameters[NodeController.RightCornerDir]") ??
          "R Dir",
        seg.RightDirDeltaX,
        seg.RightDirDeltaY,
        seg.RightDirDeltaZ,
        "rot",
        "slope",
        "dist",
        (x, y, z) => triggerSetRightDirDelta(i, x, y, z),
      )}
    </>
  );
};

// =====================================================================
// CrosswalkRow sub-component
// =====================================================================

// Maps numeric CrosswalkMode values to their locale key suffixes.
// The C# enum names (Default/ForceAdd/ForceRemove) differ from the locale key names (None/On/Off).
const CROSSWALK_LOCALE_KEYS: Record<number, string> = {
  [CrosswalkMode.Default]:
    "NodeController.CROSSWALK_MODE[NodeController.CrosswalkMode.None]",
  [CrosswalkMode.ForceAdd]:
    "NodeController.CROSSWALK_MODE[NodeController.CrosswalkMode.On]",
  [CrosswalkMode.ForceRemove]:
    "NodeController.CROSSWALK_MODE[NodeController.CrosswalkMode.Off]",
};
const CROSSWALK_FALLBACKS: Record<number, string> = {
  [CrosswalkMode.Default]: "Auto",
  [CrosswalkMode.ForceAdd]: "On",
  [CrosswalkMode.ForceRemove]: "Off",
};

const nextCrosswalkMode = (current: number): number => {
  if (current === CrosswalkMode.Default) return CrosswalkMode.ForceAdd;
  if (current === CrosswalkMode.ForceAdd) return CrosswalkMode.ForceRemove;
  return CrosswalkMode.Default;
};

interface CrosswalkRowProps {
  ends: SegmentEndUIData[];
  activeTab: number;
}

const CrosswalkCells = ({ ends, activeTab }: CrosswalkRowProps) => {
  const { translate } = useLocalization();
  const isAllTab = activeTab === -1;
  const visible = isAllTab ? ends : ends.filter((_, i) => i === activeTab);

  const getCrosswalkClass = (mode: number) => {
    if (mode === CrosswalkMode.ForceAdd) return styles.toggleOn;
    if (mode === CrosswalkMode.ForceRemove) return styles.toggleOff;
    return "";
  };

  return (
    <div className={styles.dataCells}>
      {isAllTab && ends.length > 1 && (
        <Tooltip
          tooltip={
            translate(
              "Tooltip.LABEL[NodeController.Panel.CrosswalkToggleAll]",
            ) ?? "Toggle all crosswalks off / auto"
          }
        >
          <Button
            variant="flat"
            className={classNames(styles.dataCell, styles.allCell, {
              [styles.toggleOff]: ends.every(
                (s) => s.CrosswalkMode === CrosswalkMode.ForceRemove,
              ),
            })}
            onSelect={() => {
              const allRemove = ends.every(
                (s) => s.CrosswalkMode === CrosswalkMode.ForceRemove,
              );
              const newMode = allRemove
                ? CrosswalkMode.Default
                : CrosswalkMode.ForceRemove;
              ends.forEach((_, i) => triggerSetCrosswalk(i, newMode));
            }}
          >
            {ends.every((s) => s.CrosswalkMode === CrosswalkMode.ForceRemove)
              ? (translate(CROSSWALK_LOCALE_KEYS[CrosswalkMode.ForceRemove]) ??
                "Off")
              : (translate(CROSSWALK_LOCALE_KEYS[CrosswalkMode.Default]) ??
                "Auto")}
          </Button>
        </Tooltip>
      )}
      {visible.map((seg) => (
        <Tooltip
          key={seg.Index}
          tooltip={
            translate("Tooltip.LABEL[NodeController.Panel.CrosswalkCycle]") ??
            "Click to cycle: Auto → On → Off"
          }
        >
          <Button
            variant="flat"
            className={classNames(
              styles.dataCell,
              getCrosswalkClass(seg.CrosswalkMode),
            )}
            onSelect={() =>
              triggerSetCrosswalk(
                seg.Index,
                nextCrosswalkMode(seg.CrosswalkMode),
              )
            }
          >
            {translate(CROSSWALK_LOCALE_KEYS[seg.CrosswalkMode]) ??
              CROSSWALK_FALLBACKS[seg.CrosswalkMode] ??
              "Auto"}
          </Button>
        </Tooltip>
      ))}
    </div>
  );
};

// =====================================================================
// DataRow sub-component
// =====================================================================

interface DataCellsProps {
  ends: SegmentEndUIData[];
  activeTab: number;
  getRaw: (seg: SegmentEndUIData) => number;
  decimals?: number;
  defaultValue?: number;
  allValue?: number;
  isInt?: boolean;
  min?: number;
  max?: number;
  getMin?: (seg: SegmentEndUIData) => number;
  getMax?: (seg: SegmentEndUIData) => number;
  onCommit: (segIndex: number, value: number) => void;
  onHover?: (segIndex: number) => void;
}

const DataCells = ({
  ends,
  activeTab,
  getRaw,
  decimals = 1,
  defaultValue = 0,
  allValue,
  isInt,
  min,
  max,
  getMin,
  getMax,
  onCommit,
  onHover,
}: DataCellsProps) => {
  const isAllTab = activeTab === -1;
  const visible = isAllTab ? ends : ends.filter((_, i) => i === activeTab);

  // Compute average for the "All" column (overridable via allValue)
  const avg =
    allValue !== undefined
      ? allValue
      : ends.length > 0
        ? ends.reduce((sum, seg) => sum + getRaw(seg), 0) / ends.length
        : 0;

  // For the "All" cell with dynamic limits, use intersection of all segment ranges
  const allMin =
    getMin && ends.length > 0 ? Math.max(...ends.map(getMin)) : min;
  const allMax =
    getMax && ends.length > 0 ? Math.min(...ends.map(getMax)) : max;

  return (
    <div className={styles.dataCells}>
      {isAllTab && ends.length > 1 && (
        <EditableCell
          key="all"
          value={avg}
          decimals={decimals}
          highlighted={false}
          isAllCell
          isInt={isInt}
          min={allMin}
          max={allMax}
          onCommit={(val: number) => onCommit(-1, val)}
          onHover={onHover ? () => onHover(-1) : undefined}
        />
      )}
      {visible.map((seg) => {
        const raw = getRaw(seg);
        const modified = Math.abs(raw - defaultValue) > 0.01;
        const segMin = getMin ? getMin(seg) : min;
        const segMax = getMax ? getMax(seg) : max;
        return (
          <EditableCell
            key={seg.Index}
            value={raw}
            decimals={decimals}
            highlighted={activeTab === seg.Index}
            isModified={modified}
            isInt={isInt}
            min={segMin}
            max={segMax}
            onCommit={(val: number) => onCommit(seg.Index, val)}
            onHover={onHover ? () => onHover(seg.Index) : undefined}
          />
        );
      })}
      {visible.length === 0 && <span className={styles.dataCell}>—</span>}
    </div>
  );
};

// =====================================================================
// EditableCell sub-component
// =====================================================================

interface EditableCellProps {
  value: number;
  decimals: number;
  highlighted: boolean;
  isAllCell?: boolean;
  isModified?: boolean;
  isInt?: boolean;
  min?: number;
  max?: number;
  onCommit: (value: number) => void;
  onHover?: () => void;
}

const EditableCell = ({
  value,
  decimals,
  highlighted,
  isAllCell,
  isModified,
  isInt,
  min,
  max,
  onCommit,
  onHover,
}: EditableCellProps) => {
  const step = 1;
  const [editText, setEditText] = useState<string | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);

  const clamp = (v: number) => {
    let c = v;
    if (min !== undefined) c = Math.max(min, c);
    if (max !== undefined) c = Math.min(max, c);
    return c;
  };
  
  const nudge = (dir: 1 | -1) => {
    const newVal = clamp(
      parseFloat((value + dir * step).toFixed(decimals + 2)),
    );
    onCommit(isInt ? Math.round(newVal) : newVal);
  };

  const handleWheel = useCallback(
    (e: React.WheelEvent) => {
      e.preventDefault();
      let s = step;
      if (e.shiftKey) s = 10;
      else if (e.ctrlKey) s = 0.1;
      else if (e.altKey) s = 0.01;
      const dir = e.deltaY < 0 ? 1 : -1;
      const newVal = clamp(parseFloat((value + dir * s).toFixed(decimals + 2)));
      onCommit(isInt ? Math.round(newVal) : newVal);
    },
    [value, step, decimals, isInt, min, max, onCommit],
  );

  const isEditing = editText !== null;
  const displayText = isInt
    ? Math.round(value).toString()
    : value.toFixed(decimals);

  const commitEdit = () => {
    if (editText !== null) {
      const parsed = parseFloat(editText);
      if (!isNaN(parsed)) {
        const clamped = clamp(isInt ? Math.round(parsed) : parseFloat(parsed.toFixed(decimals)));
        onCommit(clamped);
      }
    }
    setEditText(null);
  };

  const cancelEdit = () => {
    setEditText(null);
  };

  const startEdit = () => {
    setEditText(displayText);
  };

  const wheelTooltip = (
    <FormattedParagraphs>
      {"Shift: 10 | Ctrl: 0.1 | Alt: 0.01"}
    </FormattedParagraphs>
  );

  const inputClass = classNames(VT.textInput.input, {
    [styles.highlighted]: highlighted,
    [styles.allCell]: isAllCell,
    [styles.isModified]: isModified && !isAllCell,
  });

  return (
    <Tooltip tooltip={wheelTooltip}>
      <div
        className={styles.dataCellInput}
        onWheel={handleWheel}
        onMouseEnter={onHover}
        onMouseLeave={onHover ? () => triggerSetHoveredSegment(-2) : undefined}
      >
        <div className={styles.nativeInputWrapper}>
          <input
            ref={inputRef}
            className={inputClass}
            type="number"
            value={isEditing ? editText : displayText}
            onFocus={startEdit}
            onChange={(e) => setEditText(e.target.value)}
            onBlur={commitEdit}
            onKeyDown={(e) => {
              if (e.key === "Enter") {
                e.currentTarget.blur();
              } else if (e.key === "Escape") {
                cancelEdit();
                e.currentTarget.blur();
              }
            }}
            style={{ width: "100%", boxSizing: "border-box" }}
          />
          <div className={styles.spinButtons}>
            <button
              className={styles.spinBtn}
              tabIndex={-1}
              onMouseDown={(e) => {
                e.preventDefault();
                nudge(1);
              }}
            >
              ▲
            </button>
            <button
              className={styles.spinBtn}
              tabIndex={-1}
              onMouseDown={(e) => {
                e.preventDefault();
                nudge(-1);
              }}
            >
              ▼
            </button>
          </div>
        </div>
      </div>
    </Tooltip>
  );
};
