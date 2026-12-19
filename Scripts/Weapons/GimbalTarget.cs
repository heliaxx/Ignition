using System.Collections.Generic;
using Godot;

public enum GimbalTargetType { Enemy, Ally, Powerup }

// Makes its position targetable by the player's gimbal. Lists itself in All while in the
// tree, uses its parent as owner, and forwards the parent's Died signal.
public partial class GimbalTarget : Node3D
{
	// Every target in the tree.
	// This is used for radar and HUD target cycling, and for the gimbal to find the nearest target.
	public static readonly List<GimbalTarget> All = new();

	[Export] public GimbalTargetType TargetType = GimbalTargetType.Enemy;

	// How allies and enemies show on the radar and HUD.
	public static readonly Color AllyColor = new(0.45f, 0.94f, 1f);
	public static readonly Color EnemyColor = new(0.95f, 0.3f, 0.25f);

	public bool IsAlly => TargetType == GimbalTargetType.Ally;

	// Overrides the HUD name; falls back to parent name, then node name.
	[Export] public string DisplayNameOverride = "";

	[Signal]
	public delegate void DiedEventHandler();

	private Node3D _owner;
	private ShieldComponent _ownerShield;
	public Node3D TargetOwner => _owner;

	public override void _EnterTree() => All.Add(this);
	public override void _ExitTree() => All.Remove(this);

	public override void _Ready()
	{
		_owner = GetParentOrNull<Node3D>();
		_ownerShield = _owner?.GetNodeOrNull<ShieldComponent>("ShieldComponent");

		// Forward the parent's Died signal as our own, if it has one
		if (_owner != null && _owner.HasSignal("Died"))
			_owner.Connect("Died", Callable.From(() => EmitSignal(SignalName.Died)));
	}

	// Velocity of the parent physics body, or zero.
	public Vector3 GetVelocity()
	{
		if (_owner is CharacterBody3D cb && IsInstanceValid(cb)) return cb.Velocity;
		if (_owner is RigidBody3D rb    && IsInstanceValid(rb)) return rb.LinearVelocity;
		return Vector3.Zero;
	}

	// True if this target can still be locked (visible, alive, enabled).
	public bool IsValid()
	{
		if (!IsInstanceValid(this) || !Visible)
			return false;

		if (_owner == null || !IsInstanceValid(_owner))
			return true; 

		if (!_owner.Visible || _owner.ProcessMode == ProcessModeEnum.Disabled)
			return false;

		if (_owner is Fighter fighter)
			return fighter.CurrentHealthValue > 0;

		return true;
	}

	public string GetDisplayName()
	{
		if (!string.IsNullOrEmpty(DisplayNameOverride)) return DisplayNameOverride;
		// A player's ship node is just "PlayerShip"; the match registered the pilot's name.
		int id = Participants.IdOf(_owner);
		if (id != Participants.None) return Participants.NameOf(id);
		if (_owner is Fighter fighter) return fighter.DisplayName;
		return _owner?.Name ?? Name;
	}

	// True if the owner exposes health for the target HUD bar.
	public bool HasHealthData() => IsInstanceValid(_owner) && _owner is Fighter or PlayerShip;

	// The share of the owner's shield that is left, or null if it has no shield.
	public float? GetShieldFraction()
	{
		if (_ownerShield == null) return null;
		return _ownerShield.Value / _ownerShield.MaxShield;
	}

	public float GetCurrentHealth()
	{
		if (_owner is Fighter fighter) return fighter.CurrentHealthValue;
		if (_owner is PlayerShip ship) return ship.CurrentHealth;
		return 0;
	}

	public float GetMaxHealth()
	{
		if (_owner is Fighter fighter) return fighter.MaxHealthValue;
		if (_owner is PlayerShip ship) return ship.MaxHealth;
		return 1;
	}
}
