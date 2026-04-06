namespace NodeController.Main.Systems {
	using System.Collections.Generic;
	using Game.Input;
	using Game.Tools;
	using Game.UI.Tooltip;
	using Unity.Mathematics;
	using UnityEngine;
	using NodeController.Extensions;
	using NodeController.Main.Tools;

	/// <summary>
	/// Tooltip system that shows context-sensitive hint tooltips
	/// based on the current tool mode. Uses InputHintTooltip for
	/// registered ProxyActions returned by GetHintActions(), and
	/// StringTooltip for dynamic context text from GetToolInfo().
	/// </summary>
	public partial class NCTooltipSystem : TooltipSystemBase
	{
		private PrefixedLogger m_Log;
		private ToolSystem toolSystem;
		private NodeControllerTool ncTool;

		// Cached InputHintTooltip instances keyed by ProxyAction
		private readonly Dictionary<ProxyAction, InputHintTooltip>
			hintCache = new Dictionary<ProxyAction, InputHintTooltip>();

		protected override void OnCreate()
		{
			base.OnCreate();
			m_Log = new PrefixedLogger(nameof(NCTooltipSystem));
			toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
			ncTool = World.GetOrCreateSystemManaged<NodeControllerTool>();

			// Only run when our tool is active
			toolSystem.EventToolChanged += OnToolChanged;
			Enabled = false;
		}

		private void OnToolChanged(ToolBaseSystem tool)
		{
			Enabled = tool == ncTool;
		}

		protected override void OnDestroy()
		{
			if (toolSystem != null)
				toolSystem.EventToolChanged -= OnToolChanged;
			base.OnDestroy();
		}

		private InputHintTooltip GetOrCreateHint(ProxyAction action)
		{
			if (action == null) return null;
			if (!hintCache.TryGetValue(action, out var hint))
			{
				hint = new InputHintTooltip(action);
				hintCache[action] = hint;
			}
			return hint;
		}

		protected override void OnUpdate()
		{
			var mode = ncTool.CurrentMode;
			if (mode == null)
				return;

			// Extra info from the mode (e.g. grade %, rotation °)
			if (mode.GetExtraInfo(
				out var extraText, out Color extraColor,
				out float extraSize, out float3 extraPos,
				out float3 extraDir))
			{
				if (!string.IsNullOrEmpty(extraText))
				{
					AddMouseTooltip(new StringTooltip
					{
						value = extraText
					});
				}
			}

			// String tooltips from mode's GetToolInfo()
			var text = mode.GetToolInfo();
			if (!string.IsNullOrEmpty(text))
			{
				var lines = text.Split('\n');
				foreach (var line in lines)
				{
					if (!string.IsNullOrEmpty(line))
					{
						AddMouseTooltip(new StringTooltip
						{
							value = line
						});
					}
				}
			}

			// InputHintTooltips from mode's GetHintActions()
			var scheme = InputManager.instance.activeControlScheme;
			var isKbm = scheme == InputManager.ControlScheme
				.KeyboardAndMouse;
			if (!isKbm) return;

			var actions = mode.GetHintActions();
			if (actions != null)
			{
				foreach (var action in actions)
				{
					var hint = GetOrCreateHint(action);
					if (hint == null) continue;
					hint.Refresh(InputManager.DeviceType.Keyboard);
					AddMouseTooltip(hint);
				}
			}

			// Modifier key hints (non-bindable, Platter-style fake bindings)
			var modHints = mode.GetModifierHints();
			if (modHints != null)
			{
				foreach (var modHint in modHints)
				{
					if (!string.IsNullOrEmpty(modHint))
					{
						AddMouseTooltip(new StringTooltip
						{
							value = modHint
						});
					}
				}
			}
		}
	}
}
