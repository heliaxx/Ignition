using Godot;

public partial class PlayerShip
{
	private ShieldComponent _shield;
	private CockpitBar _shieldBar;

	private void InitShields()
	{
		_shield = GetNode<ShieldComponent>("ShieldComponent");
		_shieldBar = GetNodeOrNull<CockpitBar>("ShieldBar");
		_shieldBar?.SetBarColor(GimbalTarget.AllyColor);
	}

	// The pilot's own ship only. While offline the title counts down to the reboot.
	private void UpdateShieldHud()
	{
		if (_shieldBar == null) return;

		_shieldBar.SetFraction(_shield.Value / _shield.MaxShield);
		_shieldBar.Title = _shield.IsUp ? "SHIELDS" : $"OFFLINE {Mathf.CeilToInt(_shield.OfflineLeft)}";
	}
}
