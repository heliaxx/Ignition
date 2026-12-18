using Godot;
using System;
using System.Collections.Generic;

public partial class Controls : Control
{
	[Export]
	public PackedScene InputButtonScene;

	private VBoxContainer _actionList;
	private ScrollContainer _keybindScroll;
	private int _keybindRowPitch;
	// Whole rows only so they are not cut off
	private const int KeybindRowsShown = 8;
	private bool _isRemapping = false;
	private string _actionToRemap = null;
	private Button _remappingButton = null;
	private AudioStreamPlayer _menuClick;
	private OptionButton _inputProfileDropdown;
	// In dropdown order, with the title of the bindings section for each.
	private static readonly (string Profile, string Item, string Title)[] Profiles =
	{
		(ConfigFileHandler.KeyboardProfile, "KEYBOARD & MOUSE", "KEYBOARD SETTINGS"),
		(ConfigFileHandler.GamepadProfile, "GAMEPAD", "GAMEPAD SETTINGS"),
		(ConfigFileHandler.HotasProfile, "HOTAS", "HOTAS SETTINGS"),
		(ConfigFileHandler.HosasProfile, "HOSAS", "HOSAS SETTINGS"),
	};
	private int _profileIndex;
	private bool _controllerProfile;
	private Label _bindingsTitle;
	private Label _aimTitle;
	private Control _aimSensitivityRow;
	private Control _aimDeadzoneRow;
	private Control _autoCenterSpeedRow;
	private Control _stickDeadzoneRow;
	private HSlider _aimSensitivitySlider;
	private HSlider _aimDeadzoneSlider;
	private HSlider _aimPowerCurveSlider;
	private HSlider _autoCenterSpeedSlider;
	private HSlider _stickDeadzoneSlider;
	private Label _aimSensitivityValue;
	private Label _aimDeadzoneValue;
	private Label _aimPowerCurveValue;
	private Label _autoCenterSpeedValue;
	private Label _stickDeadzoneValue;
	private CheckBox _aimWidgetCheck;
	private CheckBox _vectorIndicatorCheck;
	private OptionButton _flightAssistToggleDropdown;
	private const int FlightAssistToggleOff = 0;
	private const int FlightAssistTogglePartial = 1;
	private OptionButton _flightAssistModeDropdown;
	private const int FlightAssistModeThrust = 0;
	private const int FlightAssistModeThrottle = 1;
	private const int KeybindRowBaseLeftMargin = 0;
	private const int KeybindRowHoverLeftMargin = 20;
	private static readonly Color KeybindRowNormalTextColor = HudColors.Gold;
	private static readonly Color KeybindRowHoverTextColor = new Color(0f, 0f, 0f, 1f);

	// How far an axis has to move from where it rested before it is bound, so a jittery stick or a
	// throttle left half open does not block the binding.
	private const float AxisBindTravel = 0.5f;
	private const int DeviceNameLength = 18;
	private readonly Dictionary<(int Device, int Axis), float> _axisRest = new();

	private Dictionary<string, string> _inputActions = new()
	{
		{ "thrust_forward", "Thrust forward" },
		{ "thrust_backward", "Thrust backward" },
		{ "roll_right", "Roll right" },
		{ "roll_left", "Roll left" },
		{ "strafe_right", "Strafe right" },
		{ "strafe_left", "Strafe left" },
		{ "strafe_up", "Strafe up" },
		{ "strafe_down", "Strafe down" },
		{ "boost", "Boost" },
		{ "stop", "Precise stop" },
		{ "flight_assist", "Flight assist toggle" },
		{ "relative_mouse", "Relative mouse on/off" },
		{ "target_cycle", "Select target ahead" },
		{ "target_cycle_all", "Cycle targets" },
		{ "power_fill_systems", "Systems power" },
		{ "power_fill_engines", "Engines power" },
		{ "power_fill_weapons", "Weapons power" },
		{ "power_balance", "Power reset" },
		{ "light", "Light" },
		{ "camera_switch", "Switch camera" },
		{ "free_look", "Look around" },
		{ "chat_all", "Chat (all)" },
		{ "chat_team", "Chat (team)" },
		{ "scoreboard", "Scoreboard" }
	};

	// The mouse aims and fires on a keyboard, so a controller has those rows too. It has no
	// relative mouse or mouse look.
	private Dictionary<string, string> _controllerActions = new()
	{
		{ "pitch_up", "Pitch up" },
		{ "pitch_down", "Pitch down" },
		{ "yaw_left", "Yaw left" },
		{ "yaw_right", "Yaw right" },
		{ "roll_left", "Roll left" },
		{ "roll_right", "Roll right" },
		{ ConfigFileHandler.ThrottleAxisBinding, "Throttle axis" },
		{ "thrust_forward", "Thrust forward" },
		{ "thrust_backward", "Thrust backward" },
		{ "strafe_right", "Strafe right" },
		{ "strafe_left", "Strafe left" },
		{ "strafe_up", "Strafe up" },
		{ "strafe_down", "Strafe down" },
		{ "primary_fire", "Primary fire" },
		{ "secondary_fire", "Secondary fire" },
		{ "boost", "Boost" },
		{ "stop", "Precise stop" },
		{ "flight_assist", "Flight assist toggle" },
		{ "target_cycle", "Select target ahead" },
		{ "target_cycle_all", "Cycle targets" },
		{ "power_fill_systems", "Systems power" },
		{ "power_fill_engines", "Engines power" },
		{ "power_fill_weapons", "Weapons power" },
		{ "power_balance", "Power reset" },
		{ "light", "Light" },
		{ "camera_switch", "Switch camera" },
		{ "scoreboard", "Scoreboard" }
	};

	public override void _Ready()
	{
		InputButtonScene ??= GD.Load<PackedScene>("res://Scenes/UI/Options/InputButton.tscn");
		_actionList = GetNode<VBoxContainer>("%ActionList");
		_keybindScroll = GetNode<ScrollContainer>("%KeybindScroll");
		_inputProfileDropdown = GetNode<OptionButton>("%InputProfileDropdown");
		foreach (var profile in Profiles)
			_inputProfileDropdown.AddItem(profile.Item);
		_bindingsTitle = GetNode<Label>("%KeyboardSettingsTitle");
		_aimTitle = GetNode<Label>("%MouseSettingsTitle");
		_aimSensitivityRow = GetNode<Control>("%AimSensitivityRow");
		_aimDeadzoneRow = GetNode<Control>("%AimDeadzoneRow");
		_autoCenterSpeedRow = GetNode<Control>("%AutoCenterSpeedRow");
		_stickDeadzoneRow = GetNode<Control>("%StickDeadzoneRow");
		_aimSensitivitySlider = GetNode<HSlider>("%AimSensitivitySlider");
		_aimDeadzoneSlider = GetNode<HSlider>("%AimDeadzoneSlider");
		_aimPowerCurveSlider = GetNode<HSlider>("%AimPowerCurveSlider");
		_autoCenterSpeedSlider = GetNode<HSlider>("%AutoCenterSpeedSlider");
		_stickDeadzoneSlider = GetNode<HSlider>("%StickDeadzoneSlider");
		_aimSensitivityValue = GetNode<Label>("%AimSensitivityValue");
		_aimDeadzoneValue = GetNode<Label>("%AimDeadzoneValue");
		_aimPowerCurveValue = GetNode<Label>("%AimPowerCurveValue");
		_autoCenterSpeedValue = GetNode<Label>("%AutoCenterSpeedValue");
		_stickDeadzoneValue = GetNode<Label>("%StickDeadzoneValue");
		_aimWidgetCheck = GetNode<CheckBox>("%AimWidgetCheck");
		_vectorIndicatorCheck = GetNode<CheckBox>("%VectorIndicatorCheck");
		_flightAssistToggleDropdown = GetNode<OptionButton>("%FlightAssistToggleDropdown");
		_flightAssistToggleDropdown.AddItem("FULL / OFF", FlightAssistToggleOff);
		_flightAssistToggleDropdown.AddItem("FULL / PARTIAL", FlightAssistTogglePartial);
		_flightAssistModeDropdown = GetNode<OptionButton>("%FlightAssistModeDropdown");
		_flightAssistModeDropdown.AddItem("THRUST", FlightAssistModeThrust);
		_flightAssistModeDropdown.AddItem("THROTTLE", FlightAssistModeThrottle);

		LoadMouseSettings();
		BindMouseSettingsSignals();
		_menuClick = MenuUtils.AttachButtonSounds(this);
		ShowProfile();
		CreateActionList();
		FitKeybindScroll();
	}

	// The list is exactly KeybindRowsShown rows tall and scrolls a whole row at a time
	private void FitKeybindScroll()
	{
		int separation = _actionList.GetThemeConstant("separation");
		_keybindRowPitch = Mathf.RoundToInt(_actionList.GetChild<Control>(0).GetCombinedMinimumSize().Y) + separation;
		_keybindScroll.CustomMinimumSize = new Vector2(0, KeybindRowsShown * _keybindRowPitch - separation);
		_keybindScroll.GetVScrollBar().Step = _keybindRowPitch;
		_keybindScroll.GuiInput += OnKeybindScrollInput;
	}

	private void OnKeybindScrollInput(InputEvent @event)
	{
		if (@event is not InputEventMouseButton button || !button.Pressed) return;

		int rows = button.ButtonIndex switch { MouseButton.WheelUp => -1, MouseButton.WheelDown => 1, _ => 0 };
		if (rows == 0) return;

		_keybindScroll.ScrollVertical += rows * _keybindRowPitch;
		_keybindScroll.AcceptEvent();
	}

	private void LoadMouseSettings()
	{
		// Every key is there: ConfigFileHandler fills in missing ones at startup.
		var settings = ConfigFileHandler.Instance.LoadControlSettings();

		_controllerProfile = ConfigFileHandler.Instance.IsControllerProfile;
		_profileIndex = ProfileIndex(settings["input_profile"].AsString());
		_inputProfileDropdown.Select(_profileIndex);
		_aimSensitivitySlider.Value = settings["aim_sensitivity"].AsSingle();
		_aimDeadzoneSlider.Value = settings["aim_deadzone"].AsSingle();
		_aimPowerCurveSlider.Value = settings["aim_power_curve"].AsSingle();
		_autoCenterSpeedSlider.Value = settings["auto_center_speed"].AsSingle();
		_stickDeadzoneSlider.Value = settings["stick_deadzone"].AsSingle();
		_aimWidgetCheck.ButtonPressed = settings["show_aim_widget"].AsBool();
		_vectorIndicatorCheck.ButtonPressed = settings["show_vector_indicator"].AsBool();
		bool partial = settings["toggle_partial"].AsBool();
		_flightAssistToggleDropdown.Select(partial ? FlightAssistTogglePartial : FlightAssistToggleOff);
		bool throttleMode = settings["throttle_mode"].AsBool();
		_flightAssistModeDropdown.Select(throttleMode ? FlightAssistModeThrottle : FlightAssistModeThrust);

		UpdateMouseSettingsUi();
	}

	// An unknown profile shows as the keyboard, as ConfigFileHandler treats it.
	private static int ProfileIndex(string profile)
	{
		for (int i = 0; i < Profiles.Length; i++)
		{
			if (Profiles[i].Profile == profile)
				return i;
		}
		return 0;
	}

	private void BindMouseSettingsSignals()
	{
		_inputProfileDropdown.ItemSelected += OnInputProfileSelected;
		_aimSensitivitySlider.ValueChanged += OnAimSensitivityChanged;
		_aimDeadzoneSlider.ValueChanged += OnAimDeadzoneChanged;
		_aimPowerCurveSlider.ValueChanged += OnAimPowerCurveChanged;
		_autoCenterSpeedSlider.ValueChanged += OnAutoCenterSpeedChanged;
		_stickDeadzoneSlider.ValueChanged += OnStickDeadzoneChanged;
		_aimWidgetCheck.Toggled += OnAimWidgetToggled;
		_vectorIndicatorCheck.Toggled += OnVectorIndicatorToggled;
		_flightAssistToggleDropdown.ItemSelected += OnFlightAssistToggleSelected;
		_flightAssistModeDropdown.ItemSelected += OnFlightAssistModeSelected;
	}

	private void OnInputProfileSelected(long index)
	{
		CancelRemap();
		_profileIndex = (int)index;
		ConfigFileHandler.Instance.SaveControlSettings("input_profile", Profiles[_profileIndex].Profile);
		_controllerProfile = ConfigFileHandler.Instance.IsControllerProfile;
		ConfigFileHandler.Instance.ApplyKeybindings();
		ShowProfile();
		CreateActionList();
	}

	// The mouse-only settings make no sense for a stick, and the other way round.
	private void ShowProfile()
	{
		_bindingsTitle.Text = Profiles[_profileIndex].Title;
		_aimTitle.Text = _controllerProfile ? "AIM SETTINGS" : "MOUSE SETTINGS";
		_aimSensitivityRow.Visible = !_controllerProfile;
		_aimDeadzoneRow.Visible = !_controllerProfile;
		_autoCenterSpeedRow.Visible = !_controllerProfile;
		_stickDeadzoneRow.Visible = _controllerProfile;
	}

	private void OnAimWidgetToggled(bool shown)
	{
		ConfigFileHandler.Instance.SaveControlSettings("show_aim_widget", shown);
	}

	private void OnVectorIndicatorToggled(bool shown)
	{
		ConfigFileHandler.Instance.SaveControlSettings("show_vector_indicator", shown);
	}

	private void OnFlightAssistToggleSelected(long index)
	{
		bool partial = _flightAssistToggleDropdown.GetItemId((int)index) == FlightAssistTogglePartial;
		ConfigFileHandler.Instance.SaveControlSettings("toggle_partial", partial);
	}

	private void OnFlightAssistModeSelected(long index)
	{
		bool throttleMode = _flightAssistModeDropdown.GetItemId((int)index) == FlightAssistModeThrottle;
		ConfigFileHandler.Instance.SaveControlSettings("throttle_mode", throttleMode);
	}

	private void OnAimSensitivityChanged(double value)
	{
		ConfigFileHandler.Instance.SaveControlSettings("aim_sensitivity", (float)value);
		UpdateMouseSettingsUi();
	}

	private void OnAimDeadzoneChanged(double value)
	{
		ConfigFileHandler.Instance.SaveControlSettings("aim_deadzone", (float)value);
		UpdateMouseSettingsUi();
	}

	private void OnAimPowerCurveChanged(double value)
	{
		ConfigFileHandler.Instance.SaveControlSettings("aim_power_curve", (float)value);
		UpdateMouseSettingsUi();
	}

	private void OnAutoCenterSpeedChanged(double value)
	{
		ConfigFileHandler.Instance.SaveControlSettings("auto_center_speed", (float)value);
		UpdateMouseSettingsUi();
	}

	// The input map holds the deadzone, so the bindings are applied again for it to take effect.
	private void OnStickDeadzoneChanged(double value)
	{
		ConfigFileHandler.Instance.SaveControlSettings("stick_deadzone", (float)value);
		if (_controllerProfile)
			ConfigFileHandler.Instance.ApplyKeybindings();
		UpdateMouseSettingsUi();
	}

	private void UpdateMouseSettingsUi()
	{
		_aimSensitivityValue.Text = _aimSensitivitySlider.Value.ToString("0.00");
		_aimDeadzoneValue.Text = _aimDeadzoneSlider.Value.ToString("0.000");
		_aimPowerCurveValue.Text = _aimPowerCurveSlider.Value.ToString("0.0");
		_autoCenterSpeedValue.Text = _autoCenterSpeedSlider.Value.ToString("0.0");
		_stickDeadzoneValue.Text = _stickDeadzoneSlider.Value.ToString("0.00");
	}

	private void CreateActionList()
	{
		foreach (var child in _actionList.GetChildren())
			child.QueueFree();

		var actions = _controllerProfile ? _controllerActions : _inputActions;
		foreach (var kvp in actions)
		{
			string action = kvp.Key;
			string label = kvp.Value;

			var button = InputButtonScene.Instantiate<Button>();
			var actionLabel = button.FindChild("LabelAction") as Label;
			var inputLabel = button.FindChild("LabelInput") as Label;

			actionLabel.Text = label;
			inputLabel.Text = BindingLabel(action);

			_actionList.AddChild(button);
			ApplyKeybindRowHoverBehavior(button);
			MenuUtils.WireControls(button, _menuClick);
			button.Pressed += () => _on_input_button_pressed(button, action);
		}
	}

	private string BindingLabel(string action)
	{
		if (_controllerProfile)
			return ControllerLabel(ConfigFileHandler.Instance.LoadControllerBinding(action));

		var events = InputMap.ActionGetEvents(action);
		return events.Count > 0 ? InputLabel(events[0]) : "";
	}

	private void ApplyKeybindRowHoverBehavior(Button button)
	{
		var marginContainer = button.FindChild("MarginContainer") as MarginContainer;
		var actionLabel = button.FindChild("LabelAction") as Label;
		var inputLabel = button.FindChild("LabelInput") as Label;
		if (marginContainer == null)
			return;

		marginContainer.AddThemeConstantOverride("margin_left", KeybindRowBaseLeftMargin);
		SetKeybindRowTextColor(actionLabel, inputLabel, KeybindRowNormalTextColor);

		button.MouseEntered += () =>
		{
			marginContainer.AddThemeConstantOverride("margin_left", KeybindRowHoverLeftMargin);
			SetKeybindRowTextColor(actionLabel, inputLabel, KeybindRowHoverTextColor);
		};

		button.MouseExited += () =>
		{
			marginContainer.AddThemeConstantOverride("margin_left", KeybindRowBaseLeftMargin);
			SetKeybindRowTextColor(actionLabel, inputLabel, KeybindRowNormalTextColor);
		};
	}

	private void SetKeybindRowTextColor(Label actionLabel, Label inputLabel, Color color)
	{
		actionLabel?.AddThemeColorOverride("font_color", color);
		inputLabel?.AddThemeColorOverride("font_color", color);
	}

	private void _on_input_button_pressed(Button button, string action)
	{
		if (_isRemapping) return;

		_isRemapping = true;
		_actionToRemap = action;
		_remappingButton = button;

		if (_controllerProfile)
			RememberAxisRest();

		string prompt = _controllerProfile ? "Press or move... (Del clears)" : "Press key to bind...";
		SetInputLabel(button, prompt);
	}

	public override void _Input(InputEvent @event)
	{
		if (!_isRemapping) return;

		if (_controllerProfile)
		{
			RemapController(@event);
			return;
		}

		if (@event is InputEventKey key)
		{
			// A modifier may be the start of a combination like Shift+W, so on its own it only
			// binds after it is let go without any other key pressed.
			if (IsModifier(key.PhysicalKeycode))
			{
				if (!key.Pressed)
					Rebind(new InputEventKey { PhysicalKeycode = key.PhysicalKeycode });
			}
			else if (key.Pressed)
			{
				Rebind(key);
			}
			GetViewport().SetInputAsHandled();
		}
		else if (@event is InputEventMouseButton mouseBtn && mouseBtn.Pressed)
		{
			Rebind(mouseBtn);
			GetViewport().SetInputAsHandled();
		}
	}

	private static bool IsModifier(Key key)
	{
		return key == Key.Shift || key == Key.Ctrl || key == Key.Alt || key == Key.Meta;
	}

	private void Rebind(InputEvent @event)
	{
		InputMap.ActionEraseEvents(_actionToRemap);
		InputMap.ActionAddEvent(_actionToRemap, @event);
		ConfigFileHandler.Instance.SaveKeybindings(_actionToRemap, @event);
		SetInputLabel(_remappingButton, InputLabel(@event));
		EndRemap();
	}

	// Where each axis sits when binding starts: a throttle rests anywhere along its travel, so
	// only movement away from that counts.
	private void RememberAxisRest()
	{
		_axisRest.Clear();
		foreach (int device in Input.GetConnectedJoypads())
		{
			for (int axis = 0; axis < (int)JoyAxis.Max; axis++)
				_axisRest[(device, axis)] = Input.GetJoyAxis(device, (JoyAxis)axis);
		}
	}

	private void RemapController(InputEvent @event)
	{
		bool throttleRow = _actionToRemap == ConfigFileHandler.ThrottleAxisBinding;

		if (@event is InputEventJoypadButton button)
		{
			// The throttle row takes an axis only.
			if (button.Pressed && !throttleRow)
				RebindController(new JoyBinding(false, (int)button.ButtonIndex, 0, JoyDevices.IdOf(button.Device)));
		}
		else if (@event is InputEventJoypadMotion motion)
		{
			_axisRest.TryGetValue((motion.Device, (int)motion.Axis), out float rest);
			float travel = motion.AxisValue - rest;
			if (Mathf.Abs(travel) < AxisBindTravel) return;

			int direction = travel > 0.0f ? 1 : -1;
			RebindController(new JoyBinding(true, (int)motion.Axis, direction, JoyDevices.IdOf(motion.Device)));
		}
		else if (@event is InputEventKey key && key.Pressed)
		{
			// Delete or Backspace clears the binding; any other key leaves it as it was.
			if (key.PhysicalKeycode == Key.Delete || key.PhysicalKeycode == Key.Backspace)
				RebindController(null);
			else
				CancelRemap();
		}
		else
		{
			return;
		}
		GetViewport().SetInputAsHandled();
	}

	private void RebindController(JoyBinding? binding)
	{
		ConfigFileHandler.Instance.SaveControllerBinding(_actionToRemap, binding);
		ConfigFileHandler.Instance.ApplyKeybindings();
		SetInputLabel(_remappingButton, ControllerLabel(binding));
		EndRemap();
	}

	private void CancelRemap()
	{
		if (!_isRemapping) return;

		SetInputLabel(_remappingButton, BindingLabel(_actionToRemap));
		EndRemap();
	}

	private void EndRemap()
	{
		_isRemapping = false;
		_actionToRemap = null;
		_remappingButton = null;
	}

	private static void SetInputLabel(Button button, string text)
	{
		if (button.FindChild("LabelInput") is Label label)
			label.Text = text;
	}

	private static string InputLabel(InputEvent @event)
	{
		if (@event is InputEventKey key && key.Keycode == Key.None && key.PhysicalKeycode != Key.None)
		{
			Key onLayout = DisplayServer.KeyboardGetKeycodeFromPhysical(key.PhysicalKeycode);
			return OS.GetKeycodeString((Key)((long)onLayout | (long)key.GetModifiersMask()));
		}
		return @event.AsText().TrimSuffix(" (Physical)");
	}

	// "A" or "Left stick up" on a gamepad; "Button 7" or "Axis 3 +" on a stick or throttle, numbered
	// from 1 as their own software does. A binding on one particular device names it.
	private static string ControllerLabel(JoyBinding? binding)
	{
		if (binding == null) return "";

		JoyBinding b = binding.Value;
		string device = "";
		if (b.DeviceId != JoyDevices.Any && b.DeviceId != JoyDevices.AnyStick)
			device = ShortName(JoyDevices.NameOf(b.DeviceId) ?? "Not connected") + ": ";

		bool gamepad = JoyDevices.IsGamepad(b.DeviceId);
		if (!b.IsAxis)
			return device + (gamepad ? PadButtonName((JoyButton)b.Index) : StickButtonName((JoyButton)b.Index));

		string sign = b.Direction > 0 ? "+" : "-";
		return device + (gamepad ? PadAxisName((JoyAxis)b.Index, b.Direction) : $"Axis {b.Index + 1} {sign}");
	}

	// Godot puts a stick's hat on the D-pad buttons, after the stick's own numbered buttons.
	private static string StickButtonName(JoyButton button)
	{
		switch (button)
		{
			case JoyButton.DpadUp: return "Hat up";
			case JoyButton.DpadDown: return "Hat down";
			case JoyButton.DpadLeft: return "Hat left";
			case JoyButton.DpadRight: return "Hat right";
			default: return $"Button {(int)button + 1}";
		}
	}

	private static string ShortName(string name)
	{
		if (name.Length <= DeviceNameLength) return name;
		return name.Substring(0, DeviceNameLength - 1) + "…";
	}

	private static string PadButtonName(JoyButton button)
	{
		switch (button)
		{
			case JoyButton.A: return "A";
			case JoyButton.B: return "B";
			case JoyButton.X: return "X";
			case JoyButton.Y: return "Y";
			case JoyButton.Back: return "Back";
			case JoyButton.Guide: return "Guide";
			case JoyButton.Start: return "Start";
			case JoyButton.LeftStick: return "Left stick click";
			case JoyButton.RightStick: return "Right stick click";
			case JoyButton.LeftShoulder: return "LB";
			case JoyButton.RightShoulder: return "RB";
			case JoyButton.DpadUp: return "D-pad up";
			case JoyButton.DpadDown: return "D-pad down";
			case JoyButton.DpadLeft: return "D-pad left";
			case JoyButton.DpadRight: return "D-pad right";
			default: return $"Button {(int)button + 1}";
		}
	}

	// The axis names are the same as the gamepad's own software shows, with the direction added.
	private static string PadAxisName(JoyAxis axis, int direction)
	{
		bool positive = direction > 0;
		switch (axis)
		{
			case JoyAxis.LeftX: return positive ? "Left stick right" : "Left stick left";
			case JoyAxis.LeftY: return positive ? "Left stick down" : "Left stick up";
			case JoyAxis.RightX: return positive ? "Right stick right" : "Right stick left";
			case JoyAxis.RightY: return positive ? "Right stick down" : "Right stick up";
			case JoyAxis.TriggerLeft: return "LT";
			case JoyAxis.TriggerRight: return "RT";
			default: return $"Axis {(int)axis + 1} {(positive ? "+" : "-")}";
		}
	}

	private void _on_back_btn_pressed()
	{
		GetParent<OptionsMenu>().Close();
	}

	private void _on_reset_btn_pressed()
	{
		CancelRemap();
		ConfigFileHandler.Instance.ResetControlSettings();
		ConfigFileHandler.Instance.ApplyKeybindings();
		LoadMouseSettings();
		CreateActionList();
	}
}
