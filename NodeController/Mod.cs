using System.Reflection;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Colossal.IO.AssetDatabase;
using Game.Input;
using NodeController.Extensions;
using NodeController.Main.Rendering;
using NodeController.Main.Systems;
using NodeController.Main.Tools;
using NodeController.Main.UISystems;

namespace NodeController
{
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

        // Input action: toggle the NodeController tool on/off
        public const string kToggleToolActionName = "ToggleTool";
        public static ProxyAction m_ToggleToolAction;

        // Input actions: rotate left/right nudge
        public const string kRotateLeftActionName = "RotateLeft";
        public static ProxyAction m_RotateLeftAction;
        public const string kRotateRightActionName = "RotateRight";
        public static ProxyAction m_RotateRightAction;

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
            m_ToggleToolAction.shouldBeEnabled = true;

            m_RotateLeftAction = m_Setting.GetAction(kRotateLeftActionName);
            m_RotateLeftAction.shouldBeEnabled = true;
            m_RotateRightAction = m_Setting.GetAction(kRotateRightActionName);
            m_RotateRightAction.shouldBeEnabled = true;

            AssetDatabase.global.LoadSettings(nameof(NodeController),
                m_Setting, new Setting(this));

            // Register systems (InputSystem first — processes input before Tool manages preview lifecycle)
            updateSystem.UpdateAt<NodeControllerInputSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<NodeControllerTool>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<NCUISystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<NCTooltipSystem>(SystemUpdatePhase.UITooltip);
            updateSystem.UpdateAt<NCOverlayRenderSystem>(SystemUpdatePhase.Rendering);
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
            if (m_Setting != null)
            {
                m_Setting.UnregisterInOptionsUI();
                m_Setting = null;
            }
        }
    }
}