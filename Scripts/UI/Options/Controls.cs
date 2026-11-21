using Godot;
using System;
using System.Collections.Generic;

public partial class Controls : Control
{
	[Export]
	public PackedScene InputButtonScene;

	private VBoxContainer ActionList;
	private ScrollContainer _keybindScroll;
	private int _keybindRowPitch;
	// Whole rows only so they are not cut off
	private const int KeybindRowsShown = 8;
	private bool IsRemapping = false;
	private string ActionToRemap = null;
	private Button RemappingButton = null;
	private AudioStreamPlayer _menuClick;
	private HSlider _aimSensitivitySlider;
	private HSlider _aimDeadzoneSlider;
	private HSlider _aimPowerCurveSlider;
	private HSlider _autoCenterSpeedSlider;
	private Label _aimSensitivityValue;
	private Label _aimDeadzoneValue;
	private Label _aimPowerCurveValue;
	private Label _autoCenterSpeedValue;
	private CheckBox _aimWidgetCheck;
	private CheckBox _vectorIndicatorCheck;
	private OptionButton _flightAssistToggleDropdown;
	private const int FlightAssistToggleOff = 0;
	private const int FlightAssistTogglePartial = 1;
	private OptionButton _flightAssistModeDropdown;
	private const int FlightAssistModeThrust = 0;
	private const int FlightAssistModeThrottle = 1;
	private const string Sections = "Center/SettingsPanel/Margin/Sections/";
	private const int KeybindRowBaseLeftMargin = 0;
	private const int KeybindRowHoverLeftMargin = 20;
	private static readonly Color KeybindRowNormalTextColor = new Color(0.894f, 0.718f, 0.337f, 1f);
	private static readonly Color KeybindRowHoverTextColor = new Color(0f, 0f, 0f, 1f);

	private Dictionary<string, string> InputActions = new()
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
		{ "scoreboard", "Scoreboard" },
		{ "camera_switch", "Switch camera" },
		{ "free_look", "Look around" }
	};

	public override void _Ready()
	{
		InputButtonScene ??= GD.Load<PackedScene>("res://Scenes/UI/Options/InputButton.tscn");
		ActionList = GetNode<VBoxContainer>(Sections + "KeyboardSettings/KeybindScroll/ActionList");
		_keybindScroll = GetNode<ScrollContainer>(Sections + "KeyboardSettings/KeybindScroll");
		_aimSensitivitySlider = GetNode<HSlider>(Sections + "MouseSettings/AimSensitivityRow/AimSensitivitySlider");
		_aimDeadzoneSlider = GetNode<HSlider>(Sections + "MouseSettings/AimDeadzoneRow/AimDeadzoneSlider");
		_aimPowerCurveSlider = GetNode<HSlider>(Sections + "MouseSettings/AimPowerCurveRow/AimPowerCurveSlider");
		_autoCenterSpeedSlider = GetNode<HSlider>(Sections + "MouseSettings/AutoCenterSpeedRow/AutoCenterSpeedSlider");
		_aimSensitivityValue = GetNode<Label>(Sections + "MouseSettings/AimSensitivityRow/AimSensitivityValue");
		_aimDeadzoneValue = GetNode<Label>(Sections + "MouseSettings/AimDeadzoneRow/AimDeadzoneValue");
		_aimPowerCurveValue = GetNode<Label>(Sections + "MouseSettings/AimPowerCurveRow/AimPowerCurveValue");
		_autoCenterSpeedValue = GetNode<Label>(Sections + "MouseSettings/AutoCenterSpeedRow/AutoCenterSpeedValue");
		_aimWidgetCheck = GetNode<CheckBox>(Sections + "MouseSettings/AimWidgetRow/AimWidgetCheck");
		_vectorIndicatorCheck = GetNode<CheckBox>(Sections + "MouseSettings/VectorIndicatorRow/VectorIndicatorCheck");
		_flightAssistToggleDropdown = GetNode<OptionButton>(Sections + "FlightSettings/FlightAssistToggleRow/FlightAssistToggleDropdown");
		_flightAssistToggleDropdown.AddItem("FULL / OFF", FlightAssistToggleOff);
		_flightAssistToggleDropdown.AddItem("FULL / PARTIAL", FlightAssistTogglePartial);
		_flightAssistModeDropdown = GetNode<OptionButton>(Sections + "FlightSettings/FlightAssistModeRow/FlightAssistModeDropdown");
		_flightAssistModeDropdown.AddItem("THRUST", FlightAssistModeThrust);
		_flightAssistModeDropdown.AddItem("THROTTLE", FlightAssistModeThrottle);

		LoadMouseSettings();
		BindMouseSettingsSignals();
		_menuClick = MenuUtils.AttachButtonSounds(this);
		CreateActionList();
		FitKeybindScroll();
	}

	// The list is exactly KeybindRowsShown rows tall and scrolls a whole row at a time
	private void FitKeybindScroll()
	{
		int separation = ActionList.GetThemeConstant("separation");
		_keybindRowPitch = Mathf.RoundToInt(ActionList.GetChild<Control>(0).GetCombinedMinimumSize().Y) + separation;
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
		var settings = ConfigFileHandler.Instance.LoadControlSettings();

		_aimSensitivitySlider.Value = settings.ContainsKey("aim_sensitivity") ? settings["aim_sensitivity"].AsSingle() : 0.5f;
		_aimDeadzoneSlider.Value = settings.ContainsKey("aim_deadzone") ? settings["aim_deadzone"].AsSingle() : 0.05f;
		_aimPowerCurveSlider.Value = settings.ContainsKey("aim_power_curve") ? settings["aim_power_curve"].AsSingle() : 2.0f;
		_autoCenterSpeedSlider.Value = settings.ContainsKey("auto_center_speed") ? settings["auto_center_speed"].AsSingle() : 8.0f;
		_aimWidgetCheck.ButtonPressed = !settings.ContainsKey("show_aim_widget") || settings["show_aim_widget"].AsBool();
		_vectorIndicatorCheck.ButtonPressed = settings.ContainsKey("show_vector_indicator") && settings["show_vector_indicator"].AsBool();
		bool partial = settings.ContainsKey("toggle_partial") && settings["toggle_partial"].AsBool();
		_flightAssistToggleDropdown.Select(partial ? FlightAssistTogglePartial : FlightAssistToggleOff);
		bool throttleMode = settings.ContainsKey("throttle_mode") && settings["throttle_mode"].AsBool();
		_flightAssistModeDropdown.Select(throttleMode ? FlightAssistModeThrottle : FlightAssistModeThrust);

		UpdateMouseSettingsUi();
	}

	private void BindMouseSettingsSignals()
	{
		_aimSensitivitySlider.ValueChanged += OnAimSensitivityChanged;
		_aimDeadzoneSlider.ValueChanged += OnAimDeadzoneChanged;
		_aimPowerCurveSlider.ValueChanged += OnAimPowerCurveChanged;
		_autoCenterSpeedSlider.ValueChanged += OnAutoCenterSpeedChanged;
		_aimWidgetCheck.Toggled += OnAimWidgetToggled;
		_vectorIndicatorCheck.Toggled += OnVectorIndicatorToggled;
		_flightAssistToggleDropdown.ItemSelected += OnFlightAssistToggleSelected;
		_flightAssistModeDropdown.ItemSelected += OnFlightAssistModeSelected;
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

	private void UpdateMouseSettingsUi()
	{
		_aimSensitivityValue.Text = _aimSensitivitySlider.Value.ToString("0.00");
		_aimDeadzoneValue.Text = _aimDeadzoneSlider.Value.ToString("0.000");
		_aimPowerCurveValue.Text = _aimPowerCurveSlider.Value.ToString("0.0");
		_autoCenterSpeedValue.Text = _autoCenterSpeedSlider.Value.ToString("0.0");
	}

	private void CreateActionList()
	{
		foreach (var child in ActionList.GetChildren())
			child.QueueFree();

		foreach (var kvp in InputActions)
		{
			string action = kvp.Key;
			string label = kvp.Value;

			var button = InputButtonScene.Instantiate<Button>();
			var actionLabel = button.FindChild("LabelAction") as Label;
			var inputLabel = button.FindChild("LabelInput") as Label;

			actionLabel.Text = label;

			var events = InputMap.ActionGetEvents(action);
			inputLabel.Text = events.Count > 0 ? InputLabel(events[0]) : "";

			ActionList.AddChild(button);
			ApplyKeybindRowHoverBehavior(button);
			MenuUtils.WireControls(button, _menuClick);
			button.Pressed += () => _on_input_button_pressed(button, action);
		}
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
		if (!IsRemapping)
		{
			IsRemapping = true;
			ActionToRemap = action;
			RemappingButton = button;

			if (button.FindChild("LabelInput") is Label label)
				label.Text = "Press key to bind...";
		}
	}

	public override void _Input(InputEvent @event)
	{
		if (!IsRemapping)
		{
			if (@event.IsActionPressed("menu"))
			{
				GetViewport().SetInputAsHandled();
				_on_back_btn_pressed();
			}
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
		InputMap.ActionEraseEvents(ActionToRemap);
		InputMap.ActionAddEvent(ActionToRemap, @event);
		ConfigFileHandler.Instance.SaveKeybindings(ActionToRemap, @event);
		UpdateActionList(RemappingButton, @event);

		IsRemapping = false;
		ActionToRemap = null;
		RemappingButton = null;
	}

	private void UpdateActionList(Button button, InputEvent @event)
	{
		if (button.FindChild("LabelInput") is Label label)
			label.Text = InputLabel(@event);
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

	private void _on_back_btn_pressed()
	{
		GetParent<OptionsMenu>().Close();
	}

	private void _on_reset_btn_pressed()
	{
		ConfigFileHandler.Instance.ResetControlSettings();
		ConfigFileHandler.Instance.ApplyKeybindings();
		LoadMouseSettings();
		CreateActionList();
	}
}