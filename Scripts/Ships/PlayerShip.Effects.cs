using Godot;

// What the engines show and sound like for the pilot and everyone else, and the cockpit's speed dust.
public partial class PlayerShip
{
	[ExportGroup("Dust Effects")]
	[Export] public float DustAlignSmoothing = 60.0f;
	[Export] public float DustSpawnStartSpeed = 20.0f;
	[Export] public float DustSpawnFullSpeed = 120.0f;
	[Export] public float DustMaxAmountRatio = 1.0f;

	private Node3D _dustParticles;
	private GpuParticles3D _dustParticlesGpu;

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
