using Godot;

// The flight model: thrust and turning, speed limits, collisions.
public partial class PlayerShip
{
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

	[ExportGroup("Collision")]
	[Export] public float CollisionLinearDamping = 0.9f;
	[Export] public float CollisionAngularDamping = 0.75f;
	[Export] public float CollisionPushOutDistance = 0.1f;
	[Export] public float CollisionDamageSpeedThreshold = 50.0f;
	[Export] public float CollisionDamageMultiplier = 1.0f;

	private Vector3 _angularVelocity = Vector3.Zero;
	private Vector3 _thrust = Vector3.Zero;
	private Vector3 _torque = Vector3.Zero;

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

	private AudioStreamPlayer _ramSound;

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

	// The flight model for one tick. Reads only _input, so replaying a record reproduces
	// the tick that generated it.
	private void SimulateTick(float delta)
	{
		ReadThrustAndTorqueInput();
		IntegrateVelocities(delta);
		MoveAndResolveCollision(delta);
		ApplyRotation(delta);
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
}
