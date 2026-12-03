import {NodeControllerToggle} from "./nodeControllerToggle/nodeControllerToggle";
import {panelPosition$, PanelPosition} from "../bindings";
import {useValue} from "cs2/api";

/** Rendered inside the TopLeft toolbar slot — hidden when UniversalModMenu is chosen. */
export const TopLeftToggle = () => {
    const panelPosition = useValue(panelPosition$.binding);
    if (panelPosition !== PanelPosition.TopLeft) return null;
    return <NodeControllerToggle />;
};

/** Rendered inside the UniversalModMenu slot — hidden when TopLeft is chosen. */
export const UniversalModMenuToggle = () => {
    const panelPosition = useValue(panelPosition$.binding);
    if (panelPosition !== PanelPosition.UniversalModMenu) return null;
    return <NodeControllerToggle />;
};
