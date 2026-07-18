namespace NodeController.Extensions {
	using Colossal.Logging;

	internal class PrefixedLogger
	{
		private readonly ILog _mLog;

		public string Prefix { get; set; }

		public PrefixedLogger(string prefix)
		{
			Prefix = prefix;
			_mLog = Mod.LOG;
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
					_mLog.Error(formattedMessage);
					break;
				case "WARN":
					_mLog.Warn(formattedMessage);
					break;
				case "DEBUG":
					_mLog.Debug(formattedMessage);
					break;
				case "INFO":
				default:
					_mLog.Info(formattedMessage);
					break;
			}
		}
	}
}
