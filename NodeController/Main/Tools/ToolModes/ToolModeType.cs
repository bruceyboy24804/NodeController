namespace NodeController.Main.Tools.ToolModes {
	using System.Linq;
	public enum ToolModeType : byte
	{
		Select = 0,
		Edit = 1,
		DragEnd = 2,
		DragCorner = 3,
		RotateEnd = 4,
		RotateCorner = 5,
		Align = 6,
		ChangeMain = 7,
	}
	public static class ToolModeTypeHelper
	{
		public static bool IsExactly(this ToolModeType mode, ToolModeType other)
		{
			return mode == other;
		}
		public static bool IsAnyOf(this ToolModeType mode, params ToolModeType[] modes)
		{
			return modes != null && modes.Contains(mode);
		}
		public static bool IsNot(this ToolModeType mode, params ToolModeType[] modes)
		{
			return !mode.IsAnyOf(modes);
		}
	}
}
