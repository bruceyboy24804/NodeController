import { menuVisibleBinding, isTwoRoads$ } from "bindings";
import styles from "./nodeControllerMenu.module.scss";
import { useValue } from "cs2/api";
import { useEffect } from "react";
import { MenuRow } from "./menuRow/menuRow";
import {
  triggerCalculateShiftByNearby,
  triggerCalculateShiftByIntersections,
  triggerSetShiftBetweenIntersections,
  triggerCalculateTwistByNearby,
  triggerCalculateTwistByIntersections,
  triggerSetTwistBetweenIntersections,
  triggerMakeStraight,
  triggerSetHoveredCorridorButton,
} from "bindings";
import EndsStraightSvg from "../../images/EndsStraight.svg";
import ShiftByNearbySvg from "../../images/ShiftByNearby.svg";
import ShiftByIntersectionsSvg from "../../images/ShiftByIntersections.svg";
import ShiftBetweenIntersectionsSvg from "../../images/ShiftBetweenIntersections.svg";
import TwistByNearbySvg from "../../images/TwistByNearby.svg";
import TwistByIntersectionsSvg from "../../images/TwistByIntersections.svg";
import TwistBetweenIntersectionsSvg from "../../images/TwistBetweenIntersections.svg";
import { useLocalization } from "cs2/l10n";

export const NodeControllerMenu = () => {
  const menuVisible = useValue(menuVisibleBinding);
  const isTwoRoads = useValue(isTwoRoads$.binding);
  const { translate } = useLocalization();

  useEffect(() => {
    if (menuVisible && !isTwoRoads) {
      menuVisibleBinding.update(false);
    }
  }, [isTwoRoads, menuVisible]);

  if (!menuVisible) return null;
  return (
    <div className={styles.panel}>
      <div className={styles.title}>Extras</div>
      <MenuRow
        onSelect={triggerMakeStraight}
        icon={EndsStraightSvg}
        text="Make Straight"
        tooltip={
          translate("Tooltip.LABEL[NodeController.Panel.MakeStraight]") ??
          "Make the ends of each road straight"
        }
      />
      <MenuRow
        onSelect={triggerCalculateShiftByNearby}
        onHover={() => triggerSetHoveredCorridorButton("calculateShiftByNearby")}
        onHoverEnd={() => triggerSetHoveredCorridorButton("")}
        icon={ShiftByNearbySvg}
        text="Shift By Nearby"
        tooltip={
          translate(
            "Tooltip.LABEL[NodeController.Panel.CalculateShiftByNearby]",
          ) ?? "Auto-calculate shift to match nearest parallel roads"
        }
      />
      <MenuRow
        onSelect={triggerCalculateShiftByIntersections}
        onHover={() => triggerSetHoveredCorridorButton("calculateShiftByIntersections")}
        onHoverEnd={() => triggerSetHoveredCorridorButton("")}
        icon={ShiftByIntersectionsSvg}
        text="Shift By Intersections"
        tooltip={
          translate(
            "Tooltip.LABEL[NodeController.Panel.CalculateShiftByIntersections]",
          ) ?? "Auto-calculate shift from road corridor intersections"
        }
      />
      <MenuRow
        onSelect={triggerSetShiftBetweenIntersections}
        onHover={() => triggerSetHoveredCorridorButton("setShiftBetweenIntersections")}
        onHoverEnd={() => triggerSetHoveredCorridorButton("")}
        icon={ShiftBetweenIntersectionsSvg}
        text="Shift Between Intersections"
        tooltip={
          translate(
            "Tooltip.LABEL[NodeController.Panel.SetShiftBetweenIntersections]",
          ) ?? "Distribute shift evenly across the road corridor"
        }
      />
      {/*<MenuRow
        onSelect={triggerCalculateTwistByNearby}
        onHover={() => triggerSetHoveredCorridorButton("calculateTwistByNearby")}
        onHoverEnd={() => triggerSetHoveredCorridorButton("")}
        icon={TwistByNearbySvg}
        text="Twist By Nearby"
        tooltip={
          translate(
            "Tooltip.LABEL[NodeController.Panel.CalculateTwistByNearby]",
          ) ?? "Auto-calculate banking/twist to match nearest roads"
        }
      />
      <MenuRow
        onSelect={triggerCalculateTwistByIntersections}
        onHover={() => triggerSetHoveredCorridorButton("calculateTwistByIntersections")}
        onHoverEnd={() => triggerSetHoveredCorridorButton("")}
        icon={TwistByIntersectionsSvg}
        text="Twist By Intersections"
        tooltip={
          translate(
            "Tooltip.LABEL[NodeController.Panel.CalculateTwistByIntersections]",
          ) ?? "Auto-calculate banking/twist from road corridor"
        }
      />
      <MenuRow
        onSelect={triggerSetTwistBetweenIntersections}
        onHover={() => triggerSetHoveredCorridorButton("setTwistBetweenIntersections")}
        onHoverEnd={() => triggerSetHoveredCorridorButton("")}
        icon={TwistBetweenIntersectionsSvg}
        text="Twist Between Intersections"
        tooltip={
          translate(
            "Tooltip.LABEL[NodeController.Panel.SetTwistBetweenIntersections]",
          ) ?? "Distribute banking/twist evenly across the road corridor"
        }
      />*/}
    </div>
  );
};
