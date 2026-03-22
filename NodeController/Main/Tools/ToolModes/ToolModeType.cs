namespace NodeController.Main.Tools.ToolModes
{
	/// <summary>
	/// All tool mode types in NodeController.
	/// Mirrors the CS1 NodeController tool mode types.
	/// </summary>
	public enum ToolModeType : byte
	{
		Select,
		Edit,
		DragEnd,
		DragCorner,
		RotateEnd,
		RotateCorner,
		Align,
		ChangeMain,
		Slope,
		StraightenEnd,
	}
}
