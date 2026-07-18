using Game.Input;
using Game.Settings;
using Game.UI.Localization;

namespace NodeController
{
	
	
	[SettingsUIKeyboardAction(BindingActions.KToggleToolActionName, ActionType.Button, Usages.kToolUsage)]
	[SettingsUIKeyboardAction(BindingActions.KRotateLeftActionName, ActionType.Button, Usages.kToolUsage)]
	[SettingsUIKeyboardAction(BindingActions.KRotateRightActionName, ActionType.Button, Usages.kToolUsage)]
	[SettingsUIKeyboardAction(BindingActions.KResetNodeActionName, ActionType.Button, Usages.kToolUsage)]
	[SettingsUIKeyboardAction(BindingActions.KStraightenActionName, ActionType.Button, Usages.kToolUsage)]
	[SettingsUIMouseAction(BindingActions.KAlignSegmentEndsActionName, ActionType.Button, Usages.kToolUsage)]
	[SettingsUIMouseAction(BindingActions.KChangeMainSlopeActionName, ActionType.Button, Usages.kToolUsage)]
	public partial class Setting
	{
		[SettingsUISection(KKeybindingSection, KGeneralBindings)]
		[SettingsUIKeyboardBinding(BindingKeyboard.N, BindingActions.KToggleToolActionName, ctrl: true)]
		public ProxyBinding ToggleToolBinding { get; set; }

		[SettingsUISection(KKeybindingSection, KEditModeKeybinds)]
		[SettingsUIKeyboardBinding(BindingKeyboard.R, BindingActions.KResetNodeActionName, alt: true)]
		public ProxyBinding ResetNodeBinding { get; set; }

		[SettingsUISection(KKeybindingSection, KEditModeKeybinds)]
		[SettingsUIKeyboardBinding(BindingKeyboard.S, BindingActions.KStraightenActionName, alt: true)]
		public ProxyBinding StraightenNodeBinding { get; set; }

		[SettingsUIDisableByCondition(typeof(Setting), nameof(DisableBindings))]
		[SettingsUISection(KKeybindingSection, KEditModeKeybinds)]
		[SettingsUIMouseBinding(BindingMouse.Left, BindingActions.KAlignSegmentEndsActionName, shift: true)]
		public ProxyBinding AlignMainRoadBinding { get; set; }

		[SettingsUIDisableByCondition(typeof(Setting), nameof(DisableBindings))]
		[SettingsUISection(KKeybindingSection, KEditModeKeybinds)]
		[SettingsUIMouseBinding(BindingMouse.Left, BindingActions.KChangeMainSlopeActionName, alt: true)]
		public ProxyBinding ChangeMainRoadBinding { get; set; }

		

		[SettingsUISection(KKeybindingSection, KRotateEndsModeKeybinds)]
		[SettingsUIKeyboardBinding(BindingKeyboard.LeftArrow, BindingActions.KRotateLeftActionName)]
		public ProxyBinding RotateLeftBinding { get; set; }

		[SettingsUISection(KKeybindingSection, KRotateEndsModeKeybinds)]
		[SettingsUIKeyboardBinding(BindingKeyboard.RightArrow, BindingActions.KRotateRightActionName)]
		public ProxyBinding RotateRightBinding { get; set; }

		
		[SettingsUISection(KKeybindingSection, KResetBindings)]
		public bool ResetBindings
		{
			set
			{
				Mod.LOG.Info("Reset key bindings");
				ResetKeyBindings();
			}
		}
		
		
		

	internal static class BindingActions
	{
		public const string KToggleToolActionName = "ToggleTool";

		public const string KRotateLeftActionName = "RotateLeft";
		public const string KRotateRightActionName = "RotateRight";

		public const string KResetNodeActionName = "ResetNode";
		public const string KStraightenActionName = "StraightenNode";
		public const string KAlignSegmentEndsActionName = "AlignSegmentEnds";
		public const string KChangeMainSlopeActionName = "ChangeMainSlope";
	}
	}
}
