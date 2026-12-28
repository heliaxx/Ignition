using Godot;

// Turns the pilot's keyboard, mouse or controller into one tick of intent, and acts on it.
public partial class PlayerShip
{
	[ExportGroup("Aim")]
	[Export] public float AimRadius = 100.0f;
	[Export] public float AimDeadzone = 0.05f;
	[Export] public float AimSensitivity = 0.5f;
	// Exponent on the widget's distance from centre: 1 is linear, higher calms small offsets
	// while the edge still turns at full rate.
	[Export] public float AimPowerCurve = 2.0f;
	[Export] public bool AutoCenterCursor = true;
	[Export] public float AutoCenterDelay = 0f;
	[Export] public float AutoCenterSpeed = 8.0f;

	private const float MouseSensitivity = 0.18f;

	private float _aimTargetYaw = 0.0f;
	private float _aimTargetPitch = 0.0f;
	private float _aimYaw = 0.0f;
	private float _aimPitch = 0.0f;
	private const float AimResponsiveness = 18.0f;

	private bool _controllerProfile;
	private Vector2 _widgetCursor = Vector2.Zero;
	private bool _widgetCursorInitialized = false;
	private double _timeSinceLastMouseInput = 0.0;
	public Vector2 GetWidgetCursorPos() => _widgetCursor;

	// This tick's intent; the flight model reads this, never Input directly.
	private ShipInput _input;
	// Last tick's intent, so held-button edges can be derived without Input.
	private ShipInput _prevInput;

	private bool _justUnpaused = false;

	// Set while a menu is open in a match, which cannot pause: the ship flies on as if the
	// pilot had let go of the controls until the menu closes. A parked ship stays suspended.
	public bool InputSuspended
	{
		get => _inputSuspended || _parked;
		set
		{
			// A key still held from the menu must not act on the first tick back.
			if (_inputSuspended && !value) _justUnpaused = true;
			_inputSuspended = value;
		}
	}
	private bool _inputSuspended;

	// Set while the chat line is open: the keyboard types text, so its keys stop flying the ship.
	// Only the keyboard and mouse profile flies by keys; a controller profile keeps full control.
	private bool _keyboardInUse;

	private bool KeysBlocked => _keyboardInUse && !_controllerProfile;

	private void OnChatTypingChanged(bool typing)
	{
		_keyboardInUse = typing;
	}

	// Before a match starts and at its end: ship brakes to a halt.
	public void Park() => _parked = true;
	public void Unpark() => _parked = false;
	private bool _parked;

	private void LoadControlSettings()
	{
		if (ConfigFileHandler.Instance == null)
			return;

		var settings = ConfigFileHandler.Instance.LoadControlSettings();
		if (settings.ContainsKey("aim_sensitivity"))
			AimSensitivity = settings["aim_sensitivity"].AsSingle();
		if (settings.ContainsKey("aim_power_curve"))
			AimPowerCurve = settings["aim_power_curve"].AsSingle();
		if (settings.ContainsKey("aim_deadzone"))
			AimDeadzone = settings["aim_deadzone"].AsSingle();
		if (settings.ContainsKey("auto_center_speed"))
			AutoCenterSpeed = settings["auto_center_speed"].AsSingle();
		// Relative mouse: the aim cursor springs back to centre; off, it stays like a joystick.
		if (settings.ContainsKey("relative_mouse"))
			AutoCenterCursor = settings["relative_mouse"].AsBool();
		if (settings.ContainsKey("throttle_mode"))
			_throttleMode = settings["throttle_mode"].AsBool();
		if (settings.ContainsKey("toggle_partial"))
			_togglePartial = settings["toggle_partial"].AsBool();
		_controllerProfile = ConfigFileHandler.Instance.IsControllerProfile;
		_hasThrottleAxis = ConfigFileHandler.Instance.HasThrottleAxis;
	}

	public override void _Input(InputEvent @event)
	{
		if (InputSuspended) return;

		// While looking around, the mouse turns the view, not the ship. A controller aims on its own.
		if (@event is InputEventMouseMotion mouseEvent && !_controllerProfile && !Input.IsActionPressed(InputActions.FreeLook))
		{
			if (!_widgetCursorInitialized)
			{
				Vector2 sz = GetViewport().GetVisibleRect().Size;
				_widgetCursor = sz / 2.0f;
				_widgetCursorInitialized = true;
			}

			// Sensitivity is how fast the widget travels; where it sits alone decides the turn.
			_widgetCursor += mouseEvent.Relative * AimSensitivity;
			Vector2 center = GetViewport().GetVisibleRect().Size / 2.0f;
			Vector2 offset = _widgetCursor - center;
			if (offset.Length() > AimRadius)
				_widgetCursor = center + offset.Normalized() * AimRadius;

			_timeSinceLastMouseInput = 0.0;
		}
	}

	// Acts on this tick's intent. Edges come from _prevInput, not Input, so a replayed
	// or remote tick fires the same way the tick that produced the record did.
	private void ProcessIntent(float delta)
	{
		_timeSinceLastShot += delta;
		_timeSinceLastMissile += delta;

		if (_input.PrimaryFire && _timeSinceLastShot >= _fireCooldown)
		{
			Shoot();
			_timeSinceLastShot = 0.0;
		}

		if (!_input.PrimaryFire && _prevInput.PrimaryFire)
			foreach (GatlingWeapon gun in _gatlings)
				gun.StopFiring();

		if (_input.Boost && !_prevInput.Boost && CanBoost)
			ActivateBoost();

		if (_input.SecondaryFire && !_prevInput.SecondaryFire)
			FireMissile();

		ProcessPowerIntent();
	}

	// Cosmetic and UI actions outside the intent record, so they read Input directly. Other
	// players see the headlights through the ship state.
	private void UpdateLocalOnly()
	{
		if (Input.IsActionJustPressed(InputActions.Light))
			SetHeadlights(!HeadlightsOn);

		if (Input.IsActionJustPressed(InputActions.CameraSwitch))
			ToggleCameraView();

		if (Input.IsActionJustPressed(InputActions.RelativeMouse))
		{
			AutoCenterCursor = !AutoCenterCursor;
			ConfigFileHandler.Instance?.SaveControlSettings("relative_mouse", AutoCenterCursor);
		}

		if (Input.IsActionJustPressed(InputActions.TargetCycle))
			CycleTarget();

		if (Input.IsActionJustPressed(InputActions.TargetCycleAll))
			CycleAllTargets();
	}

	// Returns the aim cursor's position in screen space, clamped to the aim circle.
	private Vector2 ResolveAimCursor(Vector2 center)
	{
		if (Input.MouseMode == Input.MouseModeEnum.Visible)
		{
			_widgetCursor = GetViewport().GetMousePosition();
			_widgetCursorInitialized = true;
			return _widgetCursor;
		}

		if (!_widgetCursorInitialized)
		{
			_widgetCursor = center;
			_widgetCursorInitialized = true;
		}
		return _widgetCursor;
	}

	// Reads this machine's keyboard and mouse into one tick of intent. A replayed or
	// remote tick assigns _input from a record instead and never calls this.
	private ShipInput SampleLocalInput(float delta)
	{
		ShipInput input = default;

		SamplePowerInput(ref input);

		if (!IsAnyPowerKeyDown(input))
		{
			input.Thrust  = Input.GetAxis(InputActions.ThrustBackward, InputActions.ThrustForward);
			input.StrafeX = Input.GetAxis(InputActions.StrafeLeft, InputActions.StrafeRight);
			input.StrafeY = Input.GetAxis(InputActions.StrafeDown, InputActions.StrafeUp);
		}
		input.Stop           = Input.IsActionPressed(InputActions.Stop);
		input.Roll           = Input.GetActionStrength(InputActions.RollRight) - Input.GetActionStrength(InputActions.RollLeft);

		input.PrimaryFire    = Input.IsActionPressed(InputActions.PrimaryFire);
		input.SecondaryFire  = Input.IsActionPressed(InputActions.SecondaryFire);
		input.Boost          = Input.IsActionPressed(InputActions.Boost);

		if (_controllerProfile)
			AimWithStick();
		UpdateAim(delta, ref input);
		SampleFlightAssist(delta, ref input);
		return input;
	}

	private ShipInput MouseOnlyInput(float delta)
	{
		ShipInput input = HandsOffInput();
		input.PrimaryFire = IsMouseActionPressed(InputActions.PrimaryFire);
		input.SecondaryFire = IsMouseActionPressed(InputActions.SecondaryFire);
		UpdateAim(delta, ref input);
		return input;
	}

	// Only the action's mouse buttons count: a key bound to it is busy typing.
	private static bool IsMouseActionPressed(StringName action)
	{
		foreach (InputEvent bound in InputMap.ActionGetEvents(action))
		{
			if (bound is InputEventMouseButton button && Input.IsMouseButtonPressed(button.ButtonIndex))
				return true;
		}
		return false;
	}

	// The stick sets the aim cursor directly, so the aim curve, smoothing and widget treat it
	// exactly as they do the mouse.
	private void AimWithStick()
	{
		var deflection = new Vector2(
			Input.GetAxis(InputActions.YawLeft, InputActions.YawRight),
			Input.GetAxis(InputActions.PitchUp, InputActions.PitchDown));
		Vector2 center = GetViewport().GetVisibleRect().Size / 2.0f;
		_widgetCursor = center + deflection.LimitLength(1.0f) * AimRadius;
		_widgetCursorInitialized = true;
	}

	// Turns the aim cursor's offset from screen centre into pitch and yaw input.
	private void UpdateAim(float delta, ref ShipInput input)
	{
		Vector2 center = GetViewport().GetVisibleRect().Size / 2.0f;

		// Offset from centre, scaled to the aim circle and clamped to its edge.
		Vector2 norm = (ResolveAimCursor(center) - center) / AimRadius;
		float mag = norm.Length();
		if (mag > 1.0f)
		{
			norm /= mag;
			mag = 1.0f;
		}

		// A stick's deadzone is already taken off by the input map.
		float deadzone = _controllerProfile ? 0.0f : AimDeadzone;
		if (mag < deadzone)
		{
			_aimTargetYaw = 0.0f;
			_aimTargetPitch = 0.0f;
		}
		else
		{
			// Curved on the distance, not per axis, so a diagonal offset keeps its direction.
			Vector2 shaped = norm * Mathf.Pow(mag, AimPowerCurve - 1.0f);
			_aimTargetYaw = -Mathf.Clamp(shaped.X, -1.0f, 1.0f) * MouseSensitivity;
			_aimTargetPitch = Mathf.Clamp(-shaped.Y, -1.0f, 1.0f) * MouseSensitivity;
		}

		_aimYaw = Mathf.Lerp(_aimYaw, _aimTargetYaw, AimResponsiveness * delta);
		_aimPitch = Mathf.Lerp(_aimPitch, _aimTargetPitch, AimResponsiveness * delta);

		// Only the result is intent; sensitivity and smoothing stay local.
		input.Pitch = _aimPitch;
		input.Yaw = _aimYaw;
	}

	private void UpdateAutoCenterCursor(float delta)
	{
		if (_controllerProfile || !AutoCenterCursor || !_widgetCursorInitialized)
			return;

		_timeSinceLastMouseInput += delta;
		if (_timeSinceLastMouseInput >= AutoCenterDelay)
		{
			Vector2 center = GetViewport().GetVisibleRect().Size / 2.0f;
			float blendAmount = Mathf.Clamp(delta * AutoCenterSpeed, 0.0f, 1.0f);
			_widgetCursor = _widgetCursor.Lerp(center, blendAmount);
		}
	}
}
