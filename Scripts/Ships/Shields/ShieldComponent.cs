using Godot;

// A ship's shield, which absorbs damage until it is knocked down, then reboots after a set delay.
public partial class ShieldComponent : Node
{
	[Export] public float MaxShield = 150.0f;
	[Export] public float RegenDelay = 4.0f;      // seconds without a hit before recharging starts
	[Export] public float RegenRate = 5.0f;       // points per second while recharging
	[Export] public float RebootTime = 20.0f;     // seconds offline after being knocked down
	[Export] public float RebootStrength = 0.5f;  // share of MaxShield it comes back with

	public float Value { get; private set; }
	public float OfflineLeft { get; private set; }
	public bool IsUp => OfflineLeft <= 0.0f;

	// A hit landed on the shield; source is who dealt it, or null.
	[Signal] public delegate void AbsorbedEventHandler(Node3D source);
	[Signal] public delegate void BrokenEventHandler();
	[Signal] public delegate void RestoredEventHandler();

	private float _sinceHit;
	// Null on a ship without one, such as an NPC fighter, whose shield takes hits at full.
	private PowerDistributor _power;

	public override void _Ready()
	{
		_power = GetParent().GetNodeOrNull<PowerDistributor>("PowerDistributor");
		Reset();
	}

	// Full and online, for a fresh life.
	public void Reset()
	{
		Value = MaxShield;
		OfflineLeft = 0.0f;
		_sinceHit = RegenDelay;
	}

	// Returns the amount of damage that got through to the hull, which is zero if the shield absorbed it all.
	public float Absorb(float amount, DamageType type, Node3D source, out bool absorbed)
	{
		absorbed = IsUp && type != DamageType.SelfDestruct;
		if (!absorbed) return amount;

		_sinceHit = 0.0f;
		float taken = amount;
		if (_power != null) taken *= _power.ShieldDamageFactor;
		Value -= taken;
		EmitSignal(SignalName.Absorbed, source);
		if (Value > 0.0f) return 0.0f;

		Value = 0.0f;
		OfflineLeft = RebootTime;
		EmitSignal(SignalName.Broken);
		return 0.0f;
	}

	// The authoritative reading after a hit, adopted over this machine's own estimate.
	public void Sync(float value, float offlineLeft, bool absorbed, Node3D source)
	{
		bool wasUp = IsUp;
		Value = value;
		OfflineLeft = offlineLeft;
		if (!absorbed) return;

		_sinceHit = 0.0f;
		EmitSignal(SignalName.Absorbed, source);
		if (wasUp && !IsUp) EmitSignal(SignalName.Broken);
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		if (OfflineLeft > 0.0f)
		{
			OfflineLeft -= dt;
			if (OfflineLeft > 0.0f) return;

			OfflineLeft = 0.0f;
			Value = MaxShield * RebootStrength;
			_sinceHit = RegenDelay;
			EmitSignal(SignalName.Restored);
			return;
		}

		_sinceHit += dt;
		if (_sinceHit >= RegenDelay)
			Value = Mathf.Min(Value + RegenRate * dt, MaxShield);
	}
}
