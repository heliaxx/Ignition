using Godot;
using System.Collections.Generic;

public partial class PlayerShip : CharacterBody3D, IDamageable
{
	public bool IsViewTurned => _cockpitCamera is FreeLook look && look.IsTurned;

	// False for a ship driven by a remote or replayed input record: it is simulated
	// from _input, but never samples this machine's keyboard or mouse.
	public bool IsLocallyControlled { get; set; } = true;

	private CanvasLayer _canvasLayer;
	private Camera3D _cockpitCamera;
	private Camera3D _externalCamera;
	private bool _isExternalView = false;
	private CockpitBar _healthBar;
	private AudioStreamPlayer _hitSound;
	private AudioStreamPlayer _struckSound;
	private CockpitBar _speedBar;
	private string _speedBarTitle = "";
	private HullComponent _health;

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

	public override void _Notification(int what)
	{
		if (what == NotificationUnpaused)
			_justUnpaused = true;
	}

	// Read from the ship this machine flies and written onto a stand-in, like the engine state.
	public bool HeadlightsOn => _headlights != null && _headlights.Visible;

	public void SetHeadlights(bool on)
	{
		if (_headlights != null) _headlights.Visible = on;
	}

	[Signal] public delegate void HudVisibilityChangedEventHandler(bool visible);

	public bool IsHudVisible => _canvasLayer.Visible;

	private void SetHudVisible(bool visible)
	{
		_canvasLayer.Visible = visible;
		EmitSignal(SignalName.HudVisibilityChanged, visible);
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

	private void ToggleCameraView()
	{
		_isExternalView = !_isExternalView;

		bool cockpit = !_isExternalView;
		(cockpit ? _cockpitCamera : _externalCamera).MakeCurrent();
		SetHudVisible(cockpit && _showShip);
		if (_dustParticles != null) _dustParticles.Visible = cockpit;
	}
}
