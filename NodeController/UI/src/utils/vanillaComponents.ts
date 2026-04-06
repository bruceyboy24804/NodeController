import { ModuleRegistry } from "cs2/modding";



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
		"game-ui/editor/widgets/fields/number-slider-field.tsx"
	);
	if (sliderModule) {
		VC.FloatSliderField = sliderModule.FloatSliderField;
	}

	const floatInputModule = moduleRegistry.registry.get(
		"game-ui/common/input/text/float-input.tsx"
	);
	if (floatInputModule) {
		VC.FloatInput = floatInputModule.FloatInput;
	}

	const intInputModule = moduleRegistry.registry.get(
		"game-ui/common/input/text/int-input.tsx"
	);
	if (intInputModule) {
		VC.IntInput = intInputModule.IntInput;
	}

	const draggableValueModule = moduleRegistry.registry.get(
		"game-ui/common/input/draggable-value/draggable-value.tsx"
	);
	if (draggableValueModule) {
		VC.DraggableValue = draggableValueModule.DraggableValue;
	}

	const toolButtonModule = moduleRegistry.registry.get(
		"game-ui/game/components/tool-options/tool-button/tool-button.tsx"
	);
	if (toolButtonModule) {
		VC.ToolButton = toolButtonModule.ToolButton;
	}
};
