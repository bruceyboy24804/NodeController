import styles from "./menuRow.module.scss";
import { Button, Tooltip } from "cs2/ui";
interface props {
  onSelect: () => void;
  icon: string;
  text: string;
  tooltip?: string | null;
  onHover?: () => void;
  onHoverEnd?: () => void;
}
export const MenuRow = (props: props) => {
  return (
    <Tooltip tooltip={props.tooltip ?? ""} direction="right">
      <div
        className={styles.row}
        onMouseEnter={props.onHover}
        onMouseLeave={props.onHoverEnd}
      >
        <Button
          variant="icon"
          className={styles.button}
          onSelect={props.onSelect}
        >
          <div>
            <img style={{ maskImage: `url(${props.icon})` }} />
            {props.text}
          </div>
        </Button>
      </div>
    </Tooltip>
  );
};
