using Game.UI.Widgets;
using NodeController.Extensions;

namespace NodeController.Main.Tools.ToolModes {
	using Game.UI.Localization;
	using Game.UI.Tooltip;

	/// <summary>
	/// A plain tooltip entry wrapping any game IWidget.
	/// Use the static factories for common cases.
	/// </summary>
	public record TooltipEntry : ITooltipEntry {
		/// <summary>The widget to display.</summary>
		public IWidget Widget { get; }

		/// <summary>Wraps any pre-built game tooltip widget directly.</summary>
		public TooltipEntry(IWidget widget) {
			Widget = widget;
		}

		/// <summary>Creates a locale-lookup string tooltip via Common.ACTION[localeKey].</summary>
		public static TooltipEntry FromLocale(string localeKey, params object[] args) =>
			new TooltipEntry(new StringTooltip { value = LocalizedString.Id($"Common.ACTION[{localeKey}]") });

		/// <summary>Creates a string tooltip from an already-translated or dynamically formatted string.</summary>
		public static TooltipEntry Raw(string text) =>
			new TooltipEntry(new StringTooltip { value = text });

		/// <summary>Creates a string tooltip from a format string and args.</summary>
		public static TooltipEntry Raw(string localeKey, params object[] args)
		{
			var format = LocaleHelper.Translate($"Common.ACTION[{localeKey}]") ?? localeKey;
			return new TooltipEntry(new StringTooltip { value = string.Format(format, args) });
		}
	}
}
