import { useState, useCallback } from "react";
import classNames from "classnames";
import { useValue } from "cs2/api";
import { useLocalization } from "cs2/l10n";
import { Button, Tooltip, Scrollable, Icon } from "cs2/ui";
import { Color } from "cs2/bindings";
import {
	SegmentEndUIData,
	Mode,
	isToolActive$,
	hasSelectedNode$,
	selectedNodeMode$,
	segmentEnds$,
	nodeStyleType$,
	supportFreeForm$,
	supportSlope$,
	supportStretch$,
	supportShift$,
	triggerResetToDefault,
	triggerMakeStraight,
	triggerSetNodeMode,
	triggerSetOffset,
	triggerSetShift,
	triggerSetRotate,
	triggerSetStretch,
	triggerSetCrosswalk,
	CrosswalkMode,
	hasRoad$,
	underground$,
	triggerSetUnderground,
} from "bindings";
import styles from "./nodeControllerPanel.module.scss";
import { FocusDisabled } from "cs2/input";
import EndsStraightSvg from "../../images/EndsStraight.svg";
import { VC } from "utils/vanillaComponents";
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
	const supportsFreeForm = useValue(supportFreeForm$.binding);
	const supportsSlope = useValue(supportSlope$.binding);
	const supportsStretch = useValue(supportStretch$.binding);
	const supportsShift = useValue(supportShift$.binding);
	const hasRoad = useValue(hasRoad$.binding);
	const underground = useValue(underground$.binding);

	const { translate } = useLocalization();
	const [activeTab, setActiveTab] = useState<number>(-1);

	if (!isActive) return null;

	const ends: SegmentEndUIData[] = segmentEnds ?? [];

	return (
		<div className={styles.panel}>
			{/* Header */}
			<div className={styles.headerRow}>
				<span className={styles.headerTitle}>Node Controller</span>
				<div className={styles.headerActions}>
					<FocusDisabled>
					<Tooltip tooltip={translate("Tooltip.LABEL[NodeController.Panel.Underground]") ?? "Toggle underground view"}>
						<Button
							variant="flat"
							className={classNames(styles.headerBtn, { [styles.active]: underground })}
							onSelect={() => triggerSetUnderground(!underground)}
						>
							<Icon src="Media/Tools/Net Tool/Underground.svg" />
						</Button>
					</Tooltip>
					{hasSelected && (

						<>
						<Tooltip tooltip={translate("Tooltip.LABEL[NodeController.Panel.Reset]") ?? "Reset node to vanilla defaults"}>
							<Button
								variant="flat"
								className={classNames(styles.headerBtn, styles.danger)}
								onSelect={triggerResetToDefault}
							>
								<Icon tinted src="Media/Game/Icons/NewUI/Reset_Button.svg" />
							</Button>
						</Tooltip>
						<Tooltip tooltip={translate("Tooltip.LABEL[NodeController.Panel.MakeStraight]") ?? "Make the ends of each road straight"}>
							<Button
								variant="flat"
								className={classNames(styles.headerBtn)}
								onSelect={() => triggerMakeStraight()}
							>
								<Icon tinted src={EndsStraightSvg} />
							</Button>
						</Tooltip>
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
					<div className={styles.divider} />

					{/* Node type + Mode toggle */}
					<div className={styles.col}>
						{nodeStyleName && (
							<div className={styles.paramRow}>
								<span className={styles.paramLabel}>Type</span>
						<span className={styles.styleLabel}>{translate(`NodeController.TYPE[NodeController.${nodeStyleName}]`) ?? nodeStyleName}</span>
							</div>
						)}
						<div className={styles.paramRow}>
							<span className={styles.paramLabel}>Mode</span>
							<div className={styles.styleToggle}>
								<FocusDisabled>
								<Button
									variant="flat"
									className={classNames(styles.styleBtn, { [styles.active]: nodeMode === Mode.Flat })}
									onSelect={() => triggerSetNodeMode(Mode.Flat)}
								>
									{translate("NodeController.MODE[NodeController.Flat]") ?? "Flat"}
								</Button>
								{supportsSlope && (
									<Button
										variant="flat"
										className={classNames(styles.styleBtn, { [styles.active]: nodeMode === Mode.Slope })}
										onSelect={() => triggerSetNodeMode(Mode.Slope)}
									>
										{translate("NodeController.MODE[NodeController.Slope]") ?? "Slope"}
									</Button>
								)}
								{supportsFreeForm && (
									<Button
										variant="flat"
										className={classNames(styles.styleBtn, { [styles.active]: nodeMode === Mode.FreeForm })}
										onSelect={() => triggerSetNodeMode(Mode.FreeForm)}
									>
										{translate("NodeController.MODE[NodeController.FreeForm]") ?? "FreeForm"}
									</Button>
								)}
								</FocusDisabled>
							</div>
						</div>
					</div>

					<div className={styles.divider} />

					{/* Modification grid */}
					<div className={styles.dataGrid}>
						{/* Labels column */}
						<div className={styles.labelsCol}>
							{ends.length > 1 && (
								<span className={styles.dataLabel} />
							)}
					<span className={styles.dataLabel}>{translate("NodeController.Parameters[NodeController.Offset]") ?? "Offset"}</span>
					<span className={styles.dataLabel}>{translate("NodeController.Parameters[NodeController.Shift]") ?? "Shift"}</span>
					<span className={styles.dataLabel}>{translate("NodeController.Parameters[NodeController.Rotate]") ?? "Rotate"}</span>
					<span className={styles.dataLabel}>{translate("NodeController.Parameters[NodeController.Stretch]") ?? "Stretch"}</span>
					{hasRoad && <span className={styles.dataLabel}>{translate("NodeController.Parameters[NodeController.Crosswalk]") ?? "Crosswalk"}</span>}
						</div>
						{/* Cells column — single scrollable */}
						<Scrollable horizontal smooth className={styles.dataCellsScroll}>
							<div className={styles.cellsCol}>
								{ends.length > 1 && (
									<div className={styles.segmentTabs}>
										<span
											className={classNames(styles.segTab, styles.allTab, {
												[styles.active]: activeTab === -1,
											})}
											onClick={() => setActiveTab(-1)}
										>
											{translate("NodeController.Column[NodeController.All]") ?? "All"}
										</span>
										{ends.map((seg, i) => (
											<span
												key={i}
												className={classNames(styles.segTab, {
													[styles.active]: activeTab === i,
												})}
												style={{ backgroundColor: OVERLAY_COLORS[i % OVERLAY_COLORS.length] }}
												onClick={() => setActiveTab(i)}
											>
												{`#${seg.EntityIndex}`}
											</span>
										))}
									</div>
								)}
								<DataCells
									ends={ends}
									activeTab={activeTab}
									getRaw={(seg) => seg.Offset}
									suffix="m"
									decimals={1}
									onCommit={(segIdx, val) => triggerSetOffset(segIdx, val)}
								/>
								<DataCells
									ends={ends}
									activeTab={activeTab}
									getRaw={(seg) => seg.Shift}
									suffix="m"
									decimals={1}								allValue={ends.length > 0 ? ends[0].Shift : undefined}									onCommit={(segIdx, val) => triggerSetShift(segIdx, val)}
								/>
								<DataCells
									ends={ends}
									activeTab={activeTab}
									getRaw={(seg) => seg.Rotate}
									suffix={"\u00B0"}
									decimals={1}
									onCommit={(segIdx, val) => triggerSetRotate(segIdx, val)}
								/>
								<DataCells
									ends={ends}
									activeTab={activeTab}
									getRaw={(seg) => seg.Stretch * 100}
									suffix="%"
									decimals={0}
									defaultValue={100}								isInt									onCommit={(segIdx, val) => triggerSetStretch(segIdx, val / 100)}
								/>
								{hasRoad && (
									<CrosswalkCells
										ends={ends}
										activeTab={activeTab}
									/>
								)}
							</div>
						</Scrollable>
					</div>

					<div className={styles.divider} />
				</>
			)}
		</div>
	);
};

// =====================================================================
// CrosswalkRow sub-component
// =====================================================================

// Maps numeric CrosswalkMode values to their locale key suffixes.
// The C# enum names (Default/ForceAdd/ForceRemove) differ from the locale key names (None/On/Off).
const CROSSWALK_LOCALE_KEYS: Record<number, string> = {
	[CrosswalkMode.Default]:     "NodeController.CROSSWALK_MODE[NodeController.CrosswalkMode.None]",
	[CrosswalkMode.ForceAdd]:    "NodeController.CROSSWALK_MODE[NodeController.CrosswalkMode.On]",
	[CrosswalkMode.ForceRemove]: "NodeController.CROSSWALK_MODE[NodeController.CrosswalkMode.Off]",
};
const CROSSWALK_FALLBACKS: Record<number, string> = {
	[CrosswalkMode.Default]:     "Auto",
	[CrosswalkMode.ForceAdd]:    "On",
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
				<Tooltip tooltip={translate("Tooltip.LABEL[NodeController.Panel.CrosswalkToggleAll]") ?? "Toggle all crosswalks off / auto"}>
					<Button
						variant="flat"
						className={classNames(styles.dataCell, styles.allCell, {
							[styles.toggleOff]: ends.every(
								(s) => s.CrosswalkMode === CrosswalkMode.ForceRemove
							),
						})}
						onSelect={() => {
							const allRemove = ends.every(
								(s) => s.CrosswalkMode === CrosswalkMode.ForceRemove
							);
							const newMode = allRemove
								? CrosswalkMode.Default
								: CrosswalkMode.ForceRemove;
							ends.forEach((_, i) =>
								triggerSetCrosswalk(i, newMode)
							);
						}}
					>
						{ends.every(
							(s) => s.CrosswalkMode === CrosswalkMode.ForceRemove
						)
							? (translate(CROSSWALK_LOCALE_KEYS[CrosswalkMode.ForceRemove]) ?? "Off")
							: (translate(CROSSWALK_LOCALE_KEYS[CrosswalkMode.Default]) ?? "Auto")}
					</Button>
				</Tooltip>
			)}
			{visible.map((seg) => (
				<Tooltip
					key={seg.Index}
					tooltip={translate("Tooltip.LABEL[NodeController.Panel.CrosswalkCycle]") ?? "Click to cycle: Auto → On → Off"}
				>
					<Button
						variant="flat"
						className={classNames(
							styles.dataCell,
							getCrosswalkClass(seg.CrosswalkMode)
						)}
						onSelect={() =>
							triggerSetCrosswalk(
								seg.Index,
								nextCrosswalkMode(seg.CrosswalkMode)
							)
						}
					>
						{translate(CROSSWALK_LOCALE_KEYS[seg.CrosswalkMode]) ?? CROSSWALK_FALLBACKS[seg.CrosswalkMode] ?? "Auto"}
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
	suffix: string;
	decimals?: number;
	defaultValue?: number;
	allValue?: number;
	isInt?: boolean;
	onCommit: (segIndex: number, value: number) => void;
}

const DataCells = ({ ends, activeTab, getRaw, suffix, decimals = 1, defaultValue = 0, allValue, isInt, onCommit }: DataCellsProps) => {
	const isAllTab = activeTab === -1;
	const visible = isAllTab ? ends : ends.filter((_, i) => i === activeTab);

	// Compute average for the "All" column (overridable via allValue)
	const avg = allValue !== undefined
		? allValue
		: ends.length > 0
			? ends.reduce((sum, seg) => sum + getRaw(seg), 0) / ends.length
			: 0;

	return (
		<div className={styles.dataCells}>
			{isAllTab && ends.length > 1 && (
				<EditableCell
					key="all"
					value={avg}
					suffix={suffix}
					decimals={decimals}
					highlighted={false}
					isAllCell
					isInt={isInt}
					onCommit={(val: number) => onCommit(-1, val)}
				/>
			)}
			{visible.map((seg) => {
				const raw = getRaw(seg);
				const modified = Math.abs(raw - defaultValue) > 0.01;
				return (
					<EditableCell
						key={seg.Index}
						value={raw}
						suffix={suffix}
						decimals={decimals}
						highlighted={activeTab === seg.Index}
						isModified={modified}
						isInt={isInt}
						onCommit={(val: number) => onCommit(seg.Index, val)}
					/>
				);
			})}
			{visible.length === 0 && (
				<span className={styles.dataCell}>—</span>
			)}
		</div>
	);
};

// =====================================================================
// EditableCell sub-component
// =====================================================================

interface EditableCellProps {
	value: number;
	suffix: string;
	decimals: number;
	highlighted: boolean;
	isAllCell?: boolean;
	isModified?: boolean;
	isInt?: boolean;
	onCommit: (value: number) => void;
}

const EditableCell = ({ value, suffix, decimals, highlighted, isAllCell, isModified, isInt, onCommit }: EditableCellProps) => {
	const [editing, setEditing] = useState(false);

	const baseStep = decimals > 0 ? Math.pow(10, -decimals) : 1;

	const dragTransformation = useCallback((base: number, delta: number) =>
		parseFloat((base + 60 * delta).toFixed(decimals + 2)),
		[decimals]
	);

	const handleWheel = useCallback((e: React.WheelEvent) => {
		e.preventDefault();
		let step = baseStep;
		if (e.shiftKey) step *= 10;
		if (e.ctrlKey) step *= 0.1;
		const direction = e.deltaY < 0 ? 1 : -1;
		const newVal = parseFloat((value + direction * step).toFixed(decimals + 2));
		onCommit(newVal);
	}, [value, baseStep, decimals, onCommit]);

	if (editing) {
		return (
			<FocusDisabled>
				{isInt
					? <VC.IntInput
						className={classNames(styles.dataCell, styles.dataCellInput)}
						value={Math.round(value)}
						onChange={onCommit}
						onBlur={() => setEditing(false)}
					/>
					: <VC.FloatInput
						className={classNames(styles.dataCell, styles.dataCellInput)}
						value={value}
						fractionDigits={decimals}
						onChange={onCommit}
						onBlur={() => setEditing(false)}
					/>
				}
			</FocusDisabled>
		);
	}

	return (
		<VC.DraggableValue
			value={value}
			onChange={onCommit}
			dragTransformation={dragTransformation}
			disabled={editing}
		>
			<span
				className={classNames(styles.dataCell, {
					[styles.highlighted]: highlighted,
					[styles.allCell]: isAllCell,
					[styles.isModified]: isModified && !isAllCell,
				})}
				onClick={() => setEditing(true)}
				onWheel={handleWheel}
			>
				{value.toFixed(decimals)}{suffix}
			</span>
		</VC.DraggableValue>
	);
};
