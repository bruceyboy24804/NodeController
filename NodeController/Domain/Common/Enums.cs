namespace NodeController.Domain.Common
{
	public enum SideType : byte
	{
		Left,
		Right
	}

	public enum Mode : byte
	{
		Flat,
		Slope,
		FreeForm
	}

	public enum SupportOption : byte
	{
		None,
		Partial,
		Full,
		Individually,
	}

	public static class SupportOptionExtension
	{
		/// <summary>
		/// Returns true if the option is at least the given level.
		/// Mirrors CS1's SupportOption.IsSet().
		/// </summary>
		public static bool IsSet(this SupportOption option, SupportOption required)
		{
			return option >= required;
		}
	}

	public enum NodeStyleType : byte
	{
		Middle,
		Bend,
		Stretch,
		Crossing,
		UTurn,
		Custom,
		End,
	}

	public static class SideTypeExtension
	{
		public static SideType Invert(this SideType side)
		{
			return side == SideType.Left ? SideType.Right : SideType.Left;
		}
	}

	public static class IndexExtensions
	{
		public static int PrevIndex(this int index, int count)
		{
			return (index - 1 + count) % count;
		}

		public static int NextIndex(this int index, int count)
		{
			return (index + 1) % count;
		}
	}
}
