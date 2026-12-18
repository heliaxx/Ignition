using Godot;
using System;
using System.Collections.Generic;

public partial class ConfigFileHandler
{
	public const string KeyboardProfile = "keyboard";
	public const string GamepadProfile = "gamepad";
	public const string HotasProfile = "hotas";
	public const string HosasProfile = "hosas";

	// Each controller profile keeps its own bindings, so switching between a gamepad and a
	// flight stick needs no rebinding.
	private static readonly string[] ControllerProfiles = { GamepadProfile, HotasProfile, HosasProfile };

	// The controller profile aims with these; the keyboard profile aims with the mouse.
	public static readonly string[] StickAimActions = { "pitch_up", "pitch_down", "yaw_left", "yaw_right" };

	// One saved throttle axis drives two actions, its forward and its back travel, so the ship
	// can read the lever's whole range.
	public const string ThrottleAxisBinding = "throttle_axis";
	public const string ThrottleForwardAction = "throttle_forward_travel";
	public const string ThrottleBackAction = "throttle_back_travel";

	private const bool  DefaultRelativeMouse   = true;
	// About 6 mm of hand travel to full deflection with a 1200 DPI mouse.
	private const float DefaultAimSensitivity  = 0.5f;
	private const float DefaultAimPowerCurve   = 2.0f;
	private const float DefaultAimDeadzone     = 0.05f;
	private const float DefaultAutoCenterSpeed = 8.0f;
	private const bool  DefaultThrottleMode    = false;
	private const bool  DefaultTogglePartial = false;
	private const bool  DefaultShowAimWidget  = true;
	private const bool  DefaultShowVectorIndicator = false;
	// Eliminating small stick drift
	private const float DefaultStickDeadzone = 0.15f;

	private static readonly Dictionary<string, string> DefaultKeybindings = new()
	{
		{ "thrust_forward",  "W"       },
		{ "thrust_backward", "S"       },
		{ "roll_left",       "Q"       },
		{ "roll_right",      "E"       },
		{ "strafe_up",       "space"   },
		{ "strafe_down",     "alt"     },
		{ "strafe_left",     "A"       },
		{ "strafe_right",    "D"       },
		{ "boost",           "tab"     },
		{ "stop",            "Ctrl"    },
		{ "relative_mouse",  "X"       },
		{ "flight_assist",   "Z"       },
		{ "camera_switch",   "C"       },
		{ "primary_fire",    "mouse_1" },
		{ "secondary_fire",  "mouse_2" },
		{ "light",           "L"       },
		{ "target_cycle",    "T"       },
		{ "target_cycle_all", "F"      },
		{ "free_look",       "mouse_3" },
		{ "power_fill_systems", "Shift+A" },
		{ "power_fill_engines", "Shift+W" },
		{ "power_fill_weapons", "Shift+D" },
		{ "power_balance",   "Shift+S" },
		{ "chat_all",        "F1"      },
		{ "chat_team",       "F2"      },
		{ "scoreboard",      "F4"      },
	};

	// Chat is typed on a keyboard whatever flies the ship, so its keys stay bound in every profile.
	private static readonly string[] ChatActions = { "chat_all", "chat_team" };

	private static readonly Dictionary<string, JoyBinding?> DefaultGamepadBindings = new()
	{
		{ "pitch_up",           JoyBinding.Pad(JoyAxis.LeftY, -1) },
		{ "pitch_down",         JoyBinding.Pad(JoyAxis.LeftY, 1) },
		{ "yaw_left",           JoyBinding.Pad(JoyAxis.LeftX, -1) },
		{ "yaw_right",          JoyBinding.Pad(JoyAxis.LeftX, 1) },
		{ "roll_left",          JoyBinding.Pad(JoyAxis.RightX, -1) },
		{ "roll_right",         JoyBinding.Pad(JoyAxis.RightX, 1) },
		{ "strafe_up",          JoyBinding.Pad(JoyAxis.RightY, -1) },
		{ "strafe_down",        JoyBinding.Pad(JoyAxis.RightY, 1) },
		{ "strafe_left",        null },
		{ "strafe_right",       null },
		{ "thrust_forward",     JoyBinding.Pad(JoyButton.RightShoulder) },
		{ "thrust_backward",    JoyBinding.Pad(JoyButton.LeftShoulder) },
		{ "primary_fire",       JoyBinding.Pad(JoyAxis.TriggerRight, 1) },
		{ "secondary_fire",     JoyBinding.Pad(JoyAxis.TriggerLeft, 1) },
		{ "boost",              JoyBinding.Pad(JoyButton.B) },
		{ "stop",               JoyBinding.Pad(JoyButton.A) },
		{ "flight_assist",      JoyBinding.Pad(JoyButton.X) },
		{ "target_cycle",       JoyBinding.Pad(JoyButton.Y) },
		{ "target_cycle_all",   null },
		{ "light",              null },
		{ "camera_switch",      JoyBinding.Pad(JoyButton.RightStick) },
		{ "scoreboard",         JoyBinding.Pad(JoyButton.Back) },
		{ "power_fill_systems", JoyBinding.Pad(JoyButton.DpadLeft) },
		{ "power_fill_engines", JoyBinding.Pad(JoyButton.DpadUp) },
		{ "power_fill_weapons", JoyBinding.Pad(JoyButton.DpadRight) },
		{ "power_balance",      JoyBinding.Pad(JoyButton.DpadDown) },
		{ ThrottleAxisBinding,  null },
	};

	// Based on a Thrustmaster T.Flight HOTAS X, with the buttons as printed on it. Most sticks
	// number at least roll, pitch and the trigger the same way. A throttle on its own cable has its
	// own axis 0 and 1, so that kind of HOTAS might need rebinding.
	private static readonly Dictionary<string, JoyBinding?> DefaultHotasBindings = new()
	{
		{ "roll_left",          JoyBinding.StickAxis(0, -1) },
		{ "roll_right",         JoyBinding.StickAxis(0, 1) },
		{ "pitch_up",           JoyBinding.StickAxis(1, 1) },
		{ "pitch_down",         JoyBinding.StickAxis(1, -1) },
		{ "yaw_left",           JoyBinding.StickAxis(3, -1) },
		{ "yaw_right",          JoyBinding.StickAxis(3, 1) },
		{ ThrottleAxisBinding,  JoyBinding.StickAxis(2, -1) },
		{ "thrust_forward",     null },
		{ "thrust_backward",    null },
		{ "strafe_up",          JoyBinding.StickHat(JoyButton.DpadUp) },
		{ "strafe_down",        JoyBinding.StickHat(JoyButton.DpadDown) },
		{ "strafe_left",        JoyBinding.StickHat(JoyButton.DpadLeft) },
		{ "strafe_right",       JoyBinding.StickHat(JoyButton.DpadRight) },
		{ "flight_assist",      JoyBinding.StickAxis(4, 1) },
		{ "stop",               JoyBinding.StickAxis(4, -1) },
		{ "primary_fire",       JoyBinding.StickButton(1) },
		{ "secondary_fire",     JoyBinding.StickButton(2) },
		{ "target_cycle",       JoyBinding.StickButton(3) },
		{ "boost",              JoyBinding.StickButton(4) },
		{ "power_fill_systems", JoyBinding.StickButton(5) },
		{ "power_fill_engines", JoyBinding.StickButton(6) },
		{ "power_fill_weapons", JoyBinding.StickButton(7) },
		{ "power_balance",      JoyBinding.StickButton(8) },
		{ "target_cycle_all",   JoyBinding.StickButton(9) },
		{ "scoreboard",         JoyBinding.StickButton(10) },
		{ "camera_switch",      JoyBinding.StickButton(11) },
		{ "light",              null },
	};

	// Start pauses with a gamepad; the pause menu itself is then used with the mouse. Only on gamepads:
	// a stick's buttons share the same numbers, and its button 7 would pause the game.
	private static InputEventJoypadButton PauseButton(int device) => new() { Device = device, ButtonIndex = JoyButton.Start };

	public string InputProfile => _config.GetValue("controls", "input_profile", KeyboardProfile).AsString();

	// An unknown profile, such as one from a newer build, falls back to the keyboard.
	public bool IsControllerProfile => Array.IndexOf(ControllerProfiles, InputProfile) >= 0;

	private string BindingSection => InputProfile + "_binding";

	// Bound and plugged in, so the throttle lever follows it.
	public bool HasThrottleAxis =>
		InputMap.HasAction(ThrottleForwardAction) && InputMap.ActionGetEvents(ThrottleForwardAction).Count > 0;

	public void ResetControlSettings()
	{
		// The reset is for the bindings and settings, not the choice of device.
		string profile = _config.GetValue("controls", "input_profile", KeyboardProfile).AsString();
		ClearSection("controls");
		ClearSection("keybinding");
		foreach (string controllerProfile in ControllerProfiles)
			ClearSection(controllerProfile + "_binding");
		EnsureControlDefaults();
		_config.SetValue("controls", "input_profile", profile);
		_config.Save(SettingsFilePath);
	}

	private void EnsureControlDefaults()
	{
		AddMissing("controls", "input_profile", KeyboardProfile);
		AddMissing("controls", "relative_mouse", DefaultRelativeMouse);
		AddMissing("controls", "aim_sensitivity", DefaultAimSensitivity);
		AddMissing("controls", "aim_power_curve", DefaultAimPowerCurve);
		AddMissing("controls", "aim_deadzone", DefaultAimDeadzone);
		AddMissing("controls", "auto_center_speed", DefaultAutoCenterSpeed);
		AddMissing("controls", "throttle_mode", DefaultThrottleMode);
		AddMissing("controls", "show_aim_widget", DefaultShowAimWidget);
		AddMissing("controls", "show_vector_indicator", DefaultShowVectorIndicator);
		AddMissing("controls", "toggle_partial", DefaultTogglePartial);
		AddMissing("controls", "stick_deadzone", DefaultStickDeadzone);
		foreach (var kvp in DefaultKeybindings)
			AddMissing("keybinding", kvp.Key, kvp.Value);
		foreach (var kvp in DefaultGamepadBindings)
			AddMissing(GamepadProfile + "_binding", kvp.Key, kvp.Value?.ToString() ?? "");
		foreach (var kvp in DefaultHotasBindings)
			AddMissing(HotasProfile + "_binding", kvp.Key, kvp.Value?.ToString() ?? "");
		// Two identical sticks can't be told apart until each is bound in the Controls menu.
		foreach (string action in DefaultGamepadBindings.Keys)
			AddMissing(HosasProfile + "_binding", action, "");
	}

	public void SaveControlSettings(string key, Variant value)
	{
		SaveKey("controls", key, value);
	}

	public Dictionary<string, Variant> LoadControlSettings()
	{
		return LoadSection("controls");
	}

	// The saved settings, not the project's input map, decide what each action is bound to.
	// Only the chosen profile is bound; the other profiles' bindings stay saved but unused.
	public void ApplyKeybindings()
	{
		AddCodeOnlyActions();
		ClearFlightBindings();

		if (IsControllerProfile)
			ApplyControllerBindings();
		else
			ApplyKeyboardBindings();
	}

	// Actions the project's input map doesn't define.
	private static void AddCodeOnlyActions()
	{
		var actions = new List<string>(StickAimActions) { ThrottleForwardAction, ThrottleBackAction };
		actions.AddRange(ChatActions);
		foreach (string action in actions)
		{
			if (!InputMap.HasAction(action))
				InputMap.AddAction(action);
		}
	}

	private static void ClearFlightBindings()
	{
		foreach (string action in DefaultKeybindings.Keys)
			InputMap.ActionEraseEvents(action);
		foreach (string action in StickAimActions)
			InputMap.ActionEraseEvents(action);
		InputMap.ActionEraseEvents(ThrottleForwardAction);
		InputMap.ActionEraseEvents(ThrottleBackAction);
		foreach (InputEvent inputEvent in InputMap.ActionGetEvents("menu"))
		{
			if (inputEvent is InputEventJoypadButton)
				InputMap.ActionEraseEvent("menu", inputEvent);
		}
	}

	private void ApplyKeyboardBindings()
	{
		foreach (var (action, inputEvent) in LoadKeybindings())
			InputMap.ActionAddEvent(action, inputEvent);
	}

	private void ApplyControllerBindings()
	{
		float deadzone = _config.GetValue("controls", "stick_deadzone", DefaultStickDeadzone).AsSingle();

		foreach (string action in _config.GetSectionKeys(BindingSection))
		{
			if (action == ThrottleAxisBinding) continue;
			if (!InputMap.HasAction(action)) continue;

			JoyBinding? binding = LoadControllerBinding(action);
			if (binding == null) continue;

			foreach (int device in JoyDevices.IndicesOf(binding.Value.DeviceId))
				InputMap.ActionAddEvent(action, binding.Value.ToEvent(device));
			InputMap.ActionSetDeadzone(action, deadzone);
		}

		ApplyThrottleAxis();
		foreach (int device in JoyDevices.IndicesOf(JoyDevices.Any))
			InputMap.ActionAddEvent("menu", PauseButton(device));

		Dictionary<string, InputEvent> keys = LoadKeybindings();
		foreach (string action in ChatActions)
		{
			if (keys.TryGetValue(action, out InputEvent key))
				InputMap.ActionAddEvent(action, key);
		}
	}

	private void ApplyThrottleAxis()
	{
		JoyBinding? binding = LoadControllerBinding(ThrottleAxisBinding);
		if (binding == null || !binding.Value.IsAxis) return;

		List<int> devices = JoyDevices.IndicesOf(binding.Value.DeviceId);
		if (devices.Count == 0) return;
		int device = devices[0];

		JoyBinding forward = binding.Value;
		var back = new JoyBinding(true, forward.Index, -forward.Direction, forward.DeviceId);
		InputMap.ActionAddEvent(ThrottleForwardAction, forward.ToEvent(device));
		InputMap.ActionAddEvent(ThrottleBackAction, back.ToEvent(device));

		// A lever reports nothing until it moves, so it starts from where the device says it is.
		float travel = Input.GetJoyAxis(device, (JoyAxis)forward.Index) * forward.Direction;
		if (travel > 0.0f) Input.ActionPress(ThrottleForwardAction, travel);
		if (travel < 0.0f) Input.ActionPress(ThrottleBackAction, -travel);
	}

	public JoyBinding? LoadControllerBinding(string action)
	{
		return JoyBinding.Parse(_config.GetValue(BindingSection, action, "").AsString());
	}

	// In the current profile. Null clears the binding.
	public void SaveControllerBinding(string action, JoyBinding? binding)
	{
		SaveKey(BindingSection, action, binding?.ToString() ?? "");
	}

	// Device numbers change with each connection, so the bindings are applied to all devices with the same ID.
	private void OnJoyConnectionChanged(long device, bool connected)
	{
		if (!IsControllerProfile) return;

		ApplyKeybindings();
		EventBus.EmitSettingsChanged();
	}

	public void SaveKeybindings(StringName action, InputEvent inputEvent)
	{
		string eventStr = "";

		if (inputEvent is InputEventKey keyEvent)
			eventStr = OS.GetKeycodeString(keyEvent.GetPhysicalKeycodeWithModifiers());
		else if (inputEvent is InputEventMouseButton mouseEvent)
			eventStr = $"mouse_{(int)mouseEvent.ButtonIndex}";

		SaveKey("keybinding", action, eventStr);
	}

	public Dictionary<string, InputEvent> LoadKeybindings()
	{
		Dictionary<string, InputEvent> keybindings = new();

		if (!_config.HasSection("keybinding"))
			return keybindings;

		var keys = _config.GetSectionKeys("keybinding");

		foreach (string key in keys)
		{
			string eventStr = _config.GetValue("keybinding", key).AsString();
			InputEvent inputEvent;

			if (eventStr.Contains("mouse_"))
			{
				// Saved as the button's number, but a name ("mouse_Middle") parses too.
				if (!Enum.TryParse(eventStr.Split('_')[1], out MouseButton button))
				{
					GD.PushWarning($"Ignoring unreadable keybinding {key}={eventStr}");
					continue;
				}
				inputEvent = new InputEventMouseButton { ButtonIndex = button };
			}
			else
			{
				inputEvent = KeyFromString(eventStr);
			}

			keybindings[key] = inputEvent;
		}

		return keybindings;
	}

	// Modifiers are stored in the keycode, so a single string is enough to save and restore a binding.
	private static InputEventKey KeyFromString(string text)
	{
		long code = (long)OS.FindKeycodeFromString(text);
		return new InputEventKey
		{
			PhysicalKeycode = (Key)(code & (long)KeyModifierMask.CodeMask),
			ShiftPressed = (code & (long)KeyModifierMask.MaskShift) != 0,
			CtrlPressed = (code & (long)KeyModifierMask.MaskCtrl) != 0,
			AltPressed = (code & (long)KeyModifierMask.MaskAlt) != 0,
			MetaPressed = (code & (long)KeyModifierMask.MaskMeta) != 0,
		};
	}
}
