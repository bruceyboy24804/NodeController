import { ModRegistrar } from "cs2/modding";
import { NodeControllerToggle } from "mods/nodeControllerToggle/nodeControllerToggle";
import { NodeControllerPanel } from "mods/nodeControllerPanel/nodeControllerPanel";
import { initializeVanillaComponents } from "utils/vanillaComponents";

const register: ModRegistrar = (moduleRegistry) => {
  initializeVanillaComponents(moduleRegistry);
  moduleRegistry.append("UniversalModMenu", NodeControllerToggle);
  moduleRegistry.append("Game", NodeControllerPanel);
};

export default register;
