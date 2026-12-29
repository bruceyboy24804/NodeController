using System.Collections.Generic;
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

    public enum ButtonPosition
    {
        TopLeft,
        UniversalModMenu
    }
    
	public enum StraightenMode
	{
		RoadDirection,
		NodeAngle,
	}
    
    [FileLocation(nameof(NodeController))]
    [SettingsUIGroupOrder(KGeneralGroup, KRotationScrollAdjustment, KFreeFormScrollAdjustment, KGeneralBindings, KEditModeKeybinds, KRotateEndsModeKeybinds, KResetBindings)]
    [SettingsUIShowGroupName(KGeneralGroup, KRotationScrollAdjustment, KFreeFormScrollAdjustment, KGeneralBindings, KEditModeKeybinds, KRotateEndsModeKeybinds, KResetBindings)]
    [SettingsUITabOrder(KSection, KKeybindingSection)]
    
    public partial class Setting : ModSetting
    {
        internal static Setting Instance { get; private set; }
        public const string KSection = "Main";
        public const string KGeneralGroup = "General";
        public const string KKeybindingSection = "KeyBindings";
        public const string KGeneralBindings = "GeneralKeybinds";
        public const string KEditModeKeybinds = "EditModeKeybinds";
        public const string KRotateEndsModeKeybinds = "RotateEndsModeKeybinds";
        public const string KResetBindings = "ResetBindings";
        public const string KRotationScrollAdjustment = "RotationScrollAdjustment";
        public const string KFreeFormScrollAdjustment = "FreeFormScrollAdjustment";

        public Setting(IMod mod) : base(mod)
        {
            Instance = this;

            SetDefaults();
        }


        [SettingsUISection(KSection, KGeneralGroup)]
        public bool EnableMouseRotation { get; set; }
        
        [SettingsUISection(KSection, KGeneralGroup)]
        public bool EnableScrollWheelFreeForm { get; set; }
        
        [SettingsUIHidden]
        [SettingsUISection(KSection, KGeneralGroup)]
        public bool DisableBindings { get; set; }
        
        [SettingsUISection(KSection, KGeneralGroup)]
        public ButtonPosition ButtonPosition { get; set; }

		[SettingsUISection(KSection, KGeneralGroup)]
		public StraightenMode StraightenMode { get; set; }

        
        
		[SettingsUISection(KSection, KGeneralGroup)]
		[SettingsUISlider(min = -90f, max = 90f, step = 1f, scalarMultiplier = 1f, unit = Unit.kAngle)]
		public float StraightenAngle { get; set; }
        
        [SettingsUIHideByCondition(typeof(Setting), nameof(EnableMouseRotation), true)]
        [SettingsUISection(KSection, KRotationScrollAdjustment)]
        [SettingsUISlider(min = 1, max = 90, step = 1, unit = Unit.kAngle)]
        public int ScrollWheelRotationAnglePositive { get; set; }
        
        [SettingsUIHideByCondition(typeof(Setting), nameof(EnableMouseRotation), true)]
        [SettingsUISection(KSection, KRotationScrollAdjustment)]
        [SettingsUISlider(min = -1, max = -90, step = 1, unit = Unit.kAngle)]
        public int ScrollWheelRotationAngleNegative { get; set; }
       

        [SettingsUIHideByCondition(typeof(Setting), nameof(EnableScrollWheelFreeForm), true)]
        [SettingsUISection(KSection, KFreeFormScrollAdjustment)]
        [SettingsUISlider(min = 1, max = 20, step = 1, unit = Unit.kAngle)]
        public int ScrollWheelVerticalPositiveIncrement { get; set; }
        
        [SettingsUIHideByCondition(typeof(Setting), nameof(EnableScrollWheelFreeForm), true)]
        [SettingsUISection(KSection, KFreeFormScrollAdjustment)]
        [SettingsUISlider(min = -1, max = -20, step = 1, unit = Unit.kAngle)]
        public int ScrollWheelVerticalNegativeIncrement { get; set; }
        
        [SettingsUIHideByCondition(typeof(Setting), nameof(EnableScrollWheelFreeForm), true)]
        [SettingsUISection(KSection, KFreeFormScrollAdjustment)]
        [SettingsUISlider(min = 1, max = 20, step = 1, unit = Unit.kAngle)]
        public int ScrollWheelYPositiveIncrement { get; set; }
        
        [SettingsUIHideByCondition(typeof(Setting), nameof(EnableScrollWheelFreeForm), true)]
        [SettingsUISection(KSection, KFreeFormScrollAdjustment)]
        [SettingsUISlider(min = -1, max = -20, step = 1, unit = Unit.kAngle)]
        public int ScrollWheelYNegativeIncrement { get; set; }
        
        [SettingsUIHideByCondition(typeof(Setting), nameof(EnableScrollWheelFreeForm), true)]
        [SettingsUISection(KSection, KFreeFormScrollAdjustment)]
        [SettingsUISlider(min = 1, max = 20, step = 1, unit = Unit.kAngle)]
        public int ScrollWheelXPositiveIncrement { get; set; }
        
        [SettingsUIHideByCondition(typeof(Setting), nameof(EnableScrollWheelFreeForm), true)]
        [SettingsUISection(KSection, KFreeFormScrollAdjustment)]
        [SettingsUISlider(min = -1, max = -20, step = 1, unit = Unit.kAngle)]
        public int ScrollWheelXNegativeIncrement { get; set; }

        [SettingsUISection(KSection, KGeneralGroup)]
        [SettingsUIButton]
        [SettingsUIConfirmation]
        public bool RemoveAllSavedData
        {
            set
            {
                Mod.LOG.Info("Removing all NodeController serialized ECS components");
                var em = World.DefaultGameObjectInjectionWorld?.EntityManager ?? default;
                if (em == default) return;

                var nodeDataQuery = new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<NcNodeData>()
                    .Build(em);
                em.RemoveComponent<NcNodeData>(nodeDataQuery);
                nodeDataQuery.Dispose();

                var segEndQuery = new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<NcSegmentEndData>()
                    .Build(em);
                em.RemoveComponent<NcSegmentEndData>(segEndQuery);
                segEndQuery.Dispose();

                var stretchQuery = new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<NcStretch>()
                    .Build(em);
                em.RemoveComponent<NcStretch>(stretchQuery);
                stretchQuery.Dispose();

                var twistQuery = new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<NcTwist>()
                    .Build(em);
                em.RemoveComponent<NcTwist>(twistQuery);
                twistQuery.Dispose();

                var cornerOffsetQuery = new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<NcCornerOffset>()
                    .Build(em);
                em.RemoveComponent<NcCornerOffset>(cornerOffsetQuery);
                cornerOffsetQuery.Dispose();

                Mod.LOG.Info("NodeController serialized ECS components removed");
            }
        }

        public override void SetDefaults()
        {
            EnableMouseRotation = true;
            DisableBindings = true;
            ScrollWheelRotationAnglePositive = 1;
            ScrollWheelRotationAngleNegative = -1;
            StraightenMode = StraightenMode.RoadDirection;
            StraightenAngle = 0f;
            ButtonPosition = ButtonPosition.UniversalModMenu;
            EnableScrollWheelFreeForm = false;
            ScrollWheelVerticalPositiveIncrement = 1;
            ScrollWheelVerticalNegativeIncrement = -1;
            ScrollWheelYPositiveIncrement = 1;
            ScrollWheelYNegativeIncrement = -1;
            ScrollWheelXPositiveIncrement = 1;
            ScrollWheelXNegativeIncrement = -1;
        }
        
    }
}
