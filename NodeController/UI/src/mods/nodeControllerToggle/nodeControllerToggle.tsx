import { useCallback } from "react";
import classNames from "classnames";
import { Button } from "cs2/ui";
import { useValue } from "cs2/api";
import { tool } from "cs2/bindings";
import { isToolActive$, triggerSelectTool } from "bindings";
import nodeControllerIcon from "images/NodeControllerTest.svg";
import styles from "./nodeControllerToggle.module.scss";

export const NodeControllerToggle = () => {
  const isActive = useValue(isToolActive$.binding);

  const toggleTool = useCallback(() => {
    if (isActive) {
      tool.selectTool(tool.DEFAULT_TOOL);
    } else {
      triggerSelectTool();
    }
  }, [isActive]);

  return (
    <Button
      src={nodeControllerIcon}
      variant="floating"
      className={classNames(styles.toggle, { [styles.selected]: isActive })}
      onSelect={toggleTool}
    />
  );
};
