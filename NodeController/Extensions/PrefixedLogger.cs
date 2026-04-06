namespace NodeController.Extensions {
	using Colossal.Logging;

	/// <summary>
	/// Structured logging wrapper that prefixes all messages with a system/class name.
	/// Pattern from NetworkTools — avoids raw string concatenation at call sites
	/// and provides consistent log formatting across all systems.
	/// </summary>
	internal class PrefixedLogger
	{
		private readonly ILog m_Log;

		public string Prefix { get; set; }

		public PrefixedLogger(string prefix)
		{
			Prefix = prefix;
			m_Log = Mod.log;
		}

		public void Info(string message) => Log("INFO", message);
		public void Warn(string message) => Log("WARN", message);
		public void Error(string message) => Log("ERROR", message);
		public void Debug(string message) => Log("DEBUG", message);

		private void Log(string level, string message)
		{
			var formattedMessage = $"[{Prefix}] {message}";

			switch (level)
			{
				case "ERROR":
					m_Log.Error(formattedMessage);
					break;
				case "WARN":
					m_Log.Warn(formattedMessage);
					break;
				case "DEBUG":
					m_Log.Debug(formattedMessage);
					break;
				case "INFO":
				default:
					m_Log.Info(formattedMessage);
					break;
			}
		}
	}
}
