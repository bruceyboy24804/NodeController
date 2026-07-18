using UnityEngine.InputSystem;

namespace NodeController
{
	internal static class HardcodedInput
	{
		
		public static bool IsRotateLeftHeld(Keyboard keyboard)
		{
			return keyboard != null && keyboard.leftArrowKey.isPressed;
		}

		public static bool IsRotateRightHeld(Keyboard keyboard)
		{
			return keyboard != null && keyboard.rightArrowKey.isPressed;
		}

		public static bool IsShiftHeld(Keyboard keyboard)
		{
			return keyboard != null && keyboard.shiftKey.isPressed;
		}

		public static bool IsCtrlHeld(Keyboard keyboard)
		{
			return keyboard != null && keyboard.ctrlKey.isPressed;
		}

		public static bool IsAltHeld(Keyboard keyboard)
		{
			return keyboard != null && keyboard.altKey.isPressed;
		}

		public static bool IsOnlyShiftHeld(Keyboard keyboard)
		{
			return IsShiftHeld(keyboard) && !IsCtrlHeld(keyboard) && !IsAltHeld(keyboard);
		}

		public static bool IsOnlyCtrlHeld(Keyboard keyboard)
		{
			return IsCtrlHeld(keyboard) && !IsShiftHeld(keyboard) && !IsAltHeld(keyboard);
		}

		public static bool IsOnlyAltHeld(Keyboard keyboard)
		{
			return IsAltHeld(keyboard) && !IsShiftHeld(keyboard) && !IsCtrlHeld(keyboard);
		}
		
		public static bool IsShiftAndCtrlHeld(Keyboard keyboard)
		{
			return keyboard != null && keyboard.shiftKey.isPressed && keyboard.ctrlKey.isPressed && !keyboard.altKey.isPressed;
		}
		public static bool IsAnyModifierHeld(Keyboard keyboard)
		{
			return keyboard != null && (keyboard.shiftKey.isPressed || keyboard.ctrlKey.isPressed || keyboard.altKey.isPressed);
		}
	}
}
