using Godot;
using System.Collections.Generic;
using System.Linq;

public partial class PlayerShip : CharacterBody3D, IDamageable
{
	private const float MouseSensitivity = 0.18f;

	[ExportGroup("Flight")]
	[Export] public float MaxSpeed = 200.0f;
	// Seconds from 0 to MaxSpeed on the main engine; sets the acceleration.
	[Export] public float TimeToMaxSpeed = 6.0f;
	// Shares of the main engine's thrust
	[Export] public float ReverseThrustRatio = 0.6f;
	[Export] public float StrafeThrustRatio = 0.7f;
	// Degrees per second.
	[Export] public float PitchRate = 70.0f;
	[Export] public float YawRate = 40.0f;
	[Export] public float RollRate = 120.0f;
	// Degrees per second squared.
	[Export] public float PitchAcceleration = 150.0f;
	[Export] public float YawAcceleration = 110.0f;
	[Export] public float RollAcceleration = 170.0f;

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
	[ExportSubgroup("Dust Effects")]
	[Export] public float DustAlignSmoothing = 60.0f;
	[Export] public float DustSpawnStartSpeed = 20.0f;
	[Export] public float DustSpawnFullSpeed = 120.0f;
	[Export] public float DustMaxAmountRatio = 1.0f;

	[ExportGroup("Collision")]
	[Export] public float CollisionLinearDamping = 0.9f;
	[Export] public float CollisionAngularDamping = 0.75f;
	[Export] public float CollisionPushOutDistance = 0.1f;
	[Export] public float CollisionDamageSpeedThreshold = 50.0f;
	[Export] public float CollisionDamageMultiplier = 1.0f;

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

	// A point far along where the ship is heading, for the HUD's vector indicator. Measured from
	// the camera so looking around keeps it on the true direction; null when drifting too slowly
	// for the direction to mean anything.
	public Vector3? GetVelocityAimPoint()
	{
		if (Velocity.LengthSquared() < 1.0f) return null;

		var camera = GetViewport().GetCamera3D();
		if (camera == null) return null;

		return camera.GlobalPosition + Velocity.Normalized() * 1000.0f;
	}
	public bool IsViewTurned => _cockpitCamera is FreeLook look && look.IsTurned;

	private Vector3 _angularVelocity = Vector3.Zero;
	private Vector3 _thrust = Vector3.Zero;
	private Vector3 _torque = Vector3.Zero;

	// This tick's intent; the flight model reads this, never Input directly.
	private ShipInput _input;
	// Last tick's intent, so held-button edges can be derived without Input.
	private ShipInput _prevInput;

	// False for a ship driven by a remote or replayed input record: it is simulated
	// from _input, but never samples this machine's keyboard or mouse.
	public bool IsLocallyControlled { get; set; } = true;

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
	private float _currentMaxSpeed;
	private float _currentAcceleration;
	private float _currentReverseAcceleration;
	private float _currentStrafeAcceleration;
	private float _currentRollAcceleration;
	private float _currentPitchAcceleration;
	private float _currentYawAcceleration;
	private float _currentMaxRollSpeed;
	private float _currentMaxPitchSpeed;
	private float _currentMaxYawSpeed;

	private Node3D _dustParticles;
	private GpuParticles3D _dustParticlesGpu;
	private CanvasLayer _canvasLayer;
	private Camera3D _cockpitCamera;
	private Camera3D _externalCamera;
	private bool _isExternalView = false;
	private CockpitBar _healthBar;
	private AudioStreamPlayer _hitSound;
	private AudioStreamPlayer _struckSound;
	private AudioStreamPlayer _ramSound;
	private AudioStreamPlayer _engineSound;
	private AudioStreamPlayer _engineCrackle;
	private AudioStreamPlayer _boostSound;
	private AudioStreamPlayer _boostEndSound;
	// What everyone else hears of this ship. Silent on own ship.
	private AudioStreamPlayer3D _remoteEngineSound;
	private AudioStreamPlayer3D _remoteBoostSound;
	private AudioStreamPlayer3D _remoteBoostEndSound;
	private bool _remoteWasBoosting;
	private float _engineLevel;
	private float _engineSoundLevel;
	private CockpitBar _speedBar;
	private string _speedBarTitle = "";
	private HullComponent _health;
	private bool _isDead = false;
	private uint _liveCollisionLayer;
	private uint _liveCollisionMask;
	private ColorRect _deathScreen;

	private ShipModel _model;
	private Node3D _headlights;
	private bool _showShip = true;

	public float CurrentHealth => _health.CurrentHealth;
	public float MaxHealth => _health.MaxHealth;
	public float CurrentSpeed => Velocity.Length();
	public float BaseMaxSpeed => MaxSpeed;

	public override void _Ready()
	{
		_dustParticles = GetNode<Node3D>("dustParticles");
		_dustParticlesGpu = _dustParticles.GetNodeOrNull<GpuParticles3D>("GPUParticles3D");
		_cockpitCamera = GetNode<Camera3D>("CockpitCamera");
		_externalCamera = GetNode<Camera3D>("ExternalCamera");
		LoadControlSettings();
		if (_dustParticlesGpu != null)
		{
			_dustParticlesGpu.Emitting = false;
			_dustParticlesGpu.AmountRatio = 0.0f;
		}

		_canvasLayer = GetNode<CanvasLayer>("HUD");
		GetNode<AimWidgetVisualizer>("HUD/AimWidgetVisualizer").SetShip(this);
		_healthBar = GetNodeOrNull<CockpitBar>("HealthBar");
		_hitSound = GetNodeOrNull<AudioStreamPlayer>("HitSound");
		_struckSound = GetNodeOrNull<AudioStreamPlayer>("StruckSound");
		_ramSound = GetNodeOrNull<AudioStreamPlayer>("RamSound");
		_engineSound = GetNodeOrNull<AudioStreamPlayer>("EngineSound");
		_engineCrackle = GetNodeOrNull<AudioStreamPlayer>("EngineCrackle");
		_boostSound = GetNodeOrNull<AudioStreamPlayer>("BoostSound");
		_boostEndSound = GetNodeOrNull<AudioStreamPlayer>("BoostEndSound");
		_remoteEngineSound = GetNodeOrNull<AudioStreamPlayer3D>("RemoteEngineSound");
		_remoteBoostSound = GetNodeOrNull<AudioStreamPlayer3D>("RemoteBoostSound");
		_remoteBoostEndSound = GetNodeOrNull<AudioStreamPlayer3D>("RemoteBoostEndSound");
		_speedBar = GetNodeOrNull<CockpitBar>("SpeedBar");
		_health = GetNode<HullComponent>("HullComponent");
		_health.HealthChanged += OnHealthChanged;
		_health.Died += OnDied;
		_healthBar?.SetFraction(_health.CurrentHealth / _health.MaxHealth);

		_model = GetNodeOrNull<ShipModel>("Model");
		_headlights = GetNodeOrNull<Node3D>("Headlights");
		// A stand-in has no pilot to see it.
		if (!IsLocallyControlled) _model?.SetInteriorVisible(false);
		ApplyViewSettings();

		InitWeapons();
		InitBoost();
		InitFlightAssist();
		InitTargeting();
		InitBounds();
		InitShields();
		InitPower();
		_liveCollisionLayer = CollisionLayer;
		_liveCollisionMask = CollisionMask;

		_deathScreen = GetNodeOrNull<ColorRect>("DeathScreenLayer/DeathScreen");
		// Wired once: hooking this up inside OnDied stacked a new handler on every death.
		if (_deathScreen != null)
			_deathScreen.GetNode<Button>("VBoxContainer/MainMenuButton").Pressed
				+= () => MatchManager.Instance.LeaveMatch();

		// A stand-in for somebody else's ship must not take over the viewport.
		if (IsLocallyControlled)
		{
			_cockpitCamera.MakeCurrent();
			EventBus.SettingsChanged += OnSettingsChanged;

			ChatBox chat = GetNodeOrNull<ChatBox>("ChatMonitor");
			if (chat != null) chat.TypingChanged += OnChatTypingChanged;
		}

		ApplyActivation();
	}

	public override void _ExitTree() => EventBus.SettingsChanged -= OnSettingsChanged;

	// The pilot can change settings from the pause menu mid-flight.
	private void OnSettingsChanged()
	{
		LoadControlSettings();
		ApplyViewSettings();
	}

	private void ApplyViewSettings()
	{
		ConfigFileHandler cfg = ConfigFileHandler.Instance;
		if (cfg == null) return;

		// Photo mode clears this machine's own view; other players' ships stay visible.
		_showShip = !IsLocallyControlled || cfg.GetShowShipModel();
		_cockpitCamera.Fov = cfg.GetCockpitFov();
		if (_model != null) _model.Visible = _showShip;

		foreach (string nodeName in new[]
		{
			"HealthBar", "SpeedBar", "AmmoReadout",
			"MissilesReadout", "TargetNameReadout", "TargetDistReadout",
			"TargetHealthBar", "TargetShieldBar", "Radar", "ShieldBar", "PowerDisplay",
			"ChatMonitor", "EventLogMonitor"
		})
			GetNodeOrNull<Node3D>(nodeName)?.SetVisible(_showShip);

		// The 2D HUD shows only from the cockpit, as ToggleCameraView has it.
		if (!IsLocallyControlled) return;
		bool cockpit = !_isExternalView;
		SetHudVisible(cockpit && _showShip);
	}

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

	public override void _Notification(int what)
	{
		if (what == NotificationUnpaused)
			_justUnpaused = true;
	}

	public void TakeDamage(float amount, CollisionShape3D hitShape = null, Node3D source = null)
	{
		_health.TakeDamage(amount, source);
	}

	// The most one hit of each kind from this ship can deal, for checking what its pilot claims.
	public float MaxHitDamage(DamageType type)
	{
		switch (type)
		{
			case DamageType.Kinetic:
				return _gatlings.Length > 0 ? _gatlings.Max(gun => gun.DamagePerBullet) : 0.0f;
			case DamageType.Explosive:
				return MissileDamageMax;
			case DamageType.Collision:
				// Head-on into a ship just as fast: both boosting on full engines.
				float topSpeed = MaxSpeed * BoostSpeedMultiplier * _power.MaxEngineFactor;
				return (2.0f * topSpeed - CollisionDamageSpeedThreshold) * CollisionDamageMultiplier;
			default:
				return 0.0f;
		}
	}

	private void OnDied()
	{
		if (_isDead) return;
		_isDead = true;

		EventBus.EmitKilled(Participants.IdOf(this), Participants.IdOf(_health.LastAttacker));
		ClearTarget();
		foreach (GatlingWeapon gun in _gatlings)
			gun.Silence();
		_engineSound?.Stop();
		_engineCrackle?.Stop();
		_remoteEngineSound?.Stop();
		_engineSoundLevel = 0.0f;
		Explosion.SpawnAt(this, GlobalPosition, shipDestroyed: true);
		ApplyActivation();

		// Only for the ship this machine flies: without the guard, killing somebody released
		// the killer's own cursor, because the victim's stand-in runs this too.
		if (IsLocallyControlled)
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
		}

		// Only a finished single run gets this ship's own screen; a finished match already has
		// the scoreboard up.
		if (MatchManager.Instance.OnParticipantDestroyed(Participants.IdOf(this)) == DeathOutcome.RunOver)
			ShowDeathScreen();
	}

	// Called by MatchManager. Explicit and network-free: the manager decides when a ship
	// dies for good and when it comes back.
	public void Respawn(Transform3D at)
	{
		RespawnCount++;
		GlobalTransform = at;
		Velocity = Vector3.Zero;
		_angularVelocity = Vector3.Zero;
		_thrust = Vector3.Zero;
		_torque = Vector3.Zero;
		_throttleLever = 0.0f;

		_isDead = false;
		_health.Reset();
		_shield.Reset();
		_power.Reset();
		InitBoost();
		ReloadMissiles();
		ApplyActivation();

		if (!IsLocallyControlled) return;

		if (_deathScreen != null) _deathScreen.Visible = false;
		if (!GetTree().Paused && !InputSuspended) Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	// Every machine counts the same respawns, so ship state sent before the latest one can be
	// told apart from state sent after it.
	public int RespawnCount { get; private set; }

	// Engine state the thruster flames run on. Read from the ship this machine flies and
	// written onto a stand-in, so other players see the same engines burning.
	public bool ThrustingForward => _engineForward;
	public bool ThrustingBackward => _engineBackward;
	public bool ThrusterBoostOn => _boostPhase == BoostPhase.Boosting;

	public void SetRemoteEngines(Vector3 velocity, bool forward, bool backward, bool boosting)
	{
		Velocity = velocity;
		_engineForward = forward;
		_engineBackward = backward;
		_boostPhase = boosting ? BoostPhase.Boosting : BoostPhase.Idle;
	}

	// Read from the ship this machine flies and written onto a stand-in, like the engine state.
	public bool HeadlightsOn => _headlights != null && _headlights.Visible;

	public void SetHeadlights(bool on)
	{
		if (_headlights != null) _headlights.Visible = on;
	}

	public void ShowDeathScreen()
	{
		if (_deathScreen != null) _deathScreen.Visible = true;
	}

	// For a level that reports its own result on the death screen.
	public void SetDeathMessage(string text)
	{
		var label = _deathScreen?.GetNodeOrNull<Label>("VBoxContainer/DeathLabel");
		if (label != null) label.Text = text;
	}

	[Signal] public delegate void HudVisibilityChangedEventHandler(bool visible);

	public bool IsHudVisible => _canvasLayer.Visible;

	private void SetHudVisible(bool visible)
	{
		_canvasLayer.Visible = visible;
		EmitSignal(SignalName.HudVisibilityChanged, visible);
	}

	// Everything that follows from the two facts about this ship: whether this machine flies
	// it, and whether it is dead. A wreck is invisible and intangible rather than freed, so
	// the same node can fly again.
	private void ApplyActivation()
	{
		bool piloted = IsLocallyControlled && !_isDead;
		SetProcess(!_isDead);
		SetPhysicsProcess(piloted);
		SetProcessInput(piloted);

		Visible = !_isDead;
		CollisionLayer = _isDead ? 0 : _liveCollisionLayer;
		CollisionMask = _isDead ? 0 : _liveCollisionMask;

		if (_isDead && _dustParticlesGpu != null)
		{
			_dustParticlesGpu.Emitting = false;
			_dustParticlesGpu.AmountRatio = 0.0f;
		}
	}

	private void OnHealthChanged(float current, float max)
	{
		_healthBar?.SetFraction(current / max);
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

	public override void _Process(double delta)
	{
		// Engines are what other players see of this ship, so they run on stand-ins too.
		UpdateThrusterFlame();

		// Everything below is for the pilot alone: dust is a cockpit effect, the rest is HUD.
		if (!IsLocallyControlled)
		{
			UpdateRemoteEngineSound((float)delta);
			return;
		}

		_sinceStruckSound += (float)delta;
		_sinceRamSound += (float)delta;
		UpdateEngineSound((float)delta);
		UpdateDustSpawnBySpeed();
		AlignDustSpawnToVelocity((float)delta);
		UpdateAutoCenterCursor((float)delta);
		if (_speedBar != null)
		{
			// Full at cruise top speed; a boost runs past it, which only the number shows.
			_speedBar.SetFraction(CurrentSpeed / MaxSpeed);
			// Negative while flying tail-first; never "-0", which .NET prints for a negative zero.
			float shownSpeed = Mathf.Round(CurrentSpeed);
			if (shownSpeed > 0.0f && Velocity.Dot(Transform.Basis.Z) > 0.0f) shownSpeed = -shownSpeed;
			string title = _flightAssist ? "FA ON - SPEED" : "FA OFF - SPEED";
			if (title != _speedBarTitle)
			{
				_speedBarTitle = title;
				_speedBar.Title = title;
			}
			_speedBar.ValueText = $"{shownSpeed:F0} m/s";
		}
		UpdateFlightAssistHud();
		UpdateTargeting((float)delta);
		UpdateBounds((float)delta);
		UpdateShieldHud();
		_powerDisplay?.ShowPower(_power);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (IsLocallyControlled)
		{
			if (InputSuspended)
				_input = HandsOffInput();
			else if (KeysBlocked)
				_input = MouseOnlyInput((float)delta);
			else
				_input = SampleLocalInput((float)delta);
		}

		if (CanAct())
		{
			ProcessIntent((float)delta);
			if (IsLocallyControlled && !InputSuspended && !KeysBlocked) UpdateLocalOnly();
		}

		ProcessBoost((float)delta);
		SimulateTick((float)delta);
		UpdateGimbalTracking((float)delta);

		_prevInput = _input;
	}

	// Turns this ship into a stand-in for a peer: no input, no flight model, and none of
	// the local-player fittings. Must run before the ship enters the tree — _Ready reads
	// this to decide the camera and to apply activation.
	// The sync manager drives the transform; this method itself knows nothing about the net.
	public void MakeRemote()
	{
		IsLocallyControlled = false;
		StripLocalOnlyNodes(this);
	}

	private static void StripLocalOnlyNodes(Node node)
	{
		foreach (Node child in node.GetChildren())
		{
			switch (child)
			{
				case Camera3D camera: camera.Current = false; break;
				case CanvasLayer layer: layer.Visible = false; break;
				case Label3D label: label.Visible = false; break;
				case CockpitBar bar: bar.Visible = false; break;
				case CockpitRadar radar: radar.Visible = false; break;
				case PowerDisplay display: display.Visible = false; break;
				// Chat and match news belong to this machine's own pilot.
				case CockpitMonitor monitor: monitor.QueueFree(); continue;
			}
			StripLocalOnlyNodes(child);
		}
	}

	// Dead ships act on nothing, and the first tick after unpausing is skipped so a
	// key held from before the pause does not re-trigger. Clears _justUnpaused.
	private bool CanAct()
	{
		if (_isDead) return false;
		if (_justUnpaused)
		{
			_justUnpaused = false;
			return false;
		}
		return true;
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

	// The flight model for one tick. Reads only _input, so replaying a record reproduces
	// the tick that generated it.
	private void SimulateTick(float delta)
	{
		ReadThrustAndTorqueInput();
		IntegrateVelocities(delta);
		MoveAndResolveCollision(delta);
		ApplyRotation(delta);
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

	// Collects the movement keys into current frame's thrust and torque vectors.
	private void ReadThrustAndTorqueInput()
	{
		_input = _input.Sanitized();
		_thrust = Vector3.Zero;

		// Forward axis (-Z): boost forces full forward thrust and disables backward.
		float forward = _boostPhase == BoostPhase.Boosting ? 1.0f : _input.Thrust;
		float engine = forward < 0.0f ? _currentReverseAcceleration : _currentAcceleration;
		_thrust -= Transform.Basis.Z * engine * forward;
		_engineForward = forward > 0.0f;
		_engineBackward = forward < 0.0f;

		_thrust += Transform.Basis.Y * _currentStrafeAcceleration * _input.StrafeY;
		_thrust += Transform.Basis.X * _currentStrafeAcceleration * _input.StrafeX;

		_torque = new Vector3(
			AimDeflection(_input.Pitch) * _currentPitchAcceleration,
			AimDeflection(_input.Yaw) * _currentYawAcceleration,
			-_input.Roll * _currentRollAcceleration);
	}

	private bool IsStopping => _input.Stop && _boostPhase != BoostPhase.Boosting;

	// Integrates thrust and torque — or lets the stop key or flight assist steer both — then
	// caps both against the ship's current limits.
	private void IntegrateVelocities(float delta)
	{
		if (IsStopping)
		{
			ApplyStop(delta);
		}
		else if (_input.FlightAssist)
		{
			ApplyFlightAssist(delta);
		}
		else
		{
			Velocity += _thrust * delta;
			_angularVelocity += _torque * delta;
			_intendedVelocity = Vector3.Zero;
		}

		if (IsBoostDecaying)
		{
			// While boost bleeds off, the cap eases from the boosted speed back to normal.
			float decayProgress = 1.0f - (_boostDecayTimer / BoostDecayTime);
			Velocity = Velocity.LimitLength(Mathf.Lerp(_speedAtBoostEnd, MaxSpeed * _enginePower, decayProgress));
		}
		else
		{
			Velocity = Velocity.LimitLength(_currentMaxSpeed);
		}

		_angularVelocity.X = Mathf.Clamp(_angularVelocity.X, -_currentMaxPitchSpeed, _currentMaxPitchSpeed);
		_angularVelocity.Y = Mathf.Clamp(_angularVelocity.Y, -_currentMaxYawSpeed, _currentMaxYawSpeed);
		_angularVelocity.Z = Mathf.Clamp(_angularVelocity.Z, -_currentMaxRollSpeed, _currentMaxRollSpeed);
	}

	private void MoveAndResolveCollision(float delta)
	{
		var collision = MoveAndCollide(Velocity * delta);
		if (collision == null)
			return;

		Vector3 normal = collision.GetNormal();

		var other = collision.GetCollider() as Node3D;
		Ramming.Report(this, other, Ramming.ClosingSpeed(Velocity, other, normal),
			CollisionDamageSpeedThreshold, CollisionDamageMultiplier);

		Velocity = Velocity.Slide(normal) * CollisionLinearDamping;
		_angularVelocity *= CollisionAngularDamping;

		if (CollisionPushOutDistance > 0.0f)
			GlobalPosition += normal * CollisionPushOutDistance;
	}

	// A fighter and this ship can both detect the same ram, in the same instant.
	private const float RamSoundGap = 0.25f;
	private float _sinceRamSound = RamSoundGap;

	// A collision hard enough to do damage, whatever side detected it. Heard by the pilot alone.
	public void Rammed()
	{
		if (!IsLocallyControlled || _ramSound == null || _sinceRamSound < RamSoundGap) return;

		_sinceRamSound = 0f;
		_ramSound.PitchScale = (float)GD.RandRange(0.9, 1.1);
		_ramSound.Play();
	}

	private void ApplyRotation(float delta)
	{
		RotateObjectLocal(Vector3.Right, _angularVelocity.X * delta);
		RotateObjectLocal(Vector3.Up, _angularVelocity.Y * delta);
		RotateObjectLocal(Vector3.Back, _angularVelocity.Z * delta);
		Transform = Transform.Orthonormalized();
	}

	private void ToggleCameraView()
	{
		_isExternalView = !_isExternalView;

		bool cockpit = !_isExternalView;
		(cockpit ? _cockpitCamera : _externalCamera).MakeCurrent();
		SetHudVisible(cockpit && _showShip);
		if (_dustParticles != null) _dustParticles.Visible = cockpit;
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

	private void UpdateDustSpawnBySpeed()
	{
		if (_dustParticlesGpu == null)
			return;

		float speed = Velocity.Length();
		if (speed < DustSpawnStartSpeed)
		{
			_dustParticlesGpu.Emitting = false;
			_dustParticlesGpu.AmountRatio = 0.0f;
			return;
		}

		_dustParticlesGpu.Emitting = true;
		float speedRange = Mathf.Max(0.01f, DustSpawnFullSpeed - DustSpawnStartSpeed);
		float t = Mathf.Clamp((speed - DustSpawnStartSpeed) / speedRange, 0.0f, 1.0f);
		_dustParticlesGpu.AmountRatio = Mathf.Clamp(t * DustMaxAmountRatio, 0.0f, 1.0f);
	}

	private void AlignDustSpawnToVelocity(float delta)
	{
		if (_dustParticles == null)
			return;

		if (Velocity.Length() < DustSpawnStartSpeed)
			return;

		Vector3 desiredAxis = Velocity.Normalized();
		Vector3 reference = _dustParticles.GlobalTransform.Basis.Z.Normalized();
		if (Mathf.Abs(reference.Dot(desiredAxis)) > 0.98f)
			reference = _dustParticles.GlobalTransform.Basis.X.Normalized();

		Vector3 right = reference.Cross(desiredAxis).Normalized();
		Vector3 forward = desiredAxis.Cross(right).Normalized();
		Basis targetBasis = new Basis(right, desiredAxis, forward);

		Quaternion currentRotation = _dustParticles.GlobalTransform.Basis.GetRotationQuaternion();
		Quaternion targetRotation = targetBasis.GetRotationQuaternion();
		float blend = Mathf.Clamp(delta * DustAlignSmoothing, 0.0f, 1.0f);
		Quaternion blendedRotation = currentRotation.Slerp(targetRotation, blend);

		_dustParticles.GlobalTransform = new Transform3D(new Basis(blendedRotation), _dustParticles.GlobalTransform.Origin);
	}

	private void UpdateThrusterFlame()
	{
		if (_model == null) return;

		float forward;
		if (_boostPhase == BoostPhase.Boosting)
			forward = BoostFlame;
		else if (_engineForward)
			forward = 0.6f + _currentBoostPower * 0.4f;
		else if (Velocity.LengthSquared() > 1f)
			forward = 0.15f;
		else
			forward = 0.0f;

		float reverse = _engineBackward && _boostPhase != BoostPhase.Boosting ? 0.6f : 0.0f;
		_engineLevel = Mathf.Max(forward, reverse);
		_model.SetThrottle(forward, reverse);
	}

	private const float BoostFlame = 1.5f;
	// The thrust recording is very quiet so full volume needs gain.
	private const float EngineSoundFullDb = 8.0f;
	private const float EngineCrackleFullDb = 0.0f;
	private const float EngineSoundResponse = 8.0f;
	private const float Silent = -80.0f; // Godot's floor for volume_db
	private const float CracklePitchMin = 0.9f;
	private const float CracklePitchMax = 1.1f;
	private const float CracklePitchResponse = 4.0f;
	private float _cracklePitchTarget = 1.0f;
	private float _untilCracklePitchChange;

	// The pilot hears their own engines as hard as the flame burns: quiet while coasting,
	// loudest and a little higher under boost. Engine crackle runs at the same volume.
	private void UpdateEngineSound(float delta)
	{
		if (_engineSound == null || _engineCrackle == null) return;

		// The engine sound is a little louder than the flame, so it is audible even when coasting.
		bool coasting = !_flightAssist && !_engineForward && !_engineBackward && _boostPhase != BoostPhase.Boosting;
		float target = coasting ? 0.0f : _engineLevel / BoostFlame;
		_engineSoundLevel = Mathf.Lerp(_engineSoundLevel, target, EngineSoundResponse * delta);
		// Muted outright once faded, rather than left faintly audible.
		bool muted = _engineSoundLevel < 0.001f;
		float levelDb = muted ? Silent : Mathf.LinearToDb(_engineSoundLevel);
		_engineSound.VolumeDb = muted ? Silent : EngineSoundFullDb + levelDb;
		_engineSound.PitchScale = EnginePitch(_engineSoundLevel);
		_engineCrackle.VolumeDb = muted ? Silent : EngineCrackleFullDb + levelDb;

		_untilCracklePitchChange -= delta;
		if (_untilCracklePitchChange <= 0.0f)
		{
			_cracklePitchTarget = (float)GD.RandRange(CracklePitchMin, CracklePitchMax);
			_untilCracklePitchChange = (float)GD.RandRange(0.4, 1.2);
		}
		_engineCrackle.PitchScale = Mathf.Lerp(_engineCrackle.PitchScale, _cracklePitchTarget, CracklePitchResponse * delta);

		if (!_engineSound.Playing) _engineSound.Play();
		if (!_engineCrackle.Playing) _engineCrackle.Play();
	}

	// Another ship's engine heard from outside.
	// For both players and NPCs.
	private const float OutsideEngineFullDb = 10.0f;

	public static void DriveOutsideEngine(AudioStreamPlayer3D engine, float level)
	{
		if (engine == null) return;
		engine.VolumeDb = OutsideEngineFullDb + Mathf.LinearToDb(Mathf.Max(level, 0.001f));
		engine.PitchScale = EnginePitch(level);
		if (!engine.Playing) engine.Play();
	}

	private static float EnginePitch(float level) => 0.7f + 0.2f * level;

	private void UpdateRemoteEngineSound(float delta)
	{
		_engineSoundLevel = Mathf.Lerp(_engineSoundLevel, _engineLevel / BoostFlame, EngineSoundResponse * delta);
		DriveOutsideEngine(_remoteEngineSound, _engineSoundLevel);

		bool boosting = _boostPhase == BoostPhase.Boosting;
		if (boosting == _remoteWasBoosting) return;
		_remoteWasBoosting = boosting;
		if (boosting) _remoteBoostSound?.Play(BoostDelay);
		else _remoteBoostEndSound?.Play();
	}
}
