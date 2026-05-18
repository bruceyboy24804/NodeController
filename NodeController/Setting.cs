using Game.UI;

namespace NodeController {
	using Game.Input;
	using Game.Modding;
	using Game.Settings;
	using Game.SceneFlow;
	using Colossal.IO.AssetDatabase;
	using Unity.Collections;
	using Unity.Entities;
	using NodeController.Domain.Components;

	public enum StraightenMode
	{
		RoadDirection,
		NodeAngle,
	}
    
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


        [SettingsUISection(kSection, kGeneralGroup)]
        public bool EnableMouseRotation { get; set; }

		[SettingsUISection(kSection, kGeneralGroup)]
		public StraightenMode StraightenMode { get; set; }

		[SettingsUISection(kSection, kGeneralGroup)]
		[SettingsUISlider(min = -90f, max = 90f, step = 1f, scalarMultiplier = 1f, unit = Unit.kAngle)]
		public float StraightenAngle { get; set; }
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
        
       

        [SettingsUISection(kSection, kGeneralGroup)]
        public bool ResetBindings
        {
            set
            {
                Mod.log.Info("Reset key bindings");
                ResetKeyBindings();
            }
        }

        [SettingsUISection(kSection, kGeneralGroup)]
        [SettingsUIButton]
        [SettingsUIConfirmation]
        public bool RemoveAllSavedData
        {
            set
            {
                Mod.log.Info("Removing all NodeController serialized ECS components");
                var em = World.DefaultGameObjectInjectionWorld?.EntityManager ?? default;
                if (em == default) return;

                var nodeDataQuery = new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<NC_NodeData>()
                    .Build(em);
                em.RemoveComponent<NC_NodeData>(nodeDataQuery);
                nodeDataQuery.Dispose();

                var segEndQuery = new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<NC_SegmentEndData>()
                    .Build(em);
                em.RemoveComponent<NC_SegmentEndData>(segEndQuery);
                segEndQuery.Dispose();

                var stretchQuery = new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<NC_Stretch>()
                    .Build(em);
                em.RemoveComponent<NC_Stretch>(stretchQuery);
                stretchQuery.Dispose();

                var twistQuery = new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<NC_Twist>()
                    .Build(em);
                em.RemoveComponent<NC_Twist>(twistQuery);
                twistQuery.Dispose();

                Mod.log.Info("NodeController serialized ECS components removed");
            }
        }

        public override void SetDefaults()
        {
            EnableMouseRotation = true;
            StraightenMode = StraightenMode.RoadDirection;
            StraightenAngle = 0f;
        }
        
    }
}
