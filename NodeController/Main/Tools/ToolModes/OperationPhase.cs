namespace NodeController.Main.Tools.ToolModes
{
	/// <summary>
	/// Operation phase for tool modes (NT_BaseToolSystem pattern).
	/// Controls the preview entity lifecycle in HandleTempEntities.
	/// </summary>
	public enum OperationPhase : byte
	{
		/// <summary>No operation — no preview entities needed.</summary>
		Idle,

		/// <summary>User is configuring parameters (not yet ready to preview).</summary>
		Configuring,

		/// <summary>Ready to preview — emit ghost entities each frame.</summary>
		Ready,

		/// <summary>Applying changes — clear preview, write to ECS.</summary>
		Applying,
	}

	/// <summary>
	/// Determines how HandleTempEntities processes the current phase
	/// (NT_BaseToolSystem pattern).
	/// </summary>
	public enum ToolOutputMode : byte
	{
		/// <summary>Create CreationDefinition + NetCourse ghost entities.</summary>
		Preview,

		/// <summary>Write directly to Curve components (final apply).</summary>
		Apply,
	}
}
