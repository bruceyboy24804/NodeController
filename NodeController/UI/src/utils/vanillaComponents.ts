import { ModuleRegistry } from "cs2/modding";



interface VanillaComponents {
	FloatSliderField: any;
}

export const VC: VanillaComponents = {
	FloatSliderField: null,
};

export const initializeVanillaComponents = (moduleRegistry: ModuleRegistry) => {
	const sliderModule = moduleRegistry.registry.get(
		"game-ui/editor/widgets/fields/number-slider-field.tsx"
	);
	if (sliderModule) {
		VC.FloatSliderField = sliderModule.FloatSliderField;
	}
};
