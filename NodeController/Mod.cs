using Game.Net;
using Game.Rendering;
using Game.Simulation;

namespace NodeController {
	using System.Reflection;
	using Game.Input;
	using Game.Modding;
	using Game.SceneFlow;
	using Game;
	using Colossal.IO.AssetDatabase;
	using Colossal.Logging;
	using NodeController.Extensions;
	using NodeController.Main.Rendering;
	using NodeController.Main.Systems;
	using NodeController.Main.Tools;
	using NodeController.Main.UISystems;

    public class Mod : IMod
    {
        public static ILog log = LogManager.GetLogger($"{nameof(NodeController)}.{nameof(Mod)}")
            .SetShowsErrorsInUI(false);
        public static string Version =>
            Assembly.GetExecutingAssembly().GetName().Version.ToString(4);
        public static string Name =>
            Assembly.GetExecutingAssembly().GetName().Name;
        public static string InformationalVersion =>
            Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                .InformationalVersion;
        public static string modName => nameof(NodeController);

        public static Setting m_Setting;

        public const string kToggleToolActionName = "ToggleTool";
        public static ProxyAction m_ToggleToolAction;

        public const string kRotateLeftActionName = "RotateLeft";
        public static ProxyAction m_RotateLeftAction;
        public const string kRotateRightActionName = "RotateRight";
        public static ProxyAction m_RotateRightAction;

        public const string kResetNodeActionName = "ResetNode";
        public static ProxyAction m_ResetNodeAction;
        public const string kStraightenActionName = "StraightenNode";
        public static ProxyAction m_StraightenAction;

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info(nameof(OnLoad));

            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
                log.Info($"Current mod asset at {asset.path}");

            m_Setting = new Setting(this);
            m_Setting.RegisterInOptionsUI();
            foreach (var item in new LocaleHelper(modName+".Locale.json").GetAvailableLanguages())
            {
                GameManager.instance.localizationManager.AddSource(item.LocaleId, item);
            }
            m_Setting.RegisterKeyBindings();

            m_ToggleToolAction = m_Setting.GetAction(kToggleToolActionName);
            if (m_ToggleToolAction != null) m_ToggleToolAction.shouldBeEnabled = true;

            m_RotateLeftAction = m_Setting.GetAction(kRotateLeftActionName);
            if (m_RotateLeftAction != null) m_RotateLeftAction.shouldBeEnabled = true;
            m_RotateRightAction = m_Setting.GetAction(kRotateRightActionName);
            if (m_RotateRightAction != null) m_RotateRightAction.shouldBeEnabled = true;

            m_ResetNodeAction = m_Setting.GetAction(kResetNodeActionName);
            if (m_ResetNodeAction != null) m_ResetNodeAction.shouldBeEnabled = true;
            m_StraightenAction = m_Setting.GetAction(kStraightenActionName);
            if (m_StraightenAction != null) m_StraightenAction.shouldBeEnabled = true;

            AssetDatabase.global.LoadSettings(nameof(NodeController),
                m_Setting, new Setting(this));
            updateSystem.World.GetOrCreateSystemManaged<GeometrySystem>().Enabled = false;
            updateSystem.UpdateBefore<NCGeometrySystem, GeometrySystem>(SystemUpdatePhase.Modification4);
            updateSystem.UpdateAt<NodeControllerInputSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<NodeControllerTool>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<NCUISystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<NCTooltipSystem>(SystemUpdatePhase.UITooltip);
            updateSystem.UpdateAt<NCOverlayRenderSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAfter<NCBankingSystem, BatchDataSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAfter<NCStretchSystem, GeometrySystem>(SystemUpdatePhase.Modification4);
            updateSystem.UpdateAfter<NCStretchSystem, SecondaryLaneSystem>(SystemUpdatePhase.Modification4B);
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));

            if (m_ToggleToolAction != null) m_ToggleToolAction.shouldBeEnabled = false;
            if (m_RotateLeftAction != null) m_RotateLeftAction.shouldBeEnabled = false;
            if (m_RotateRightAction != null) m_RotateRightAction.shouldBeEnabled = false;
            if (m_ResetNodeAction != null) m_ResetNodeAction.shouldBeEnabled = false;
            if (m_StraightenAction != null) m_StraightenAction.shouldBeEnabled = false;
            if (m_Setting != null)
            {
                m_Setting.UnregisterInOptionsUI();
                m_Setting = null;
            }
        }
    }
}
