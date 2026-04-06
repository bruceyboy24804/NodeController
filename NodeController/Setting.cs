namespace NodeController {
	using Game.Input;
	using Game.Modding;
	using Game.Settings;
	using Colossal.IO.AssetDatabase;

    [FileLocation(nameof(NodeController))]
    [SettingsUIGroupOrder(kGeneralGroup, kKeybindingGroup)]
    [SettingsUIShowGroupName(kGeneralGroup)]
    [SettingsUIKeyboardAction(Mod.kToggleToolActionName, ActionType.Button,
        usages: new string[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(Mod.kRotateLeftActionName, ActionType.Button,
        usages: new string[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(Mod.kRotateRightActionName, ActionType.Button,
        usages: new string[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(Mod.kResetNodeActionName, ActionType.Button,
        usages: new string[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(Mod.kStraightenActionName, ActionType.Button,
        usages: new string[] { Usages.kToolUsage })]
    public class Setting : ModSetting
    {
        public const string kSection = "Main";
        public const string kGeneralGroup = "General";
        public const string kKeybindingGroup = "KeyBindings";

        public Setting(IMod mod) : base(mod)
        {
        }

        // --- General settings ---

        [SettingsUISection(kSection, kGeneralGroup)]
        public bool EnableMouseRotation { get; set; }

        // --- Key bindings ---

        [SettingsUIKeyboardBinding(BindingKeyboard.N, Mod.kToggleToolActionName, ctrl: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding ToggleToolBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.LeftArrow, Mod.kRotateLeftActionName)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding RotateLeftBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.RightArrow, Mod.kRotateRightActionName)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding RotateRightBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.R, Mod.kResetNodeActionName, alt: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding ResetNodeBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.S, Mod.kStraightenActionName, alt: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding StraightenNodeBinding { get; set; }

        [SettingsUISection(kSection, kKeybindingGroup)]
        public bool ResetBindings
        {
            set
            {
                Mod.log.Info("Reset key bindings");
                ResetKeyBindings();
            }
        }

        public override void SetDefaults()
        {
            EnableMouseRotation = true;
        }
    }
}
