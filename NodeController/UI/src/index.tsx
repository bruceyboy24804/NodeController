import { ModRegistrar } from "cs2/modding";
import { TopLeftToggle, UniversalModMenuToggle } from "mods/panelPositionComponent";
import { NodeControllerPanel } from "mods/nodeControllerPanel/nodeControllerPanel";
import { initializeVanillaComponents } from "utils/vanillaComponents";

const register: ModRegistrar = (moduleRegistry) => {
  initializeVanillaComponents(moduleRegistry);
  moduleRegistry.append("GameTopLeft", TopLeftToggle);
  moduleRegistry.append("UniversalModMenu", UniversalModMenuToggle);
  moduleRegistry.append("Game", NodeControllerPanel);
};

export default register;
