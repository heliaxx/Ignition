using System.Collections.Generic;
using Godot;

// Godot numbers joypads in the order they connect, which can change between runs. A saved binding
// names its device by GUID instead, plus its place among identical devices, so two sticks of the
// same model stay apart. Identical devices can still swap places if they reconnect in another order.
public static class JoyDevices
{
	// Whichever gamepad is plugged in: the defaults, where it doesn't matter which pad is used.
	public const string Any = "any";

	// Whichever flight stick or throttle is plugged in: any device Godot doesn't know as a gamepad.
	public const string AnyStick = "anystick";

	public static string IdOf(int device)
	{
		string guid = Input.GetJoyGuid(device);
		int sameModelBefore = 0;
		foreach (int other in Input.GetConnectedJoypads())
		{
			if (other < device && Input.GetJoyGuid(other) == guid)
				sameModelBefore++;
		}
		return $"{guid}#{sameModelBefore}";
	}

	// The connected devices an id stands for. Any means gamepads only: a flight stick or throttle
	// numbers its axes the same way, and the gamepad defaults would fire or strafe from them.
	public static List<int> IndicesOf(string id)
	{
		var devices = new List<int>();
		foreach (int device in Input.GetConnectedJoypads())
		{
			bool matches;
			if (id == Any)
				matches = Input.IsJoyKnown(device);
			else if (id == AnyStick)
				matches = !Input.IsJoyKnown(device);
			else
				matches = IdOf(device) == id;

			if (matches)
				devices.Add(device);
		}
		return devices;
	}

	// Null when the device isn't plugged in.
	public static string NameOf(string id)
	{
		if (id == Any || id == AnyStick) return null;

		List<int> devices = IndicesOf(id);
		if (devices.Count == 0) return null;
		return Input.GetJoyName(devices[0]);
	}

	// Godot knows the layout of common gamepads, so their buttons and sticks have names. Anything
	// else, like a flight stick or throttle, only has numbered buttons and axes.
	public static bool IsGamepad(string id)
	{
		if (id == Any) return true;
		if (id == AnyStick) return false;

		List<int> devices = IndicesOf(id);
		return devices.Count > 0 && Input.IsJoyKnown(devices[0]);
	}
}
