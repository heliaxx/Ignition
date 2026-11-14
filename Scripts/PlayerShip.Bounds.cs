using Godot;

public partial class PlayerShip
{
	[ExportGroup("Bounds")]
	// How long the pilot has to fly back inside a level's bounds before the ship self-destructs.
	[Export] public float OutOfBoundsSeconds = 10.0f;

	private CockpitReadout _boundsReadout;
	private float _outOfBoundsTime;
	// Asked for once: in a match the server confirms the death a round trip later.
	private bool _selfDestructRequested;

	private void InitBounds()
	{
		_boundsReadout = GetNodeOrNull<CockpitReadout>("BoundsReadout");
		_boundsReadout?.Hide();
		if (_boundsReadout?.GetNodeOrNull<Label3D>("Value") is Label3D value)
			value.Modulate = GimbalTarget.EnemyColor;
	}

	// The pilot's own ship only. Waits while parked, as before a match starts.
	private void UpdateBounds(float delta)
	{
		bool outside = !_isDead && !_parked
			&& GetTree().CurrentScene is BaseLevel level && level.IsOutOfBounds(GlobalPosition);
		if (!outside)
		{
			_outOfBoundsTime = 0.0f;
			_selfDestructRequested = false;
			_boundsReadout?.Hide();
			return;
		}

		_outOfBoundsTime += delta;
		float left = Mathf.Max(OutOfBoundsSeconds - _outOfBoundsTime, 0.0f);
		if (_boundsReadout != null)
		{
			_boundsReadout.Visible = _showShip;
			_boundsReadout.Value = $"SELF-DESTRUCT {Mathf.CeilToInt(left)}";
		}

		if (left > 0.0f || _selfDestructRequested) return;
		_selfDestructRequested = true;
		// Through DamageManager like any hit, so a match decides it on the server. Named as its
		// own source, the ship keeps its last attacker, who gets the kill.
		DamageManager.Instance.Report(this, _health.MaxHealth, null, this, DamageType.SelfDestruct);
	}
}
