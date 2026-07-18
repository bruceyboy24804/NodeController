namespace NodeController.Main.Tools.ToolModes {
	using Game.Input;

	/// <summary>Marker interface for tooltip entries returned by tool modes.</summary>
	public interface ITooltipEntry { }

	/// <summary>
	/// A key-binding hint entry.
	/// If Action is set, tooltip system uses InputHintTooltip + DisplayNameOverride.
	/// If Action is null, tooltip system falls back to text.
	/// </summary>
	public sealed class HintTooltipEntry : ITooltipEntry
	{
		/// <summary>The locale key for the label shown next to the key icon.</summary>
		public string Text { get; }

		/// <summary>Optional action for NT-style input hint rendering.</summary>
		public ProxyAction Action { get; }

		

		public HintTooltipEntry(string text, ProxyAction action)
		{
			Action = action;
			Text = action == null ? $"Common.ACTION[{text}]" : text;
		}
	}
}
