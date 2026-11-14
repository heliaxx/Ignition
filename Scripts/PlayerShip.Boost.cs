using Godot;

public partial class PlayerShip
{
	[ExportGroup("Boost")]
	[Export] public float BoostSpeedMultiplier = 1.5f;
	[Export] public float BoostAccelerationMultiplier = 6.0f;
	[Export] public float BoostRotationMultiplier = 1.5f;
	[Export] public float BoostDuration = 3.0f;
	[Export] public float BoostCooldown = 1.0f;
	// Seconds between pressing boost button and the boost actually starting
	[Export] public float BoostDelay = 0.6f;
	[Export] public float BoostSpoolUpTime = 0.5f;
	[Export] public float BoostDecayTime = 1.5f;
	// Taken from the engine capacitor; a boost can't start without it.
	[Export] public float BoostEnergy = 30.0f;

	// How fast the engines follow a change of power, as a share of performance per second, so
	// a lowered top speed bleeds off smoothly.
	private const float EnginePowerFollowRate = 0.2f;
	private float _enginePower = 1.0f;

	private bool _isBoostCharging = false;
	private float _boostChargeTimer = 0.0f;
	private bool _isBoosting = false;
	private bool _isBoostDecaying = false;
	private float _boostTimer = 0.0f;
	private float _boostDecayTimer = 0.0f;
	private float _boostCooldownTimer = 0.0f;
	private float _currentBoostPower = 0.0f;
	private float _speedAtBoostEnd = 0.0f;

	public bool IsBoosting => _isBoosting || _isBoostDecaying;
	public float BoostCooldownRemaining => _boostCooldownTimer;
	public bool CanBoost => _boostCooldownTimer <= 0.0f && !_isBoosting && !_isBoostCharging
		&& _power.EngineEnergy >= BoostEnergy;
	public float CurrentBoostPower => _currentBoostPower;

	// Idle and cooled down, for a fresh life.
	private void InitBoost()
	{
		_isBoostCharging = false;
		_isBoosting = false;
		_isBoostDecaying = false;
		_currentBoostPower = 0.0f;
		_boostCooldownTimer = 0.0f;
		_enginePower = 1.0f;
		_boostSound?.Stop();
		ApplyBoostPower();
	}

	private void ActivateBoost()
	{
		_power.TryDrawEngine(BoostEnergy);
		_isBoostCharging = true;
		_boostChargeTimer = BoostDelay;
		// Windup peaks as the boost reaches full power after
		// BoostDelay and BoostSpoolUpTime.
		_boostSound?.Play();
		FadeOutBoostEndSound();
	}

	private const float BoostEndFadeTime = 0.15f;

	// A boost can start again while the last one's wind-down still plays; the new windup takes over.
	private void FadeOutBoostEndSound()
	{
		if (_boostEndSound == null || !_boostEndSound.Playing) return;

		float volume = _boostEndSound.VolumeDb;
		Tween fade = CreateTween();
		fade.TweenProperty(_boostEndSound, "volume_db", -60.0f, BoostEndFadeTime);
		fade.TweenCallback(Callable.From(() =>
		{
			_boostEndSound.Stop();
			_boostEndSound.VolumeDb = volume;
		}));
	}

	private void ProcessBoost(float delta)
	{
		// Handle cooldown
		if (_boostCooldownTimer > 0.0f)
		{
			_boostCooldownTimer -= delta;
		}

		if (_isBoostCharging)
		{
			_boostChargeTimer -= delta;
			if (_boostChargeTimer <= 0.0f)
			{
				_isBoostCharging = false;
				_isBoosting = true;
				_isBoostDecaying = false;
				_boostTimer = BoostDuration;
			}
		}

		// Handle active boost phase
		if (_isBoosting)
		{
			_boostTimer -= delta;

			// Gradual spool up
			if (_currentBoostPower < 1.0f)
			{
				_currentBoostPower = Mathf.MoveToward(_currentBoostPower, 1.0f, delta / BoostSpoolUpTime);
			}

			if (_boostTimer <= 0.0f)
			{
				_isBoosting = false;
				_isBoostDecaying = true;
				_boostDecayTimer = BoostDecayTime;
				_boostCooldownTimer = BoostCooldown;
				_speedAtBoostEnd = Velocity.Length();
				_boostEndSound?.Play();
			}
		}

		// Handle decay phase - boost power fade out
		else if (_isBoostDecaying)
		{
			_boostDecayTimer -= delta;
			_currentBoostPower = Mathf.Max(0.0f, _boostDecayTimer / BoostDecayTime);

			if (_boostDecayTimer <= 0.0f)
			{
				_isBoostDecaying = false;
				_currentBoostPower = 0.0f;
			}
		}

		_enginePower = Mathf.MoveToward(_enginePower, _power.EngineFactor, EnginePowerFollowRate * delta);
		ApplyBoostPower();
	}

	// Scales the ship's base performance by the power to engines and the current boost.
	private void ApplyBoostPower()
	{
		float accelMult = Mathf.Lerp(1.0f, BoostAccelerationMultiplier, _currentBoostPower) * _enginePower;
		float speedMult = Mathf.Lerp(1.0f, BoostSpeedMultiplier, _currentBoostPower) * _enginePower;
		float rotMult = Mathf.Lerp(1.0f, BoostRotationMultiplier, _currentBoostPower) * _enginePower;

		float engine = MaxSpeed / TimeToMaxSpeed * accelMult;
		_currentAcceleration = engine;
		_currentReverseAcceleration = engine * ReverseThrustRatio;
		_currentStrafeAcceleration = engine * StrafeThrustRatio;
		_currentMaxSpeed = MaxSpeed * speedMult;
		_currentRollAcceleration = Mathf.DegToRad(RollAcceleration) * rotMult;
		_currentPitchAcceleration = Mathf.DegToRad(PitchAcceleration) * rotMult;
		_currentYawAcceleration = Mathf.DegToRad(YawAcceleration) * rotMult;
		_currentMaxRollSpeed = Mathf.DegToRad(RollRate) * rotMult;
		_currentMaxPitchSpeed = Mathf.DegToRad(PitchRate) * rotMult;
		_currentMaxYawSpeed = Mathf.DegToRad(YawRate) * rotMult;
	}
}
