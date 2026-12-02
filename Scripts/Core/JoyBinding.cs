using Godot;

// One controller input on one device: a button, or one direction of an axis. Saved as
// "button:3@<device>" or "axis:1+@<device>", where the device is a JoyDevices id.
public readonly record struct JoyBinding(bool IsAxis, int Index, int Direction, string DeviceId)
{
	public static JoyBinding Pad(JoyButton button) => new(false, (int)button, 0, JoyDevices.Any);

	public static JoyBinding Pad(JoyAxis axis, int direction) => new(true, (int)axis, direction, JoyDevices.Any);

	// Sticks print their button numbers from 1, while Godot counts from 0.
	public static JoyBinding StickButton(int printedNumber) => new(false, printedNumber - 1, 0, JoyDevices.AnyStick);

	// Godot reports a stick's hat as the D-pad buttons.
	public static JoyBinding StickHat(JoyButton direction) => new(false, (int)direction, 0, JoyDevices.AnyStick);

	public static JoyBinding StickAxis(int axis, int direction) => new(true, axis, direction, JoyDevices.AnyStick);

	// Null for an empty or unreadable entry.
	public static JoyBinding? Parse(string text)
	{
		if (string.IsNullOrEmpty(text)) return null;

		int colon = text.IndexOf(':');
		int at = text.IndexOf('@');
		if (colon < 0 || at < colon) return null;

		string kind = text.Substring(0, colon);
		string input = text.Substring(colon + 1, at - colon - 1);
		string device = text.Substring(at + 1);

		if (kind == "button" && int.TryParse(input, out int button))
			return new JoyBinding(false, button, 0, device);

		if (kind == "axis" && input.Length > 1)
		{
			char sign = input[input.Length - 1];
			bool hasSign = sign == '+' || sign == '-';
			if (hasSign && int.TryParse(input.Substring(0, input.Length - 1), out int axis))
				return new JoyBinding(true, axis, sign == '+' ? 1 : -1, device);
		}
		return null;
	}

	public override string ToString()
	{
		if (!IsAxis) return $"button:{Index}@{DeviceId}";

		string sign = Direction > 0 ? "+" : "-";
		return $"axis:{Index}{sign}@{DeviceId}";
	}

	// The input map event for this binding on one connected device.
	public InputEvent ToEvent(int device)
	{
		if (IsAxis)
			return new InputEventJoypadMotion { Device = device, Axis = (JoyAxis)Index, AxisValue = Direction };
		return new InputEventJoypadButton { Device = device, ButtonIndex = (JoyButton)Index };
	}
}
