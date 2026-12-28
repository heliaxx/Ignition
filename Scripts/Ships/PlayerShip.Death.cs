using System.Linq;
using Godot;

// Damage, dying and respawn handling.
public partial class PlayerShip
{
	private bool _isDead = false;
	private uint _liveCollisionLayer;
	private uint _liveCollisionMask;
	private ColorRect _deathScreen;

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
}
