using System.Linq;

namespace NodeController.Main.Systems {
using System.Collections.Generic;
using Game.Input;
using Game.Tools;
using Game.UI.Tooltip;
using Unity.Mathematics;
using UnityEngine;
using Game.UI.Widgets;
using NodeController.Main.Tools;
using NodeController.Main.Tools.ToolModes;

public partial class NcTooltipSystem : TooltipSystemBase
{
		// ── Dependencies ────────────────────────────────────────────────────────
		private ToolSystem         _toolSystem;
		private NodeControllerTool _ncTool;

		// ── The three actions whose display names we override ───────────────────
		private ProxyAction m_ApplyAction;
		private ProxyAction m_SecondaryApplyAction;
		private ProxyAction m_PreciseRotation;

		// ── DisplayNameOverride table (keyed by action) ──────────────────────────
		// Entries are created on first use and reused; .active controls visibility.
		private readonly Dictionary<ProxyAction, DisplayNameOverride> _overrides
			= new Dictionary<ProxyAction, DisplayNameOverride>();
		private readonly Dictionary<ProxyAction, InputHintTooltip>
			hintCache = new Dictionary<ProxyAction, InputHintTooltip>();

		// ────────────────────────────────────────────────────────────────────────
		protected override void OnCreate()
		{
			base.OnCreate();
			_toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
			_ncTool     = World.GetOrCreateSystemManaged<NodeControllerTool>();

			var im = InputManager.instance;
			if (im != null)
			{
				m_ApplyAction          = im.FindAction(InputManager.kToolMap, "Apply");
				m_SecondaryApplyAction = im.FindAction(InputManager.kToolMap, "Secondary Apply");
				m_PreciseRotation      = im.FindAction(InputManager.kToolMap, "Precise Rotation");
			}
		}

		protected override void OnDestroy()
		{
			foreach (var kvp in _overrides)
				kvp.Value.Dispose();
			_overrides.Clear();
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
		// ── Main update ─────────────────────────────────────────────────────────
		protected override void OnUpdate()
		{
			// Only run when the NC tool is active and we are on keyboard+mouse.
			if (_toolSystem.activeTool is not NodeControllerTool ||
			    InputManager.instance.activeControlScheme is not InputManager.ControlScheme.KeyboardAndMouse)
			{
				DeactivateAllOverrides();
				return;
			}

			var mode = _ncTool.CurrentMode;

			// --- World-space overlay text (independent of hint entries) ----------
			if (mode != null && mode.GetExtraInfo(
				    out var extraText, out Color _, out float _, out float3 _, out float3 _)
			    && !string.IsNullOrEmpty(extraText))
			{
				AddMouseTooltip(new StringTooltip { value = extraText });
			}
			var actions = mode.GetActions();
			if (actions != null)
			{
				foreach (var action in actions)
				{
					if (action == null || !action.isSet) continue;
					var hint = GetOrCreateHint(action);
					if (hint == null) continue;
					hint.Refresh(InputManager.DeviceType.Keyboard);
					AddMouseTooltip(hint);
				}
			}
			// --- Hint tooltip entries (DisplayNameOverride + InputHintTooltip) -----
			// Always called so stale overrides are deactivated when mode is null.
			var entries = mode?.GetHintTooltips(m_ApplyAction, m_SecondaryApplyAction, m_PreciseRotation);
			ShowHintEntries(entries, InputManager.DeviceType.Mouse);
		}

		// ── Hint entry rendering ────────────────────────────────────────────────
		/// <summary>
		/// Applies DisplayNameOverride on the three canonical actions and emits
		/// InputHintTooltip rows for every entry. Always called so stale overrides
		/// are deactivated when the entry list is null or empty.
		/// </summary>
		private void ShowHintEntries(IReadOnlyList<ITooltipEntry> entries, InputManager.DeviceType device)
		{
			var activeActions = new HashSet<ProxyAction>();

			if (entries != null)
			{
				for (var i = 0; i < entries.Count; i++)
				{
					switch (entries[i])
					{
						case HintTooltipEntry { Action: not null } hint:
						{
							activeActions.Add(hint.Action);

							// Only the three core actions get a DisplayNameOverride.
							
							if(IsCoreAction(hint.Action))
							{
								if (!_overrides.TryGetValue(hint.Action, out var dno))
								{
									dno = new DisplayNameOverride(
										"NodeController.HintTooltip.Tooltip",
										hint.Action,
										hint.Text,
										1);
									_overrides[hint.Action] = dno;
								}

								dno.displayName = hint.Text;
								dno.active      = true;
							}
								
							

							// Emit the key-icon row, skipping paths that are not useful
							// as standalone icons in the Mouse tooltip area, and skipping
							// actions that have no binding assigned.
							var inputHint = new InputHintTooltip(hint.Action);
							inputHint.Refresh(device);

							if (inputHint.path != PathSegment.Empty &&
							    inputHint.path != "Tool/Secondary ApplyMouse" &&
							    inputHint.path != "Tool/ApplyMouse")
							{
								AddMouseTooltip(inputHint);
							}
							break;
						}
						case TooltipEntry plain:
							AddMouseTooltip(plain.Widget);
							break;
					}
				}
			}

			// Deactivate overrides for actions no longer in the current entry list.
			foreach (var kvp in _overrides)
			{
				if (kvp.Value.active && !activeActions.Contains(kvp.Key))
					kvp.Value.active = false;
			}
		}

		// ── Helpers ─────────────────────────────────────────────────────────────
		private void DeactivateAllOverrides()
		{
			foreach (var kvp in _overrides)
				if (kvp.Value.active) kvp.Value.active = false;
		}
		private bool IsCoreAction(ProxyAction action)
		{
			return ReferenceEquals(action, m_ApplyAction) ||
			       ReferenceEquals(action, m_SecondaryApplyAction) ||
			       ReferenceEquals(action, m_PreciseRotation);
		}
		
		
	}
}