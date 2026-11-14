using Godot;

public enum PowerSystem
{
	Systems,
	Engines,
	Weapons,
}

// A ship's power distributor, which holds a share of the total power for each system 
// and a capacitor for the engines and weapons. 
// The player can divert power into one system at the expense of the others, or balance it evenly. 
// Each system's performance is affected by its share, and the capacitors are recharged at a rate proportional to their share.
public partial class PowerDistributor : Node
{
	public const float MaxUnits = 4.0f;
	public const float TotalUnits = 6.0f;
	public const float BalancedUnits = TotalUnits / 3.0f;
	// One press moves a pip into the chosen system, half from each of the other two.
	private const float UnitsPerPress = 1.0f;

	[Export] public float WeaponCapacity = 100.0f;
	[Export] public float EngineCapacity = 100.0f;
	// Energy per second refilling each capacitor while its system holds a balanced share.
	[Export] public float WeaponRecharge = 8.0f;
	[Export] public float EngineRecharge = 4.0f;

	// How much each unit above balanced changes a system. Below balanced it works the other way.
	[Export] public float EnginePerformancePerUnit = 0.05f; // x0.9 speed, acceleration and turning at 0 pips, x1.1 at 4
	[Export] public float ShieldStrengthPerPip = 0.25f; // x1 at 0 pips, x2 at 4

	public float WeaponEnergy { get; private set; }
	public float EngineEnergy { get; private set; }

	private readonly float[] _units = new float[3];

	public override void _Ready() => Reset();

	// Balanced and fully charged, for a fresh life.
	public void Reset()
	{
		WeaponEnergy = WeaponCapacity;
		EngineEnergy = EngineCapacity;
		Balance();
	}

	public void Balance()
	{
		_units[(int)PowerSystem.Systems] = BalancedUnits;
		_units[(int)PowerSystem.Engines] = BalancedUnits;
		_units[(int)PowerSystem.Weapons] = BalancedUnits;
	}

	public float UnitsIn(PowerSystem system) => _units[(int)system];

	// Moves power into the chosen system, taking half from each of the others. One that runs
	// dry leaves the rest to come from the other.
	private void Divert(PowerSystem target)
	{
		int chosen = (int)target;
		float gain = Mathf.Min(UnitsPerPress, MaxUnits - _units[chosen]);
		if (gain <= 0.0f) return;

		int first = (chosen + 1) % 3;
		int second = (chosen + 2) % 3;
		float fromFirst = Mathf.Min(gain * 0.5f, _units[first]);
		float fromSecond = Mathf.Min(gain - fromFirst, _units[second]);
		fromFirst = gain - fromSecond;

		_units[chosen] += gain;
		_units[first] -= fromFirst;
		_units[second] -= fromSecond;
	}

	// Single button to fill the chosen system to max, taking away from the others as needed.
	public void Fill(PowerSystem target)
	{
		int pressesToFill = Mathf.CeilToInt(MaxUnits / UnitsPerPress);
		for (int i = 0; i < pressesToFill; i++)
			Divert(target);
	}

	// The shares another machine reported for this ship. Each is held to what a real
	// distributor can reach, so a bad report can't buy more than full power anywhere.
	public void SetUnits(Vector3 units)
	{
		if (!units.IsFinite()) return;

		units = units.Clamp(Vector3.Zero, Vector3.One * MaxUnits);
		// Nor more than the pips there are in all: an inflated report is scaled back down.
		float total = units.X + units.Y + units.Z;
		if (total > TotalUnits)
			units *= TotalUnits / total;

		_units[(int)PowerSystem.Systems] = units.X;
		_units[(int)PowerSystem.Engines] = units.Y;
		_units[(int)PowerSystem.Weapons] = units.Z;
	}

	// Systems, engines and weapons, in that order, for sending to other machines.
	public Vector3 GetUnits()
	{
		return new Vector3(UnitsIn(PowerSystem.Systems), UnitsIn(PowerSystem.Engines), UnitsIn(PowerSystem.Weapons));
	}

	// 1 at a balanced share, more above it and less below.
	private float Effect(PowerSystem system, float perUnit)
	{
		return 1.0f + perUnit * (UnitsIn(system) - BalancedUnits);
	}

	public float EngineFactor => Effect(PowerSystem.Engines, EnginePerformancePerUnit);
	public float MaxEngineFactor => 1.0f + EnginePerformancePerUnit * (MaxUnits - BalancedUnits);
	// Strength rather than damage scales with the pips, so each pip adds the same time to break it.
	public float ShieldDamageFactor => 1.0f / (1.0f + ShieldStrengthPerPip * UnitsIn(PowerSystem.Systems));

	// Takes the energy if the capacitor holds it all; otherwise takes nothing.
	public bool TryDrawWeapon(float amount)
	{
		if (WeaponEnergy < amount) return false;
		WeaponEnergy -= amount;
		return true;
	}

	public bool TryDrawEngine(float amount)
	{
		if (EngineEnergy < amount) return false;
		EngineEnergy -= amount;
		return true;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		// In step with the share, so a system with no pips doesn't recharge at all.
		float weaponRate = WeaponRecharge * UnitsIn(PowerSystem.Weapons) / BalancedUnits;
		float engineRate = EngineRecharge * UnitsIn(PowerSystem.Engines) / BalancedUnits;
		WeaponEnergy = Mathf.Min(WeaponEnergy + weaponRate * dt, WeaponCapacity);
		EngineEnergy = Mathf.Min(EngineEnergy + engineRate * dt, EngineCapacity);
	}
}
