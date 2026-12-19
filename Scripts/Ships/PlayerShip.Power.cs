using Godot;

public partial class PlayerShip
{
	private PowerDistributor _power;
	private PowerDisplay _powerDisplay;

	private void InitPower()
	{
		_power = GetNode<PowerDistributor>("PowerDistributor");
		_powerDisplay = GetNodeOrNull<PowerDisplay>("PowerDisplay");
	}

	private static void SamplePowerInput(ref ShipInput input)
	{
		input.FillSystems  = Input.IsActionPressed(InputActions.PowerFillSystems);
		input.FillEngines  = Input.IsActionPressed(InputActions.PowerFillEngines);
		input.FillWeapons  = Input.IsActionPressed(InputActions.PowerFillWeapons);
		input.PowerBalance = Input.IsActionPressed(InputActions.PowerBalance);
	}

	private static bool IsAnyPowerKeyDown(ShipInput input)
	{
		return input.FillSystems || input.FillEngines || input.FillWeapons || input.PowerBalance;
	}

	// Edges from the intent record, like boost.
	private void ProcessPowerIntent()
	{
		if (_input.FillSystems && !_prevInput.FillSystems) _power.Fill(PowerSystem.Systems);
		if (_input.FillEngines && !_prevInput.FillEngines) _power.Fill(PowerSystem.Engines);
		if (_input.FillWeapons && !_prevInput.FillWeapons) _power.Fill(PowerSystem.Weapons);
		if (_input.PowerBalance && !_prevInput.PowerBalance) _power.Balance();
	}

	// Read from the ship this machine flies and written onto a stand-in, like the engine state.
	public Vector3 PowerUnits => _power.GetUnits();

	public void SetRemotePower(Vector3 units) => _power.SetUnits(units);
}
