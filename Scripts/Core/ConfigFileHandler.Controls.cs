using Godot;
using System;
using System.Collections.Generic;

public partial class ConfigFileHandler
{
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
		{ "scoreboard",      "F1"      },
		{ "power_fill_systems", "Shift+A" },
		{ "power_fill_engines", "Shift+W" },
		{ "power_fill_weapons", "Shift+D" },
		{ "power_balance",   "Shift+S" },
	};

	public void ResetControlSettings()
	{
		ClearSection("controls");
		ClearSection("keybinding");
		EnsureControlDefaults();
		_config.Save(SettingsFilePath);
	}

	private void EnsureControlDefaults()
	{
		AddMissing("controls", "relative_mouse", DefaultRelativeMouse);
		AddMissing("controls", "aim_sensitivity", DefaultAimSensitivity);
		AddMissing("controls", "aim_power_curve", DefaultAimPowerCurve);
		AddMissing("controls", "aim_deadzone", DefaultAimDeadzone);
		AddMissing("controls", "auto_center_speed", DefaultAutoCenterSpeed);
		AddMissing("controls", "throttle_mode", DefaultThrottleMode);
		AddMissing("controls", "show_aim_widget", DefaultShowAimWidget);
		AddMissing("controls", "show_vector_indicator", DefaultShowVectorIndicator);
		AddMissing("controls", "toggle_partial", DefaultTogglePartial);
		foreach (var kvp in DefaultKeybindings)
			AddMissing("keybinding", kvp.Key, kvp.Value);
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
	public void ApplyKeybindings()
	{
		foreach (var (action, inputEvent) in LoadKeybindings())
		{
			InputMap.ActionEraseEvents(action);
			InputMap.ActionAddEvent(action, inputEvent);
		}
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
