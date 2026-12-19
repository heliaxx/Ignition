using Godot;

// Shows the shield beside it being hit: lights the bubble where each hit lands, flickers all of
// it out when the shield breaks and sweeps it back on when the shield comes back online.
// Hidden while nothing is happening.
public partial class ShieldBubble : MeshInstance3D
{
	private const int MaxHits = 4; // matches the shader's hits array
	// Sustained fire lands many hits in one place. One that falls this close to a patch still
	// spreading is part of it, so a stream of fire pulses out new patches instead of restarting one.
	private const float SameSpotCos = 0.95f;      // about 18 degrees apart
	private const float SameSpotMaxAge = 0.3f;    // seconds
	private const float SweepDuration = 0.8f;
	private const float CollapseDuration = 0.8f;
	// Seen from the pilot's seat the bubble surrounds the view, so it lights far more of the screen.
	private const float OwnShipDimming = 0.15f;

	// Set every frame while the bubble shows.
	private static readonly StringName HitsParam = "hits";
	private static readonly StringName SweepParam = "sweep";
	private static readonly StringName CollapseParam = "collapse";

	private readonly Vector4[] _hits = new Vector4[MaxHits];
	private int _nextHit;
	// 0..1 while playing, negative otherwise.
	private float _sweep = -1.0f;
	private float _collapse = -1.0f;
	private float _hitDuration;
	private float _noseTaper;
	private ShaderMaterial _material;
	private ShieldComponent _shield;

	public override void _Ready()
	{
		// Each ship lights its own hits.
		_material = (ShaderMaterial)MaterialOverride.Duplicate();
		MaterialOverride = _material;
		_hitDuration = _material.GetShaderParameter("hit_duration").AsSingle();
		_noseTaper = _material.GetShaderParameter("nose_taper").AsSingle();
		if (GetParent() is PlayerShip playerShip && playerShip.IsLocallyControlled)
		{
			float intensity = _material.GetShaderParameter("intensity").AsSingle();
			_material.SetShaderParameter("intensity", intensity * OwnShipDimming);
		}
		for (int i = 0; i < MaxHits; i++)
			_hits[i] = new Vector4(0.0f, 0.0f, 1.0f, -1.0f);

		_shield = GetParent().GetNode<ShieldComponent>("ShieldComponent");
		_shield.Absorbed += OnAbsorbed;
		_shield.Broken += StartCollapse;
		_shield.Restored += StartSweep;
		Visible = false;
	}

	private void OnAbsorbed(Node3D source)
	{
		Vector3 local = ToLocal(HitOrigin(source)).Normalized();
		Visible = true;

		foreach (Vector4 hit in _hits)
		{
			bool young = hit.W >= 0.0f && hit.W < SameSpotMaxAge;
			Vector3 direction = new Vector3(hit.X, hit.Y, hit.Z);
			if (young && direction.Dot(local) > SameSpotCos) return;
		}

		_hits[_nextHit] = new Vector4(local.X, local.Y, local.Z, 0.0f);
		_nextHit = (_nextHit + 1) % MaxHits;
	}

	// Where a hit came from: whoever dealt it, or where the ship was heading if it hit something itself.
	private Vector3 HitOrigin(Node3D source)
	{
		var ship = GetParent<Node3D>();
		bool hitByOther = source != null && IsInstanceValid(source) && source != ship;
		if (hitByOther) return source.GlobalPosition;

		if (ship is CharacterBody3D body && body.Velocity.LengthSquared() > 1.0f)
			return ship.GlobalPosition + body.Velocity;

		return ship.GlobalPosition - ship.GlobalBasis.Z;
	}

	// Where a beam fired from `from` that hits the ship at `hit` first touches the bubble.
	// Only while the shield is up, and only for a beam fired from outside the bubble.
	public bool TryGetBeamEntry(Vector3 from, Vector3 hit, out Vector3 entry)
	{
		entry = hit;
		if (!_shield.IsUp) return false;

		Transform3D toLocal = GlobalTransform.AffineInverse();
		Vector3 outside = toLocal * from;
		Vector3 inside = toLocal * hit;
		if (IsInside(outside) || !IsInside(inside)) return false;

		// Keep halving the gap between a point outside and one inside until it is far too small to see.
		for (int i = 0; i < 24; i++)
		{
			Vector3 middle = (outside + inside) * 0.5f;
			if (IsInside(middle)) inside = middle;
			else outside = middle;
		}
		entry = GlobalTransform * outside;
		return true;
	}

	// In its own space the bubble is a unit sphere, narrowed towards the nose the same way the shader does it.
	private bool IsInside(Vector3 point)
	{
		float width = 1.0f - _noseTaper * (1.0f - point.Z) * 0.5f;
		float x = point.X / width;
		return x * x + point.Y * point.Y + point.Z * point.Z < 1.0f;
	}

	private void StartSweep()
	{
		_sweep = 0.0f;
		Visible = true;
	}

	private void StartCollapse()
	{
		_collapse = 0.0f;
		Visible = true;
	}

	private static float Advance(float progress, float dt, float duration)
	{
		if (progress < 0.0f) return progress;

		progress += dt / duration;
		if (progress > 1.0f) return -1.0f;
		return progress;
	}

	public override void _Process(double delta)
	{
		if (!Visible) return;

		float dt = (float)delta;
		bool active = false;
		for (int i = 0; i < MaxHits; i++)
		{
			if (_hits[i].W < 0.0f) continue;
			_hits[i].W += dt;
			if (_hits[i].W > _hitDuration) _hits[i].W = -1.0f;
			else active = true;
		}
		_sweep = Advance(_sweep, dt, SweepDuration);
		_collapse = Advance(_collapse, dt, CollapseDuration);

		_material.SetShaderParameter(HitsParam, _hits);
		_material.SetShaderParameter(SweepParam, _sweep);
		_material.SetShaderParameter(CollapseParam, _collapse);
		Visible = active || _sweep >= 0.0f || _collapse >= 0.0f;
	}
}
