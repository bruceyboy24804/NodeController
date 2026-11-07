using System;
using Game.Net;
using Game.Rendering;
using Game.Simulation;

namespace NodeController {
    using System.Collections.Generic;
    using System.Linq;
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
        public static ILog LOG = LogManager.GetLogger($"{nameof(NodeController)}.{nameof(Mod)}")
            .SetShowsErrorsInUI(false);
        public static string Version =>
            Assembly.GetExecutingAssembly().GetName().Version.ToString(4);
        public static string Name =>
            Assembly.GetExecutingAssembly().GetName().Name;
        public static string InformationalVersion =>
            Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                .InformationalVersion;
        public static string ModName => nameof(NodeController);

        public static Setting MSetting;
        
        public void OnLoad(UpdateSystem updateSystem)
        {
            LOG.Info(nameof(OnLoad));

            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
                LOG.Info($"Current mod asset at {asset.path}");

            MSetting = new Setting(this);
            MSetting.RegisterInOptionsUI();
            foreach (var item in new LocaleHelper(ModName+".Locale.json").GetAvailableLanguages())
            {
                GameManager.instance.localizationManager.AddSource(item.LocaleId, item);
            }
            RegisterCustomScrollActions();
            MSetting.RegisterKeyBindings();

            

            AssetDatabase.global.LoadSettings(nameof(NodeController),
                MSetting, new Setting(this));
            updateSystem.World.GetOrCreateSystemManaged<GeometrySystem>().Enabled = false;
            updateSystem.UpdateBefore<NcGeometrySystem, GeometrySystem>(SystemUpdatePhase.Modification4);
            updateSystem.UpdateAt<NodeControllerTool>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<NCUISystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<NcTooltipSystem>(SystemUpdatePhase.UITooltip);
            updateSystem.UpdateAt<NcOverlayRenderSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAfter<NcVehicleBankingSystem, ObjectInterpolateSystem>(SystemUpdatePhase.Rendering);
            // NcBankingSystem stays off: lane instances are translation-only, with the curve in
            // CurveMatrix, so rolling the instance turns it around world Z instead of the lane.
            //updateSystem.UpdateAfter<NcBankingSystem, BatchDataSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAfter<NcStretchSystem, SecondaryLaneSystem>(SystemUpdatePhase.Modification4B);
            //updateSystem.UpdateAfter<NcCornerOffsetSystem, GeometrySystem>(SystemUpdatePhase.Modification4);
            //updateSystem.UpdateAfter<NcCornerOffsetSystem, SecondaryLaneSystem>(SystemUpdatePhase.Modification4B);
            updateSystem.UpdateAt<ModRaycastSystem>(SystemUpdatePhase.Raycast);
            updateSystem.UpdateAt<NCSearchSystem>(SystemUpdatePhase.Modification5);
        }

        private void RegisterCustomScrollActions()
        {
            var preciseRotation = InputManager.instance.FindAction(InputManager.kToolMap, "Precise Rotation");
            if (preciseRotation == null)
            {
                LOG.Error("RegisterCustomScrollActions() -- Could not find Precise Rotation action");
                return;
            }

            RegisterCustomScrollAction("XAxisAction", preciseRotation, new []{ new Tuple<string, string>("alt", "<Keyboard>/alt") } );
            RegisterCustomScrollAction("YAxisAction", preciseRotation, new []{ new Tuple<string, string>("ctrl", "<Keyboard>/ctrl") } );
            RegisterCustomScrollAction("VerticalMovementAction", preciseRotation, new []{ new Tuple<string, string>("ctrl", "<Keyboard>/ctrl"),new Tuple<string, string>("shift", "<Keyboard>/shift")});
        }

        private void RegisterCustomScrollAction(
            string actionName,
            ProxyAction sourceAction,
            Tuple<string, string>[] modifierNameAndPaths)
        {
            var composites = sourceAction.composites;
            var customAction = new ProxyAction.Info
            {
                m_Name = actionName,
                m_Map = "NodeController.NodeController.Mod",
                m_Type = ActionType.Vector2,
                m_Composites = composites
                    .Where(pair => pair.Key == InputManager.DeviceType.Mouse)
                    .Select(pair =>
                    {
                        var source = (CompositeInstance)pair.Value.GetMemberValue("m_Source");
                        source.builtIn = false;

                        var modifiedBindings = pair.Value.bindings.Values
                            .Select(binding => {
                                return binding.WithModifiers(
                                    modifierNameAndPaths.Select(m => new ProxyModifier
                                    {
                                        m_Component = binding.component,
                                        m_Name      = m.Item1,
                                        m_Path      = m.Item2,
                                    }).ToList());
                            }).ToList();

                        return new ProxyComposite.Info
                        {
                            m_Device = pair.Key,
                            m_Source = source,
                            m_Bindings = modifiedBindings,
                        };
                    })
                    .ToList(),
            };

            var addActionsMethod = typeof(InputManager).GetMethod("AddActions", BindingFlags.Instance | BindingFlags.NonPublic);
            if (addActionsMethod == null)
            {
                LOG.Error($"RegisterCustomScrollAction({actionName}) -- Could not find InputManager.AddActions");
                return;
            }

            addActionsMethod.Invoke(InputManager.instance, new object[] { new[] { customAction } });

            LOG.Info($"Registered custom scroll action {actionName}");
        }

        public void OnDispose()
        {
            LOG.Info(nameof(OnDispose));
            if (MSetting != null)
            {
                MSetting.UnregisterInOptionsUI();
                MSetting = null;
            }
        }
    }
}
