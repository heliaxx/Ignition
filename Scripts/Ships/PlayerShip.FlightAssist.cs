using Godot;

// Flight assist holds the motion the pilot commands and cancels the rest; off, flight is Newtonian.
public partial class PlayerShip
{
	[ExportGroup("Flight Assist")]
	[Export] public bool FlightAssistOnSpawn = false;
	// Share of each axis' angular acceleration the assist may spend holding the commanded rate.
	[Export] public float AssistRotationAuthority = 1.0f;
	// Share of the thrusters the assist spends following the pilot.
	[Export] public float AssistThrustRatio = 0.75f;
	// How much harder than full thrust the assist sheds velocity the pilot never asked for.
	[Export] public float UnintendedBrakeMultiplier = 3.0f;
	// How far the throttle lever travels per second in throttle mode while W or S is held.
	[Export] public float ThrottleLeverRate = 0.75f;

	// The toggle switches between full assist and a second setting: off, or partial.
	private bool _flightAssist;
	private bool _togglePartial = false;
	private bool _throttleMode = false;
	private float _throttleLever = 0.0f;
	private bool _hasThrottleAxis;

	// Local velocity the pilot built up under assist. The rest — left over from a turn, from
	// pushing against the motion, or from flying unassisted — is unintended.
	private Vector3 _intendedVelocity;

	// What the main engine is actually doing, which with assist on differs from the keys:
	// the ship brakes on its own.
	private bool _engineForward;
	private bool _engineBackward;

	private void InitFlightAssist()
	{
		_flightAssist = FlightAssistOnSpawn;
	}

	private void SampleFlightAssist(float delta, ref ShipInput input)
	{
		if (Input.IsActionJustPressed(InputActions.FlightAssist))
			_flightAssist = !_flightAssist;

		float axis = input.Thrust;
		if (_hasThrottleAxis)
		{
			// The throttle axis is a lever, so it sets the throttle directly. The throttle mode is a
			// button, so it moves the lever up or down.
			_throttleLever = Mathf.Clamp(ThrottleAxisLever() + axis, -1.0f, 1.0f);
			input.Thrust = _throttleLever;
		}
		else if (_throttleMode)
		{
			if (input.Stop)
				_throttleLever = 0.0f;
			else
				_throttleLever = Mathf.Clamp(_throttleLever + axis * ThrottleLeverRate * delta, -1.0f, 1.0f);
		}
		else
		{
			_throttleLever = axis;
		}

		WriteAssist(ref input);
	}

	// A real lever rarely rests at exactly zero in the middle, and any thrust at all runs the engine.
	private const float ThrottleCentreDeadzone = 0.05f;

	// Fully back is full reverse, the middle is stop, fully forward is full power.
	private static float ThrottleAxisLever()
	{
		float travel = Input.GetActionRawStrength(ConfigFileHandler.ThrottleForwardAction)
			- Input.GetActionRawStrength(ConfigFileHandler.ThrottleBackAction);
		if (Mathf.Abs(travel) < ThrottleCentreDeadzone) return 0.0f;
		return travel;
	}

	private ShipInput HandsOffInput()
	{
		if (!_throttleMode) _throttleLever = 0.0f;
		ShipInput input = default;
		WriteAssist(ref input);
		input.Stop = _parked;
		return input;
	}

	private void WriteAssist(ref ShipInput input)
	{
		input.FlightAssist = _flightAssist || _togglePartial;
		input.Partial = !_flightAssist && _togglePartial;
		input.Throttle = _throttleLever;
	}

	// Steers velocity and angular velocity toward what the pilot commands, spending no more
	// than the thrusters could deliver this tick. Partial, velocity is left to plain thrust.
	private void ApplyFlightAssist(float delta)
	{
		if (_input.Partial)
		{
			Velocity += _thrust * delta;
			_intendedVelocity = Vector3.Zero;
		}
		else
			HoldLocalVelocity(CommandedLocalVelocity(), delta);

		HoldCommandedRotation(delta);
	}

	// The stop key: full thrust brakes the ship to a standstill whatever the assist setting,
	// and the rotation hold still lets the pilot turn.
	private void ApplyStop(float delta)
	{
		Vector3 local = Transform.Basis.Transposed() * Velocity;
		SetLocalVelocity(local, new Vector3(
			Mathf.MoveToward(local.X, 0.0f, _currentStrafeAcceleration * delta),
			Mathf.MoveToward(local.Y, 0.0f, _currentStrafeAcceleration * delta),
			Mathf.MoveToward(local.Z, 0.0f, (local.Z < 0.0f ? _currentReverseAcceleration : _currentAcceleration) * delta)));
		HoldCommandedRotation(delta);
	}

	// Rate command: the aim offset asks for a turn rate, and centring it stops the turn.
	private void HoldCommandedRotation(float delta)
	{
		Vector3 rateTarget = new Vector3(
			AimDeflection(_input.Pitch) * _currentMaxPitchSpeed,
			AimDeflection(_input.Yaw) * _currentMaxYawSpeed,
			-_input.Roll * _currentMaxRollSpeed);

		float authority = AssistRotationAuthority * delta;
		_angularVelocity = new Vector3(
			Mathf.MoveToward(_angularVelocity.X, rateTarget.X, _currentPitchAcceleration * authority),
			Mathf.MoveToward(_angularVelocity.Y, rateTarget.Y, _currentYawAcceleration * authority),
			Mathf.MoveToward(_angularVelocity.Z, rateTarget.Z, _currentRollAcceleration * authority));
	}

	// Local axes: +X right, +Y up, -Z forward. Boost forces full ahead, as without assist.
	private Vector3 CommandedLocalVelocity()
	{
		float forward = _boostPhase == BoostPhase.Boosting ? 1.0f : _input.Throttle;
		return new Vector3(
			_input.StrafeX,
			_input.StrafeY,
			-forward) * _currentMaxSpeed;
	}

	// Strafe thrusters across the nose; along it the main engine pushes toward -Z and the
	// reverse thrusters toward +Z.
	private void HoldLocalVelocity(Vector3 target, float delta)
	{
		Vector3 local = Transform.Basis.Transposed() * Velocity;
		float strafe = _currentStrafeAcceleration;
		SetLocalVelocity(local, new Vector3(
			AssistAxis(local.X, target.X, ref _intendedVelocity.X, strafe, strafe, delta),
			AssistAxis(local.Y, target.Y, ref _intendedVelocity.Y, strafe, strafe, delta),
			AssistAxis(local.Z, target.Z, ref _intendedVelocity.Z, _currentReverseAcceleration, _currentAcceleration, delta)));
	}

	// One local axis. thrustUp and thrustDown are the thrusters that raise and lower its velocity.
	private float AssistAxis(float velocity, float target, ref float intended, float thrustUp, float thrustDown, float delta)
	{
		// Intended velocity only counts while the ship still moves that way, and no faster than it does.
		if (Mathf.Sign(intended) == Mathf.Sign(velocity))
			intended = Mathf.Sign(velocity) * Mathf.Min(Mathf.Abs(intended), Mathf.Abs(velocity));
		else
			intended = 0.0f;

		// Above both the intended speed and a target the same way, the velocity is unwanted.
		float wantedSpeed = Mathf.Abs(intended);
		if (Mathf.Sign(target) == Mathf.Sign(velocity))
			wantedSpeed = Mathf.Max(wantedSpeed, Mathf.Abs(target));
		float wantedVelocity = Mathf.Sign(velocity) * Mathf.Min(wantedSpeed, Mathf.Abs(velocity));

		float next;
		if (wantedVelocity != velocity)
		{
			float brake = ThrustToward(velocity, wantedVelocity, thrustUp, thrustDown) * UnintendedBrakeMultiplier;
			next = Mathf.MoveToward(velocity, wantedVelocity, brake * delta);
		}
		else
		{
			float thrust = ThrustToward(velocity, target, thrustUp, thrustDown) * AssistThrustRatio;
			next = Mathf.MoveToward(velocity, target, thrust * delta);
		}

		// What the pilot pushes for becomes intended; pushing against the motion disowns it.
		if (target != 0.0f)
		{
			if (Mathf.Sign(target) == Mathf.Sign(next))
			{
				float reached = Mathf.Min(Mathf.Abs(next), Mathf.Abs(target));
				intended = Mathf.Sign(next) * Mathf.Max(Mathf.Abs(intended), reached);
			}
			else
			{
				intended = 0.0f;
			}
		}
		return next;
	}

	private static float ThrustToward(float velocity, float goal, float thrustUp, float thrustDown)
	{
		if (goal > velocity)
			return thrustUp;
		return thrustDown;
	}

	private void SetLocalVelocity(Vector3 before, Vector3 after)
	{
		float forwardPush = before.Z - after.Z;
		_engineForward = forwardPush > 0.001f;
		_engineBackward = forwardPush < -0.001f;
		Velocity = Transform.Basis * after;
	}

	// Pitch and yaw intent as a share of full deflection, which the widget reaches at the aim
	// circle's edge. Assisted or not, full deflection spends the same angular thrust.
	private static float AimDeflection(float aim) =>
		Mathf.Clamp(aim / MouseSensitivity, -1.0f, 1.0f);

	private void UpdateFlightAssistHud()
	{
		if (_speedBar == null) return;
		bool leverHeld = _throttleMode || _hasThrottleAxis;
		_speedBar.SetMarker(_flightAssist && leverHeld ? Mathf.Abs(_throttleLever) : null);
	}
}
