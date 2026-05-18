import { ModuleRegistry } from "cs2/modding";
import { UniqueFocusKey } from "cs2/bindings";

interface VanillaFocusKeys {
  FOCUS_DISABLED: UniqueFocusKey;
}

export const VF: VanillaFocusKeys = {
  FOCUS_DISABLED: null as any,
};

interface VanillaThemes {
  textInput: Record<string, string>;
}

export const VT: VanillaThemes = {
  textInput: {},
};

interface VanillaComponents {
  FloatSliderField: any;
  FloatInput: any;
  IntInput: any;
  DraggableValue: any;
  ToolButton: any;
}

export const VC: VanillaComponents = {
  FloatSliderField: null,
  FloatInput: null,
  IntInput: null,
  DraggableValue: null,
  ToolButton: null,
};

export const initializeVanillaComponents = (moduleRegistry: ModuleRegistry) => {
  const sliderModule = moduleRegistry.registry.get(
    "game-ui/editor/widgets/fields/number-slider-field.tsx",
  );
  if (sliderModule) {
    VC.FloatSliderField = sliderModule.FloatSliderField;
  }

  const floatInputModule = moduleRegistry.registry.get(
    "game-ui/common/input/text/float-input.tsx",
  );
  if (floatInputModule) {
    VC.FloatInput = floatInputModule.FloatInput;
  }

  const intInputModule = moduleRegistry.registry.get(
    "game-ui/common/input/text/int-input.tsx",
  );
  if (intInputModule) {
    VC.IntInput = intInputModule.IntInput;
  }

  const draggableValueModule = moduleRegistry.registry.get(
    "game-ui/common/input/draggable-value/draggable-value.tsx",
  );
  if (draggableValueModule) {
    VC.DraggableValue = draggableValueModule.DraggableValue;
  }

  const toolButtonModule = moduleRegistry.registry.get(
    "game-ui/game/components/tool-options/tool-button/tool-button.tsx",
  );
  if (toolButtonModule) {
    VC.ToolButton = toolButtonModule.ToolButton;
  }

  const textInputThemeModule = moduleRegistry.registry.get(
    "game-ui/editor/widgets/item/editor-item.module.scss",
  );
  if (textInputThemeModule) {
    VT.textInput = textInputThemeModule.classes ?? {};
  }

  const focusKeyModule = moduleRegistry.registry.get(
    "game-ui/common/focus/focus-key.ts",
  );
  if (focusKeyModule) {
    VF.FOCUS_DISABLED = focusKeyModule.FOCUS_DISABLED;
  }
};
