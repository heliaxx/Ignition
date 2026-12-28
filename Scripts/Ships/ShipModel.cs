using System;
using Godot;

// The visual half of a ship: engine flames and the cockpit interior. Whatever flies it says
// what is happening; the model decides how that looks, so each ship type can differ.
public partial class ShipModel : Node3D
{
	// Per second: how fast the flames follow the throttle.
	private const float FlameResponse = 8.0f;
	// Flame level at full boost, the top of the scale PlayerShip and Fighter use.
	private const float BoostLevel = 1.5f;
	// The shader's brightness at level 1. Boost burns brighter.
	private const float FlameBrightness = 1.5f;
	private static readonly StringName Throttle = "throttle";
	private static readonly StringName Intensity = "intensity";
	private static readonly StringName Seed = "seed";

	[Export] public MeshInstance3D[] EngineFlames = Array.Empty<MeshInstance3D>();
	[Export] public MeshInstance3D[] ReverseFlames = Array.Empty<MeshInstance3D>();

	// Only ever seen from the pilot's seat.
	[Export] public Node3D[] Interior = Array.Empty<Node3D>();

	private ShaderMaterial[] _engineMaterials;
	private ShaderMaterial[] _reverseMaterials;
	private float _forward, _reverse, _forwardTarget, _reverseTarget;

	public override void _Ready()
	{
		_engineMaterials = OwnMaterials(EngineFlames);
		_reverseMaterials = OwnMaterials(ReverseFlames);
	}

	public override void _Process(double delta)
	{
		float step = FlameResponse * (float)delta;
		_forward = Mathf.Lerp(_forward, _forwardTarget, step);
		_reverse = Mathf.Lerp(_reverse, _reverseTarget, step);

		foreach (ShaderMaterial material in _engineMaterials)
			SetFlame(material, _forward);
		foreach (ShaderMaterial material in _reverseMaterials)
			SetFlame(material, _reverse);
	}

	// Target flame levels, from 0 (off) to 1.5 (boost); the flames ease towards them.
	public void SetThrottle(float forward, float reverse)
	{
		_forwardTarget = forward;
		_reverseTarget = reverse;
	}

	public void SetInteriorVisible(bool visible)
	{
		foreach (Node3D node in Interior)
			node.Visible = visible;
	}

	// Every ThrusterFlame instance shares one material, so each flame needs its own copy
	// before its intensity is touched.
	private static ShaderMaterial[] OwnMaterials(MeshInstance3D[] flames)
	{
		var owned = new ShaderMaterial[flames.Length];
		for (int i = 0; i < flames.Length; i++)
		{
			var source = flames[i].GetSurfaceOverrideMaterial(0) as ShaderMaterial
				?? flames[i].Mesh?.SurfaceGetMaterial(0) as ShaderMaterial;
			if (source == null) continue;

			owned[i] = (ShaderMaterial)source.Duplicate();
			// So neighbouring engines don't flicker in step.
			owned[i].SetShaderParameter(Seed, i * 13.7f);
			flames[i].SetSurfaceOverrideMaterial(0, owned[i]);
		}
		return owned;
	}

	// The shader's throttle sets the flame's length and heat but still burns at 0, so the
	// brightness also fades it out below level 1. Above 1 it keeps rising, so boost stands out.
	private static void SetFlame(ShaderMaterial material, float level)
	{
		if (material == null) return;

		material.SetShaderParameter(Throttle, Mathf.Clamp(level / BoostLevel, 0.0f, 1.0f));
		material.SetShaderParameter(Intensity, FlameBrightness * level);
	}
}
